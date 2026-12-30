#ifndef CHARACTER_NPR_COMMON
#define CHARACTER_NPR_COMMON
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiUrpLighting.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRInput.hlsl"

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiPerObjectShadow.hlsl"

// Enum values are the serialized choices in the shader properties.
#define NPR_CUTOUT 1
#define NPR_ALPHA 2
#define NPR_MULTIPLY 3
#define NPR_ADDITIVE 4
#define NPR_NORMAL_UNITY 0
#define NPR_NORMAL_AG 2
#define NPR_NORMAL_SPLIT 3
struct NPRAttributes
{
    float4 vertex : POSITION;
    float3 normal : NORMAL;
    float4 tangent : TANGENT;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};
struct NPRVaryings
{
    float4 clip : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS : TEXCOORD1;
    float4 tangentWS : TEXCOORD2;
    float2 uv : TEXCOORD3;
    float4 vertexLightFog : TEXCOORD4;
    float distanceToFadeEnd : TEXCOORD5;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRSurface.hlsl"

NPRVaryings NPRVertex(NPRAttributes v)
{
    NPRVaryings o = (NPRVaryings)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    VertexPositionInputs vertex = GetVertexPositionInputs(v.vertex.xyz);
    o.positionWS = vertex.positionWS;
    o.clip = vertex.positionCS;
    o.normalWS = TransformObjectToWorldNormal(v.normal);
    o.tangentWS = float4(TransformObjectToWorldDir(v.tangent.xyz), v.tangent.w * GetOddNegativeScale());
    o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
    o.vertexLightFog.w = ComputeFogFactor(o.clip.z);
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    o.vertexLightFog.xyz = VertexLighting(o.positionWS, o.normalWS);
#endif
    return o;
}

struct NPRFrame
{
    float3 n, t, b;
};
NPRFrame NPRBasis(NPRVaryings v, float side)
{
    NPRFrame f;
    f.n = SafeNormalize(v.normalWS) * side;
    float3 tangent = v.tangentWS.xyz - f.n * dot(f.n, v.tangentWS.xyz);
    if (dot(tangent, tangent) < FLT_EPS)
    {
        float3 fallback = abs(f.n.y) < 1 - FLT_EPS ? float3(0, 1, 0) : float3(0, 0, 1);
        tangent = cross(fallback, f.n);
    }
    f.t = SafeNormalize(tangent);
    f.b = cross(f.n, f.t) * (v.tangentWS.w < 0 ? -1 : 1);
    return f;
}
float3 NPRDecode(float4 packed, float scale, bool specular, NPRFrame f)
{
    if (scale == 0)
        return f.n;
    float2 xy = packed.xy;
    if (_NormalLayout == NPR_NORMAL_UNITY)
        xy = UnpackNormal(packed).xy;
    else
    {
        if (_NormalLayout == NPR_NORMAL_AG)
            xy = packed.ag;
        if (_NormalLayout == NPR_NORMAL_SPLIT && specular)
            xy = packed.zw;
        xy = xy * 2 - 1;
    }
    xy *= float2(scale, _FlipGreen > 0 ? -scale : scale);
    float z = sqrt(saturate(1 - dot(xy, xy)));
    return SafeNormalize(f.t * xy.x + f.b * xy.y + f.n * z);
}
#if defined(LOD_FADE_CROSSFADE)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif
void NPRLodFade(float4 positionCS)
{
#if defined(LOD_FADE_CROSSFADE)
    LODFadeCrossFade(positionCS);
#endif
}

// ObjectOutlinePass supplies the fade end, inverse range and active flag per camera.
float4 _TsukuyomiOutlineDistanceFadeParams;
NPRVaryings NPRContour(NPRAttributes v)
{
    NPRVaryings o = NPRVertex(v);
    if (_Outline <= 0 || _Surface >= NPR_ALPHA)
    {
        o.clip = float4(0, 0, 0, -1);
        return o;
    }
    float3 fade = _TsukuyomiOutlineDistanceFadeParams.xyz;
    float remaining = fade.z > 0 ? fade.x - distance(o.positionWS, GetCameraPositionWS()) : 1;
    float width = _Outline * (fade.z > 0 && fade.y > 0 ? saturate(remaining * fade.y) : 1);
    // Project the normal into pixel space before normalizing, including the target's Y flip.
    float4 normalCS = mul(GetWorldToHClipMatrix(), float4(o.normalWS, 0));
    float2 size = GetScaledScreenParams().xy;
    float2 axis = (normalCS.xy * o.clip.w - o.clip.xy * normalCS.w) * size;
    axis *= rsqrt(max(FLT_EPS, dot(axis, axis)));
    o.clip.xy += axis * (2 * width / size) * o.clip.w;
    o.distanceToFadeEnd = remaining;
#if UNITY_REVERSED_Z
    o.clip.z -= _OutlineDepth * o.clip.w;
#else
    o.clip.z += _OutlineDepth * o.clip.w;
#endif
    return o;
}
half4 NPRContourPixel(NPRVaryings v) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
    if (v.distanceToFadeEnd <= 0)
        discard;
    float4 t = NPRClippedBase(v.uv);
    float3 c = _OutlineColor.rgb * lerp(1.0.xxx, t.rgb * _BaseColor.rgb, _OutlineMix);
    return half4(TsukuyomiFoggedColor(c, v.vertexLightFog.w), 1);
}
float3 _LightDirection;
float3 _LightPosition;
NPRVaryings NPRShadow(NPRAttributes v)
{
    NPRVaryings o = NPRVertex(v);
#if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
    float3 L = SafeNormalize(_LightPosition - o.positionWS);
#else
    float3 L = _LightDirection;
#endif
    float3 pos = ApplyShadowBias(o.positionWS, o.normalWS, L);
    o.clip = ApplyShadowClamping(TransformWorldToHClip(pos));
    return o;
}
void NPRDepthCoverage(NPRVaryings v)
{
    NPRSolidCoverage(v.uv);
    NPRLodFade(v.clip);
}

float NPRDepthPixel(NPRVaryings v) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(v);
    NPRDepthCoverage(v);
    return v.clip.z;
}
void NPRDepthNormalPixel(NPRVaryings v, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC,
    out half4 outNormal : SV_Target0
#if defined(_WRITE_RENDERING_LAYERS)
    , out uint outLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
    NPRDepthCoverage(v);
    float side = IS_FRONT_VFACE(facing, 1, -1);
    NPRFrame f = NPRBasis(v, side);
    float4 packedNormal = SAMPLE_TEXTURE2D(_NormalMap, sampler_BaseMap, v.uv);
    float3 normal = NPRDecode(packedNormal, _NormalScale, false, f);
#if defined(_GBUFFER_NORMALS_OCT)
    float2 oct = PackNormalOctQuadEncode(normal);
    outNormal = half4(PackFloat2To888(saturate(oct * .5 + .5)), 0);
#else
    outNormal = half4(normal, 0);
#endif
#if defined(_WRITE_RENDERING_LAYERS)
    outLayers = EncodeMeshRenderingLayer();
#endif
}
#endif
