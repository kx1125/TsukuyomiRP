#ifndef TOON_ENVIRONMENT_COMMON_INPUT_INCLUDED
#define TOON_ENVIRONMENT_COMMON_INPUT_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/SurfaceType.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Toon/ToonSurfaceData.hlsl"

// Keep the material constant buffer stable across variants for SRP Batcher.
CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
float4 _BaseMap_TexelSize;
float4 _BumpMap_ST;
float4 _EnvironmentMap_TexelSize;
float4 _CurveMap_ST;
float4 _NoiseMap_ST;
float _CurveUVChannel;
float _EnvironmentReflectionSource;
float _SrcBlend;
float _DstBlend;
half4 _BaseColor;
half4 _EmissionColor;
half _Cutoff;
half _Roughness;
half _Metallic;
half _BumpScale;
half _OcclusionStrength;
half _ClearCoatMask;
half _ClearCoatSmoothness;

half _RoughDiffuseStrength;
half _IndirectSpecularFGDStrength;
half _IndirectDiffuseIntensity;
half _IndirectSpecularIntensity;
half _HorizonOcclusionPower;

half _Fsr3ReactiveScale;
half _Fsr3CompositionScale;

half4 _ShadowColor;
half _ShadowPosition;
half _ShadowSmoothness;
half4 _SpecularColor;
half _SpecularPosition;
half _SpecularSmoothness;
half4 _EdgeLightColor;
half _EdgeLightPosition;
half _EdgeLightSmoothness;
half _EdgeNoiseContrast;
float4 _RimOriginBias;
half4 _RimColor;
half _RimWidth;
half _RimNoiseStrength;
float _RimReferenceDistance;
half _RimDistanceFade;
half _RimPosition;
half _RimSmoothness;
half _FresnelPosition;
half _FresnelSmoothness;
half4 _FresnelColor;
half4 _OutlineColor;
float _OutlineWidth;
float _OutlineNormalSource;
UNITY_TEXTURE_STREAMING_DEBUG_VARS;
CBUFFER_END

#ifdef UNITY_DOTS_INSTANCING_ENABLED

UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
    UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
    UNITY_DOTS_INSTANCED_PROP(float4, _EmissionColor)
    UNITY_DOTS_INSTANCED_PROP(float, _Cutoff)
    UNITY_DOTS_INSTANCED_PROP(float, _Roughness)
    UNITY_DOTS_INSTANCED_PROP(float, _Metallic)
    UNITY_DOTS_INSTANCED_PROP(float, _BumpScale)
    UNITY_DOTS_INSTANCED_PROP(float, _OcclusionStrength)
    UNITY_DOTS_INSTANCED_PROP(float, _ClearCoatMask)
    UNITY_DOTS_INSTANCED_PROP(float, _ClearCoatSmoothness)
    UNITY_DOTS_INSTANCED_PROP(float, _RoughDiffuseStrength)
    UNITY_DOTS_INSTANCED_PROP(float, _EnvironmentReflectionSource)
    UNITY_DOTS_INSTANCED_PROP(float, _IndirectSpecularFGDStrength)
    UNITY_DOTS_INSTANCED_PROP(float, _IndirectDiffuseIntensity)
    UNITY_DOTS_INSTANCED_PROP(float, _IndirectSpecularIntensity)
    UNITY_DOTS_INSTANCED_PROP(float, _HorizonOcclusionPower)
    UNITY_DOTS_INSTANCED_PROP(float, _Fsr3ReactiveScale)
    UNITY_DOTS_INSTANCED_PROP(float, _Fsr3CompositionScale)
    UNITY_DOTS_INSTANCED_PROP(float4, _ShadowColor)
    UNITY_DOTS_INSTANCED_PROP(float, _ShadowPosition)
    UNITY_DOTS_INSTANCED_PROP(float, _ShadowSmoothness)
    UNITY_DOTS_INSTANCED_PROP(float4, _SpecularColor)
    UNITY_DOTS_INSTANCED_PROP(float, _SpecularPosition)
    UNITY_DOTS_INSTANCED_PROP(float, _SpecularSmoothness)
    UNITY_DOTS_INSTANCED_PROP(float4, _OutlineColor)
    UNITY_DOTS_INSTANCED_PROP(float, _OutlineWidth)
    UNITY_DOTS_INSTANCED_PROP(float, _OutlineNormalSource)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiRMOEDOTS.hlsl"

static float unity_DOTS_Sampled_RoughDiffuseStrength;
static float unity_DOTS_Sampled_EnvironmentReflectionSource;
static float4 unity_DOTS_Sampled_ShadowColor;
static float unity_DOTS_Sampled_ShadowPosition;
static float unity_DOTS_Sampled_ShadowSmoothness;
static float4 unity_DOTS_Sampled_SpecularColor;
static float unity_DOTS_Sampled_SpecularPosition;
static float unity_DOTS_Sampled_SpecularSmoothness;
static float4 unity_DOTS_Sampled_OutlineColor;
static float unity_DOTS_Sampled_OutlineWidth;
static float unity_DOTS_Sampled_OutlineNormalSource;

void SetupDOTSTsukuyomiPBRMaterialPropertyCaches()
{
    TsukuyomiCacheRMOESurface();
    unity_DOTS_Sampled_RoughDiffuseStrength = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _RoughDiffuseStrength);
    unity_DOTS_Sampled_EnvironmentReflectionSource = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _EnvironmentReflectionSource);
    TsukuyomiCacheRMOELighting();
    unity_DOTS_Sampled_ShadowColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _ShadowColor);
    unity_DOTS_Sampled_ShadowPosition = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _ShadowPosition);
    unity_DOTS_Sampled_ShadowSmoothness = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _ShadowSmoothness);
    unity_DOTS_Sampled_SpecularColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SpecularColor);
    unity_DOTS_Sampled_SpecularPosition = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _SpecularPosition);
    unity_DOTS_Sampled_SpecularSmoothness = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _SpecularSmoothness);
    unity_DOTS_Sampled_OutlineColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _OutlineColor);
    unity_DOTS_Sampled_OutlineWidth = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OutlineWidth);
    unity_DOTS_Sampled_OutlineNormalSource = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OutlineNormalSource);
}

#undef UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES
#define UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES() SetupDOTSTsukuyomiPBRMaterialPropertyCaches()

#define _RoughDiffuseStrength unity_DOTS_Sampled_RoughDiffuseStrength
#define _EnvironmentReflectionSource unity_DOTS_Sampled_EnvironmentReflectionSource
#define _ShadowColor unity_DOTS_Sampled_ShadowColor
#define _ShadowPosition unity_DOTS_Sampled_ShadowPosition
#define _ShadowSmoothness unity_DOTS_Sampled_ShadowSmoothness
#define _SpecularColor unity_DOTS_Sampled_SpecularColor
#define _SpecularPosition unity_DOTS_Sampled_SpecularPosition
#define _SpecularSmoothness unity_DOTS_Sampled_SpecularSmoothness
#define _OutlineColor unity_DOTS_Sampled_OutlineColor
#define _OutlineWidth unity_DOTS_Sampled_OutlineWidth
#define _OutlineNormalSource unity_DOTS_Sampled_OutlineNormalSource

#endif

// The default normal transform keeps the authored albedo alignment. The
// shared depth-normals pass uses this same transform for its normal sample.
#define TSUKUYOMI_NORMAL_MAP_UV(baseUV) TRANSFORM_TEX(baseUV, _BumpMap)
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiRMOE.hlsl"

TEXTURE2D(_CurveMap);
SAMPLER(sampler_CurveMap);
TEXTURE2D(_NoiseMap);
SAMPLER(sampler_NoiseMap);
TEXTURE2D(_EnvironmentMap);
SAMPLER(sampler_Trilinear_RepeatU_ClampV);

inline void InitializeToonEnvironmentCommonSurfaceData(float2 uv, out ToonSurfaceData outSurfaceData)
{
    SurfaceData base;
    TsukuyomiSampleRMOESurface(uv, true, base);
    outSurfaceData.alpha = base.alpha;
    outSurfaceData.albedo = base.albedo;
    outSurfaceData.metallic = base.metallic;
    outSurfaceData.specular = base.specular;
    outSurfaceData.smoothness = base.smoothness;
    outSurfaceData.normalTS = base.normalTS;
    outSurfaceData.occlusion = base.occlusion;
#if defined(_EMISSION)
    outSurfaceData.emission = base.emission;
#else
    outSurfaceData.emission = 0.0h;
#endif
    outSurfaceData.clearCoatMask = base.clearCoatMask;
    outSurfaceData.clearCoatSmoothness = base.clearCoatSmoothness;
    outSurfaceData.ToonData = 0.0;
}

// Only the forward pass uses edge lighting. Meta receives already transformed base UVs.
inline float4 SampleToonEnvironmentLightingMasks(float2 curveUV, float2 baseUV)
{
    half curvature = SAMPLE_TEXTURE2D(_CurveMap, sampler_CurveMap, TRANSFORM_TEX(curveUV, _CurveMap)).r;
    // Neutral bakes sit near 129/255. Suppress small variations on flat faces
    // before applying noise, retaining the original response on defined bevels.
    half edgeMask = saturate(curvature * 2.0h - 1.0h);
    edgeMask *= smoothstep(136.0h / 255.0h, 144.0h / 255.0h, curvature);
    half noise = SAMPLE_TEXTURE2D(_NoiseMap, sampler_NoiseMap, TRANSFORM_TEX(baseUV, _NoiseMap)).r;
    // Keep the depth rim on the raw sample. Thin bevels can use lower contrast.
    half edgeNoise = lerp(noise, 0.5h, 1.0h - _EdgeNoiseContrast);
    return float4(edgeMask, noise, edgeNoise, 0.0);
}

#endif
