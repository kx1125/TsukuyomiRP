#ifndef TSUKUYOMI_LIGHTING_DATA_INCLUDED
#define TSUKUYOMI_LIGHTING_DATA_INCLUDED

// Declare the diffuse history target before URP globals to preserve binding
// order in variants that also use the clustered light lists.
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiDiffuseMrt.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonLighting.hlsl"
// URP GlobalIllumination calls EnvironmentBRDF, including in non-Lit passes.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/BRDF.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Debug/Debugging3D.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GlobalIllumination.hlsl"

#if defined(LIGHTMAP_ON)
    #define TSUKUYOMI_DECLARE_LIGHTMAP_OR_SH(lmName, shName, index) float2 lmName : TEXCOORD##index
    #define TSUKUYOMI_OUTPUT_LIGHTMAP_UV(lightmapUV, lightmapScaleOffset, OUT) OUT.xy = lightmapUV.xy * lightmapScaleOffset.xy + lightmapScaleOffset.zw;
    #define TSUKUYOMI_OUTPUT_SH4(absolutePositionWS, normalWS, viewDir, OUT, OUT_OCCLUSION)
#else
    #define TSUKUYOMI_DECLARE_LIGHTMAP_OR_SH(lmName, shName, index) half3 shName : TEXCOORD##index
    #define TSUKUYOMI_OUTPUT_LIGHTMAP_UV(lightmapUV, lightmapScaleOffset, OUT)
    #ifdef USE_APV_PROBE_OCCLUSION
        #define TSUKUYOMI_OUTPUT_SH4(absolutePositionWS, normalWS, viewDir, OUT, OUT_OCCLUSION) OUT.xyz = SampleProbeSHVertex(absolutePositionWS, normalWS, viewDir, OUT_OCCLUSION)
    #else
        #define TSUKUYOMI_OUTPUT_SH4(absolutePositionWS, normalWS, viewDir, OUT, OUT_OCCLUSION) OUT.xyz = SampleProbeSHVertex(absolutePositionWS, normalWS, viewDir)
    #endif
#endif

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiUrpLighting.hlsl"

half3 TsukuyomiLightingLambert(half3 lightColor, half3 lightDir, half3 normal)
{
    half NdotL = saturate(dot(normal, lightDir));
    return lightColor * NdotL;
}

half3 TsukuyomiVertexLighting(float3 positionWS, half3 normalWS)
{
    half3 vertexLightColor = half3(0.0h, 0.0h, 0.0h);

#ifdef _ADDITIONAL_LIGHTS_VERTEX
    uint lightsCount = GetAdditionalLightsCount();
    uint meshRenderingLayers = GetMeshRenderingLayer();

    LIGHT_LOOP_BEGIN(lightsCount)
        Light light = GetAdditionalLight(lightIndex, positionWS);

        #ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
        #endif
        {
            half3 lightColor = light.color * light.distanceAttenuation;
            vertexLightColor += TsukuyomiLightingLambert(lightColor, light.direction, normalWS);
        }
    LIGHT_LOOP_END
#endif

    return vertexLightColor;
}

struct TsukuyomiLightingData
{
    URP_LIGHT_ACCUM3 giColor;
    URP_LIGHT_ACCUM3 mainLightColor;
    URP_LIGHT_ACCUM3 additionalLightsColor;
    URP_LIGHT_ACCUM3 vertexLightingColor;
    URP_LIGHT_ACCUM3 emissionColor;
};

URP_LIGHT_ACCUM3 TsukuyomiCalculateLightingColor(TsukuyomiLightingData lightingData, half3 albedo)
{
    URP_LIGHT_ACCUM3 lightingColor = half3(0.0h, 0.0h, 0.0h);

    if (IsOnlyAOLightingFeatureEnabled())
    {
        return lightingData.giColor;
    }

    if (IsLightingFeatureEnabled(DEBUGLIGHTINGFEATUREFLAGS_GLOBAL_ILLUMINATION))
    {
        lightingColor += lightingData.giColor;
    }

    if (IsLightingFeatureEnabled(DEBUGLIGHTINGFEATUREFLAGS_MAIN_LIGHT))
    {
        lightingColor += lightingData.mainLightColor;
    }

    if (IsLightingFeatureEnabled(DEBUGLIGHTINGFEATUREFLAGS_ADDITIONAL_LIGHTS))
    {
        lightingColor += lightingData.additionalLightsColor;
    }

    if (IsLightingFeatureEnabled(DEBUGLIGHTINGFEATUREFLAGS_VERTEX_LIGHTING))
    {
        lightingColor += lightingData.vertexLightingColor;
    }

    lightingColor *= albedo;

    if (IsLightingFeatureEnabled(DEBUGLIGHTINGFEATUREFLAGS_EMISSION))
    {
        lightingColor += lightingData.emissionColor;
    }

    return lightingColor;
}

URP_LIGHT_ACCUM4 TsukuyomiCalculateFinalColor(TsukuyomiLightingData lightingData, half alpha)
{
    return URP_LIGHT_ACCUM4(TsukuyomiCalculateLightingColor(lightingData, 1.0h), alpha);
}

URP_LIGHT_ACCUM4 TsukuyomiFinishLighting(TsukuyomiLightingData lightingData, half alpha)
{
#if REAL_IS_HALF && !defined(_EXPOSURE)
    return min(TsukuyomiCalculateFinalColor(lightingData, alpha), HALF_MAX);
#else
    return TsukuyomiCalculateFinalColor(lightingData, alpha);
#endif
}

TsukuyomiLightingData TsukuyomiCreateLightingData(InputData inputData, half3 emission)
{
    TsukuyomiLightingData lightingData;
    lightingData.giColor = inputData.bakedGI;
    lightingData.emissionColor = emission;
    lightingData.vertexLightingColor = half3(0.0h, 0.0h, 0.0h);
    lightingData.mainLightColor = half3(0.0h, 0.0h, 0.0h);
    lightingData.additionalLightsColor = half3(0.0h, 0.0h, 0.0h);
    return lightingData;
}

TsukuyomiLightingData TsukuyomiCreateLightingData(InputData inputData, SurfaceData surfaceData)
{
    return TsukuyomiCreateLightingData(inputData, surfaceData.emission);
}

#endif
