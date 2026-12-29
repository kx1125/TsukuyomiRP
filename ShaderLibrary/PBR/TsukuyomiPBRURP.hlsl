#ifndef TSUKUYOMI_PBR_URP_INCLUDED
#define TSUKUYOMI_PBR_URP_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiLightingData.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/PBR/TsukuyomiPBRLighting.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiPcssShadow.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiGlobalIllumination.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiLightLoop.hlsl"

URP_LIGHT_ACCUM4 TsukuyomiFragmentPBR(InputData inputData, SurfaceData surfaceData, half3 geometricNormalWS)
{
#if defined(_SPECULARHIGHLIGHTS_OFF)
    bool specularHighlightsOff = true;
#else
    bool specularHighlightsOff = false;
#endif

    BRDFData brdfData;
    InitializeBRDFData(surfaceData, brdfData);

#if defined(DEBUG_DISPLAY)
    half4 debugColor;
    if (CanDebugOverrideOutputColor(inputData, surfaceData, brdfData, debugColor))
    {
        return debugColor;
    }
#endif

    BRDFData brdfDataClearCoat = CreateClearCoatBRDFData(surfaceData, brdfData);
    half4 shadowMask = CalculateShadowMask(inputData);
    TsukuyomiBRDFOcclusionFactor brdfOcclusionFactor = TsukuyomiEvaluateBRDFOcclusion(
        inputData, brdfData, surfaceData.metallic, surfaceData.occlusion);

    uint meshRenderingLayers = GetMeshRenderingLayer();
#if TSUKUYOMI_PCSS_SCREEN_SHADOWS
    TsukuyomiPcssShadow shadow;
    Light mainLight = TsukuyomiGetPcssMainLight(inputData, shadowMask, shadow);
#else
    Light mainLight = TsukuyomiMainLight(inputData, shadowMask);
#endif

    MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);

    TsukuyomiLightingData lightingData = TsukuyomiCreateLightingData(inputData, surfaceData);
    lightingData.giColor = TsukuyomiGlobalIllumination(brdfData, brdfDataClearCoat, surfaceData.clearCoatMask,
        inputData.bakedGI, brdfOcclusionFactor, inputData.positionWS,
        inputData.normalWS, inputData.viewDirectionWS,
        inputData.normalizedScreenSpaceUV, meshRenderingLayers, geometricNormalWS);

    TSUKUYOMI_IF_LIGHT_LAYER_MATCHES(mainLight, meshRenderingLayers)
    {
#if TSUKUYOMI_PCSS_SCREEN_SHADOWS
        half3 diffuseShadow = mainLight.shadowAttenuation;
        UNITY_BRANCH
        if (_TsukuyomiPcssShadowRampIntensity > 0.0 && shadow.strength > 0.0)
        {
            half3 rampShadow = TsukuyomiEvaluatePcssDiffuseShadow(shadow, 1.0h, shadow.baked);
            diffuseShadow = lerp(diffuseShadow, rampShadow, _TsukuyomiPcssShadowRampIntensity);
        }
        lightingData.mainLightColor = TsukuyomiLightingPhysicallyBased(brdfData, brdfDataClearCoat,
            mainLight.color, mainLight.direction, mainLight.distanceAttenuation, surfaceData.occlusion,
            inputData.normalWS, inputData.viewDirectionWS, surfaceData.clearCoatMask, specularHighlightsOff,
            brdfOcclusionFactor, diffuseShadow, mainLight.shadowAttenuation);
#else
        lightingData.mainLightColor = TsukuyomiLightingPhysicallyBased(brdfData, brdfDataClearCoat,
            mainLight, inputData, surfaceData, specularHighlightsOff, brdfOcclusionFactor);
#endif
    }

#if defined(_ADDITIONAL_LIGHTS)
    TSUKUYOMI_ADDITIONAL_LIGHTS(light, shadowMask, meshRenderingLayers,
        lightingData.additionalLightsColor += TsukuyomiLightingPhysicallyBased(
            brdfData, brdfDataClearCoat, light, inputData, surfaceData, specularHighlightsOff, brdfOcclusionFactor));
#endif

#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    lightingData.vertexLightingColor += inputData.vertexLighting * brdfData.diffuse;
    #if TSUKUYOMI_CAPTURE_DIFFUSE
    tsukuyomiDirectDiffuse += inputData.vertexLighting * brdfData.diffuse;
    #endif
#endif

    return TsukuyomiFinishLighting(lightingData, surfaceData.alpha);
}

URP_LIGHT_ACCUM4 TsukuyomiFragmentPBR(InputData inputData, SurfaceData surfaceData)
{
    return TsukuyomiFragmentPBR(inputData, surfaceData, inputData.normalWS);
}

#endif
