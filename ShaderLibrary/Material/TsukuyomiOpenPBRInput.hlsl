#ifndef TSUKUYOMI_OPENPBR_INPUT_INCLUDED
#define TSUKUYOMI_OPENPBR_INPUT_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/SurfaceType.hlsl"

// Keep the material constant buffer stable across variants for SRP Batcher.
CBUFFER_START(UnityPerMaterial)
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiPBRFields.hlsl"
float _OpenPBRDiffuseRoughness;
float _OpenPBRIOR;
float _OpenPBRAnisotropy;
float _OpenPBRCoatWeight;
float _OpenPBRCoatRoughness;
float _OpenPBRCoatIOR;
float4 _OpenPBRCoatColor;
float _OpenPBRCoatDarkening;
float _OpenPBRFuzzWeight;
float4 _OpenPBRFuzzColor;
float _OpenPBRFuzzRoughness;
float _OpenPBRCoatNormalScale;
CBUFFER_END

#ifdef UNITY_DOTS_INSTANCING_ENABLED

UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiPBRDOTSFields.hlsl"
    UNITY_DOTS_INSTANCED_PROP(float, _OpenPBRDiffuseRoughness)
    UNITY_DOTS_INSTANCED_PROP(float, _OpenPBRIOR)
    UNITY_DOTS_INSTANCED_PROP(float, _OpenPBRAnisotropy)
    UNITY_DOTS_INSTANCED_PROP(float, _OpenPBRCoatWeight)
    UNITY_DOTS_INSTANCED_PROP(float, _OpenPBRCoatRoughness)
    UNITY_DOTS_INSTANCED_PROP(float, _OpenPBRCoatIOR)
    UNITY_DOTS_INSTANCED_PROP(float4, _OpenPBRCoatColor)
    UNITY_DOTS_INSTANCED_PROP(float, _OpenPBRCoatDarkening)
    UNITY_DOTS_INSTANCED_PROP(float, _OpenPBRFuzzWeight)
    UNITY_DOTS_INSTANCED_PROP(float4, _OpenPBRFuzzColor)
    UNITY_DOTS_INSTANCED_PROP(float, _OpenPBRFuzzRoughness)
    UNITY_DOTS_INSTANCED_PROP(float, _OpenPBRCoatNormalScale)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiRMOEDOTS.hlsl"

static float unity_DOTS_Sampled_MicroShadowOpacity;
static float unity_DOTS_Sampled_RoughDiffuseStrength;

static float unity_DOTS_Sampled_OpenPBRDiffuseRoughness;
static float unity_DOTS_Sampled_OpenPBRIOR;
static float unity_DOTS_Sampled_OpenPBRAnisotropy;
static float unity_DOTS_Sampled_OpenPBRCoatWeight;
static float unity_DOTS_Sampled_OpenPBRCoatRoughness;
static float unity_DOTS_Sampled_OpenPBRCoatIOR;
static float4 unity_DOTS_Sampled_OpenPBRCoatColor;
static float unity_DOTS_Sampled_OpenPBRCoatDarkening;
static float unity_DOTS_Sampled_OpenPBRFuzzWeight;
static float4 unity_DOTS_Sampled_OpenPBRFuzzColor;
static float unity_DOTS_Sampled_OpenPBRFuzzRoughness;
static float unity_DOTS_Sampled_OpenPBRCoatNormalScale;

void SetupDOTSTsukuyomiPBRMaterialPropertyCaches()
{
    unity_DOTS_Sampled_OpenPBRDiffuseRoughness = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OpenPBRDiffuseRoughness);
    unity_DOTS_Sampled_OpenPBRIOR = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OpenPBRIOR);
    unity_DOTS_Sampled_OpenPBRAnisotropy = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OpenPBRAnisotropy);
    unity_DOTS_Sampled_OpenPBRCoatWeight = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OpenPBRCoatWeight);
    unity_DOTS_Sampled_OpenPBRCoatRoughness = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OpenPBRCoatRoughness);
    unity_DOTS_Sampled_OpenPBRCoatIOR = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OpenPBRCoatIOR);
    unity_DOTS_Sampled_OpenPBRCoatColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _OpenPBRCoatColor);
    unity_DOTS_Sampled_OpenPBRCoatDarkening = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OpenPBRCoatDarkening);
    unity_DOTS_Sampled_OpenPBRFuzzWeight = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OpenPBRFuzzWeight);
    unity_DOTS_Sampled_OpenPBRFuzzColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _OpenPBRFuzzColor);
    unity_DOTS_Sampled_OpenPBRFuzzRoughness = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OpenPBRFuzzRoughness);
    unity_DOTS_Sampled_OpenPBRCoatNormalScale = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OpenPBRCoatNormalScale);
    TsukuyomiCacheRMOESurface();
    unity_DOTS_Sampled_MicroShadowOpacity = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _MicroShadowOpacity);
    unity_DOTS_Sampled_RoughDiffuseStrength = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _RoughDiffuseStrength);
    TsukuyomiCacheRMOELighting();
}

#undef UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES
#define UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES() SetupDOTSTsukuyomiPBRMaterialPropertyCaches()

#define _OpenPBRDiffuseRoughness unity_DOTS_Sampled_OpenPBRDiffuseRoughness
#define _OpenPBRIOR unity_DOTS_Sampled_OpenPBRIOR
#define _OpenPBRAnisotropy unity_DOTS_Sampled_OpenPBRAnisotropy
#define _OpenPBRCoatWeight unity_DOTS_Sampled_OpenPBRCoatWeight
#define _OpenPBRCoatRoughness unity_DOTS_Sampled_OpenPBRCoatRoughness
#define _OpenPBRCoatIOR unity_DOTS_Sampled_OpenPBRCoatIOR
#define _OpenPBRCoatColor unity_DOTS_Sampled_OpenPBRCoatColor
#define _OpenPBRCoatDarkening unity_DOTS_Sampled_OpenPBRCoatDarkening
#define _OpenPBRFuzzWeight unity_DOTS_Sampled_OpenPBRFuzzWeight
#define _OpenPBRFuzzColor unity_DOTS_Sampled_OpenPBRFuzzColor
#define _OpenPBRFuzzRoughness unity_DOTS_Sampled_OpenPBRFuzzRoughness
#define _OpenPBRCoatNormalScale unity_DOTS_Sampled_OpenPBRCoatNormalScale
#define _MicroShadowOpacity unity_DOTS_Sampled_MicroShadowOpacity
#define _RoughDiffuseStrength unity_DOTS_Sampled_RoughDiffuseStrength

#endif

TEXTURE2D(_OpenPBRCoatNormalMap);
SAMPLER(sampler_OpenPBRCoatNormalMap);
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiRMOE.hlsl"

inline void InitializeTsukuyomiPBRSurfaceData(float2 uv, out SurfaceData outSurfaceData)
{
    TsukuyomiSampleRMOESurface(uv, true, outSurfaceData);
}

// Shared alias for future Tsukuyomi materials that pack roughness/metallic/AO/emission differently.
inline void InitializeTsukuyomiSurfaceData(float2 uv, out SurfaceData outSurfaceData)
{
    InitializeTsukuyomiPBRSurfaceData(uv, outSurfaceData);
}

#endif
