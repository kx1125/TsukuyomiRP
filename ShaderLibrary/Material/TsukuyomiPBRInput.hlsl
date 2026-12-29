#ifndef TSUKUYOMI_PBR_INPUT_INCLUDED
#define TSUKUYOMI_PBR_INPUT_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/SurfaceType.hlsl"

// Keep the material constant buffer stable across variants for SRP Batcher.
CBUFFER_START(UnityPerMaterial)
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiPBRFields.hlsl"
CBUFFER_END

#ifdef UNITY_DOTS_INSTANCING_ENABLED

UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiPBRDOTSFields.hlsl"
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiRMOEDOTS.hlsl"

static float unity_DOTS_Sampled_MicroShadowOpacity;
static float unity_DOTS_Sampled_RoughDiffuseStrength;

void SetupDOTSTsukuyomiPBRMaterialPropertyCaches()
{
    TsukuyomiCacheRMOESurface();
    unity_DOTS_Sampled_MicroShadowOpacity = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _MicroShadowOpacity);
    unity_DOTS_Sampled_RoughDiffuseStrength = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _RoughDiffuseStrength);
    TsukuyomiCacheRMOELighting();
}

#undef UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES
#define UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES() SetupDOTSTsukuyomiPBRMaterialPropertyCaches()

#define _MicroShadowOpacity unity_DOTS_Sampled_MicroShadowOpacity
#define _RoughDiffuseStrength unity_DOTS_Sampled_RoughDiffuseStrength

#endif

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiRMOE.hlsl"

inline void InitializeTsukuyomiPBRSurfaceData(float2 uv, out SurfaceData outSurfaceData)
{
    // Lit applies Multiply to the complete lighting result.
    TsukuyomiSampleRMOESurface(uv, false, outSurfaceData);
}

// Shared alias for future Tsukuyomi materials that pack roughness/metallic/AO/emission differently.
inline void InitializeTsukuyomiSurfaceData(float2 uv, out SurfaceData outSurfaceData)
{
    InitializeTsukuyomiPBRSurfaceData(uv, outSurfaceData);
}

#endif
