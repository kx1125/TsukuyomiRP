#ifndef TSUKUYOMI_CHARACTER_EFFECTS
#define TSUKUYOMI_CHARACTER_EFFECTS
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

#define TS_PART_FACE 1
#define TS_PART_EYE  2
#define TS_PART_HAIR 3
#define TS_PART_SKIN 4

float4 _TsukuyomiHairDraw; // z = number of near-to-far projection instances
TEXTURE2D(_HairShadowMask);

float CharacterDepth(float2 uv)
{
    float raw = SampleSceneDepth(uv);
    return IsPerspectiveProjection() ? LinearEyeDepth(raw, _ZBufferParams) : LinearDepthToEyeDepth(raw);
}

float CharacterScreenRim(float2 uv, float3 positionWS, float3 geometryNormalWS)
{
    if (_ScreenRimStrength <= 0 || _ScreenRimWidth <= 0 ||
        any(_CameraDepthTexture_TexelSize.zw <= 1) || !any(_MainLightColor.rgb > 0)) return 0;
    float center = -TransformWorldToView(positionWS).z;
    if (abs(CharacterDepth(uv) - center) > max(.002, center * .002)) return 0;
    float3 normalWS = geometryNormalWS;
    if (all(_CameraNormalsTexture_TexelSize.zw > 1))
    {
        float3 n = SampleSceneNormals(uv);
        if (dot(n, n) > .5) normalWS = n;
    }
    float2 nVS = TransformWorldToViewDir(normalWS, true).xy;
    float2 dir = nVS * rsqrt(max(.02, dot(nVS,nVS)));
    float2 light = TransformWorldToViewDir(_MainLightPosition.xyz).xy;
    float facing = saturate(dot(dir, light) * .82 + .42);
    float scale = .5 * abs(UNITY_MATRIX_P._m11) / (IsPerspectiveProjection() ? max(center, .001) : 1);
#if UNITY_UV_STARTS_AT_TOP
    dir.y = -dir.y;
#endif
    float2 offset = dir * (_ScreenRimWidth * scale);
    offset.x *= _ScaledScreenParams.y / _ScaledScreenParams.x;
    float2 outside = uv + offset;
    if (any(outside < 0) || any(outside > 1)) return 0;
    float delta = CharacterDepth(outside) - center;
    float edge = smoothstep(_ScreenRimDepth, _ScreenRimDepth + max(.0001, _ScreenRimSoftness), delta);
    float fade = _ScreenRimFade > 0 ? saturate(1 - center / _ScreenRimFade) : 1;
    return edge * lerp(1, facing, _ScreenRimLight) * smoothstep(.29,.98,length(nVS)) *
        fade * _ScreenRimStrength;
}

float2 HairProjectionDelta(float fraction)
{
    float2 light = TransformWorldToViewDir(_MainLightPosition.xyz).xy;
    float2 shift = -light * (_HairShadowLength * fraction);
    shift.y *= _HairShadowVertical;
    float2 delta = mul(UNITY_MATRIX_P, float4(shift,0,0)).xy;
    // Keep the shifted silhouette aligned with source depth texels in ortho views.
    if (!IsPerspectiveProjection())
        delta = round(delta * .5 * _ScaledScreenParams.xy) * (2.0 / _ScaledScreenParams.xy);
    return delta;
}

float HairGapFade(float gap)
{
    return smoothstep(.007,.07,gap) * (1 - smoothstep(.55,1,gap));
}

NPRVaryings ProjectHair(NPRAttributes input, out uint tapCount : TEXCOORD6
#if !UNITY_ANY_INSTANCING_ENABLED
    , uint instanceID : SV_InstanceID
#endif
)
{
    // The multiplier expands even non-instanced skinned draws. Decode the real
    // object index before Unity reads transforms or per-instance properties.
    uint count = max(1u, (uint)_TsukuyomiHairDraw.z);
#if UNITY_ANY_INSTANCING_ENABLED
    uint instanceID = UNITY_GET_INSTANCE_ID(input);
    input.instanceID = instanceID / count;
#endif
    uint tap = instanceID % count;
    tapCount = count - tap;
    NPRVaryings v = NPRVertex(input);
    if (_CharacterPart != TS_PART_HAIR || _HairShadowStrength <= 0 ||
        _LightingView > 0 || _HairShadowLength <= 0)
    {
        v.clip = float4(0,0,0,-1);
        return v;
    }
    float fraction = (tap + 1.0) / count;
    v.clip.xy += HairProjectionDelta(fraction);
    return v;
}

half4 HairProjection(NPRVaryings v, nointerpolation uint tapCount : TEXCOORD6) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
    float4 sourceCS = TransformWorldToHClip(v.positionWS);
    float4 screen = ComputeScreenPos(sourceCS);
    float2 sourceUV = screen.xy / screen.w;
    if (any(sourceUV < 0) || any(sourceUV > 1)) discard;
    NPRLodFade(float4(sourceUV * _ScaledScreenParams.xy, v.clip.zw));
    NPRSolidCoverage(v.uv);
    float hairZ = -TransformWorldToView(v.positionWS).z;
    // Reject hidden strands and hair behind the eyes' depth guard.
    if (abs(CharacterDepth(sourceUV) - hairZ) > max(.0003, hairZ * .0003)) discard;
    float2 receiverUV = GetNormalizedScreenSpaceUV(v.clip);
    float receiverZ = CharacterDepth(receiverUV);
    float invRange = rcp(max(.001,_HairShadowDepth));
    float falloff = HairGapFade((receiverZ - hairZ) * invRange);
    float mask = SAMPLE_TEXTURE2D(_HairShadowMask, sampler_BaseMap, v.uv).r;
    float strength = falloff * mask * _HairShadowStrength;
    clip(strength - .0001);
    float3 transmission = lerp(1.0.xxx, saturate(_HairShadowColor.rgb), saturate(strength));
    // The first visible tap consumes the stencil bit. Estimate the remaining
    // coverage along the light ray from camera depth so strand gaps stay open.
    float count = max(1.0, _TsukuyomiHairDraw.z);
    int remaining = (int)tapCount;
    float weight = 2.0 / (count * (count + 1));
    float3 factor = lerp(1.0.xxx, transmission, weight * remaining);
    float2 toUV = float2(.5, .5 * _ProjectionParams.x) / sourceCS.w;
    float invLength = rcp(max(.001, _HairShadowLength));
    [loop] for (int i = remaining - 1; i > 0; --i)
    {
        float2 uv = receiverUV - HairProjectionDelta((count + 1 - i) / count) * toUV;
        if (any(uv < 0) || any(uv > 1)) break;
        float z = CharacterDepth(uv);
        float coverage = HairGapFade((receiverZ - z) * invRange);
        // A discontinuity behind a thin strand often belongs to the receiver.
        // Only continue over surfaces close in depth to the verified strand.
        coverage *= 1 - smoothstep(.5, 1.5, abs(z - hairZ) * invLength);
        coverage *= smoothstep(.1, .5, (receiverZ - z) / max(.001, receiverZ - hairZ));
        float opacity = saturate(coverage * mask * _HairShadowStrength);
        factor *= lerp(1.0.xxx, saturate(_HairShadowColor.rgb), opacity * weight * i);
    }
    return half4(factor, 1);
}
#endif
