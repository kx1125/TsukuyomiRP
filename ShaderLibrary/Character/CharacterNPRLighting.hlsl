#ifndef CHARACTER_NPR_LIGHTING
#define CHARACTER_NPR_LIGHTING

struct NPRSurface
{
    float2 uv;
    float3 base, normal, glossNormal, eye, objectTransmission;
    float metal, edge;
};

float3 Chroma(float3 rgb, float s)
{
    return max(0, lerp(Luminance(rgb).xxx, rgb, s));
}
float3 NPRFacingNormal(float3 fallback, float3 preferred)
{
    return dot(preferred, preferred) > FLT_EPS ? normalize(preferred) : fallback;
}
void FaceBasis(out float3 forward, out float3 right)
{
    float3 f = TransformObjectToWorldDir(_FaceForward.xyz, false);
    float3 r = TransformObjectToWorldDir(_FaceRight.xyz, false);
    forward = NPRFacingNormal(float3(0, 0, 1), _NprHeadForward.w > 0 ? _NprHeadForward.xyz : f);
    right = _NprHeadRight.w > 0 ? _NprHeadRight.xyz : r;
    float3 fallback = cross(abs(forward.y) < 1 - FLT_EPS ? float3(0, 1, 0) : float3(0, 0, 1), forward);
    right = NPRFacingNormal(normalize(fallback), right - forward * dot(right, forward));
}
float NPRLinearLuminance(float3 color)
{
    return dot(color, float3(0.2126729041, 0.7151522040, 0.0721750036));
}

float3 NPRLinearSaturation(float3 color, float saturation)
{
    return lerp(NPRLinearLuminance(color).xxx, color, saturation);
}

float3 NPRShadowAlbedo(float3 albedo)
{
    return Chroma(albedo, _ShadowSaturation) * _ShadowColor.rgb * _ShadowFloor;
}

float4 NPRDiffuseRamp(float u)
{
    return SAMPLE_TEXTURE2D_LOD(_DiffuseRamp, sampler_LinearClamp, float2(saturate(u), _RampRow), 0);
}

float3 NPRSpecRamp(float2 uv)
{
    float3 ramp = SAMPLE_TEXTURE2D_LOD(_SpecRamp, sampler_LinearClamp, uv, 0).rgb;
    return lerp(1.0.xxx, ramp, _SpecRampWeight);
}

float NPRStroke(float2 uv)
{
    float2 strokeUV = uv * _StrokeST.xy + _StrokeST.zw;
    return NPRChannel(SAMPLE_TEXTURE2D(_StrokeMap, sampler_BaseMap, strokeUV), _StrokeChannel);
}

float3 NPRIndirect(float3 normalWS)
{
    return max(SampleSH(normalWS), 0);
}

#if defined(_NPR_FACE) || defined(_NPR_HAIR)
Light NPRModelLight(Light light, float gain)
{
    if (!IsMatchingLightLayer(light, GetMeshRenderingLayer()))
    {
        light.color = 0;
        light.shadowAttenuation = 1;
    }
    light.color *= gain;
    light.shadowAttenuation = lerp(1, light.shadowAttenuation, _Receive);
    return light;
}

float4 NPRModelRamp(float u)
{
    float band = smoothstep(_BandCenter - _BandWidth, _BandCenter + _BandWidth, u * 2 - 1);
    float4 ramp = NPRDiffuseRamp(u);
    return float4(lerp(1.0.xxx, ramp.rgb, _RampWeight), lerp(band, ramp.a, _RampAlpha));
}
#endif

#if defined(_NPR_FACE)
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRFace.hlsl"
#elif defined(_NPR_HAIR)
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRHair.hlsl"
#else
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRStandard.hlsl"
#endif

#if defined(_ADDITIONAL_LIGHTS)
float3 NPREvaluateAdditionalLight(NPRSurface s, NPRLightingContext context, uint index, float3 positionWS)
{
    Light light = TsukuyomiAdditionalLight(index, positionWS, half4(1, 1, 1, 1));
    return NPRAdditionalLight(s, context, light);
}
#endif

half4 NPRCameraOutput(float3 color, float opacity, float fog)
{
    // Additive light only attenuates with distance. The destination already contains the fog.
    float3 fogColor = _Surface == NPR_ADDITIVE ? 0.0.xxx : unity_FogColor.rgb;
    float3 radiance = MixFogColor(color * _Gain, fogColor, fog);
    return half4(TsukuyomiCameraColor(radiance), _Surface >= NPR_ALPHA ? opacity : 1);
}
// Standard and unlit surfaces keep post-lighting shadow tint. The two specialized
// models consume their portion in the main-light response, before layer AO and rim.
half4 NPRFragment(NPRVaryings v, FRONT_FACE_TYPE facing, bool fringe, out float3 layerTransmission)
{
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
    NPRFrame f = NPRBasis(v, IS_FRONT_VFACE(facing, 1, -1));
    NPRSurface s = (NPRSurface)0;
    s.eye = GetWorldSpaceNormalizeViewDir(v.positionWS);
    float2 uv = v.uv;
    // Coverage must use the same UV as DepthOnly, DepthNormalsOnly, ShadowCaster and Contour.
    float4 tex = NPRClippedBase(uv);
    layerTransmission = 1;
    if (NPRUsesCharacterLayers())
    {
        float2 screenUV = GetNormalizedScreenSpaceUV(v.clip);
        float visibility = ObjectVisibility(v.positionWS, screenUV, fringe || _Surface >= NPR_ALPHA);
        layerTransmission = ObjectTransmission(visibility);
    }
    if (_Parallax != 0)
    {
        float radial = 1 - smoothstep(0, _EyeRadius, length(uv - _EyeCenter.xy));
        uv -= float2(dot(s.eye, f.t), dot(s.eye, f.b)) * _EyeRatio.xy * (_Parallax * radial);
        tex = NPRBase(uv);
    }
    s.uv = uv;
    float opacity = NPRAlpha(tex);
    s.base = NPRAlbedo(tex);
    if (_Surface == NPR_MULTIPLY)
    {
        // Layered materials receive shadows before blending toward neutral white.
        if (NPRUsesCharacterLayers())
            return half4(s.base, opacity);
        return half4(lerp(1.0.xxx, s.base, opacity), 0);
    }
    if (_Unlit >= 1 && _EmissionPower <= 0 && _RimGain <= 0 && _EyeReflection <= 0 && !any(_EyeGlow.rgb))
        return NPRCameraOutput(s.base, opacity, v.vertexLightFog.w);

    float4 packed = NPRControl(uv);
    float4 packedNormal = SAMPLE_TEXTURE2D(_NormalMap, sampler_BaseMap, uv);
    s.normal = NPRDecode(packedNormal, _NormalScale, false, f);
    s.glossNormal = NPRDecode(packedNormal, _SpecNormalScale, true, f);
    s.edge = 1 - saturate(dot(s.normal, s.eye));
    s.metal = _Metallic;

    InputData inputData = (InputData)0;
    inputData.positionWS = v.positionWS;
    inputData.normalWS = s.normal;
    inputData.viewDirectionWS = s.eye;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(v.clip);
    bool transparent = _Surface >= NPR_ALPHA;
    inputData.shadowCoord = TransformWorldToShadowCoord(v.positionWS, transparent);
    Light key = GetMainLight(inputData.shadowCoord, v.positionWS, half4(1, 1, 1, 1), _Receive > 0, transparent);
#if defined(_NPR_FACE) || defined(_NPR_HAIR)
    s.objectTransmission = layerTransmission;
    layerTransmission = lerp(1.0.xxx, layerTransmission, _Unlit);
#endif
    NPRLightingContext context;
#if defined(_NPR_FACE)
    float3 color = NPRFaceLighting(s, v, tex.a, key, context);
#elif defined(_NPR_HAIR)
    float4 tangentWS = float4(f.t, v.tangentWS.w < 0 ? -1 : 1);
    float3 color = NPRHairLighting(s, tangentWS, packed, key, context);
#else
    float3 color = NPRStandardLighting(s, f, packed, key, context);
#endif
#if defined(_ADDITIONAL_LIGHTS)
    uint count = GetAdditionalLightsCount();
#if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS);
                lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        color += NPREvaluateAdditionalLight(s, context, lightIndex, v.positionWS);
    }
#endif
    LIGHT_LOOP_BEGIN(count)
        color += NPREvaluateAdditionalLight(s, context, lightIndex, v.positionWS);
    LIGHT_LOOP_END
#elif defined(_ADDITIONAL_LIGHTS_VERTEX)
    color += s.base * v.vertexLightFog.xyz * _Additional;
#endif
    float3 r = TransformWorldToViewDir(reflect(-s.eye, s.glossNormal));
    float2 capUV = saturate(.5 + .5 * r.xy * _MatcapScale);
    float3 reflection = SAMPLE_TEXTURE2D(_Matcap, sampler_LinearClamp, capUV).rgb * _MatcapTint.rgb;
    color += reflection * _MatcapGain * lerp(1, s.metal, _MatcapMetal);
#if !defined(_NPR_FACE) && !defined(_NPR_HAIR)
    if (_FaceHighlightGain > 0)
    {
        float2 headUV = float2(dot(s.eye, context.faceRight),
            dot(s.eye, normalize(cross(context.faceForward, context.faceRight))));
        color += SAMPLE_TEXTURE2D(_FaceHighlight, sampler_BaseMap, uv + headUV * _HighlightShift.xy).rgb *
                 _FaceHighlightGain;
    }
#endif
    color = lerp(color, s.base, _Unlit);
    float eyeMask = NPRChannel(tex, _EyeMaskChannel);
    color += eyeMask * _EyeGlow.rgb + reflection * _EyeReflection;
    color += NPREmission(uv, packed);
    float3 litRim = key.color * key.distanceAttenuation * saturate(dot(s.normal, key.direction)) *
                    lerp(1, key.shadowAttenuation, _Receive);
    if (!IsMatchingLightLayer(key, GetMeshRenderingLayer()))
        litRim = 0;
    color += _RimColor.rgb * pow(s.edge, _RimPower) * _RimGain * lerp(1.0.xxx, litRim, _RimLit);
    return NPRCameraOutput(max(color, 0), opacity, v.vertexLightFog.w);
}
#endif
