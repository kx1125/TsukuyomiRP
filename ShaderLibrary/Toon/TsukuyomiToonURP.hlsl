#ifndef TSUKUYOMI_TOON_URP_INCLUDED
#define TSUKUYOMI_TOON_URP_INCLUDED

#include "TsukuyomiToonLighting.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Toon/ToonDebugging3D.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiEnvironmentReflection.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiLightingData.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiPcssShadow.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiLightLoop.hlsl"

float4 _TsukuyomiPcssPenumbraTint;

Light TsukuyomiGetToonMainLight(InputData inputData, half4 shadowMask, out half4 diffuseOverride)
{
    diffuseOverride = 0.0h;
#if defined(_SURFACE_TYPE_TRANSPARENT)
    // The screen shadow belongs to the opaque surface behind this fragment.
    return TsukuyomiTransparentMainLight(inputData.positionWS, shadowMask);
#elif TSUKUYOMI_PCSS_SCREEN_SHADOWS && !defined(_RECEIVE_SHADOWS_OFF)
    TsukuyomiPcssShadow shadow;
    Light light = TsukuyomiGetPcssMainLight(inputData, shadowMask, shadow);
    half normalLight = dot(inputData.normalWS, light.direction) * 0.5h + 0.5h;
    UNITY_BRANCH
    if (_TsukuyomiPcssShadowRampIntensity > 0.0 && shadow.strength > 0.0)
    {
        half3 unshadowed = TsukuyomiToonRamp(normalLight, _ShadowPosition, _ShadowSmoothness, 1.0h);
        half3 baked = TsukuyomiToonRamp(normalLight, _ShadowPosition, _ShadowSmoothness, shadow.baked);
        half3 response = TsukuyomiEvaluatePcssDiffuseShadow(shadow, unshadowed, baked);
        diffuseOverride = half4(response, _TsukuyomiPcssShadowRampIntensity);
    }
    else
    {
        float band = 4.0 * shadow.visibility * (1.0 - shadow.visibility);
        band = lerp(band, band * band, _TsukuyomiPcssPenumbraTint.w);
        half3 tint = 1.0 + _TsukuyomiPcssPenumbraTint.rgb * (band * shadow.strength * (1.0 - shadow.fade));
        diffuseOverride = half4(TsukuyomiToonRamp(normalLight, _ShadowPosition, _ShadowSmoothness, light.shadowAttenuation) * tint, 1.0h);
    }
    return light;
#else
    return TsukuyomiMainLight(inputData, shadowMask);
#endif
}

half3 TsukuyomiToonEnvironmentReflection(float3 reflectVector, float3 positionWS,
    half perceptualRoughness, float2 screenUV)
{
    // Planar receivers take priority in either mode. Probe mode shares OpenPBR's
    // URP path, including box projection, blending, the atlas and sky fallback.
    half3 radiance = 0.0h;
    UNITY_BRANCH
    if (_EnvironmentReflectionSource > 0.5 || TsukuyomiHasPlanarReflection())
    {
        radiance = TsukuyomiGlossyEnvironmentReflection(reflectVector, positionWS, perceptualRoughness, 1.0h, screenUV);
    }
    else
    {
        float2 uv = DirectionToLatLongCoordinate(reflectVector);
        uint maxMip = (uint)log2(max(1.0, max(_EnvironmentMap_TexelSize.z, _EnvironmentMap_TexelSize.w)));
        half mip = PerceptualRoughnessToMipmapLevel(perceptualRoughness, maxMip);
        radiance = SAMPLE_TEXTURE2D_LOD(_EnvironmentMap, sampler_Trilinear_RepeatU_ClampV, uv, mip).rgb;
#if defined(_SCREEN_SPACE_REFLECTION) && !defined(_SCREENSPACEREFLECTIONS_OFF)
        // Keep the authored map behind partial SSR hits, in lighting space.
        half4 ssr = GetScreenSpaceReflection(screenUV, positionWS, perceptualRoughness);
        radiance = lerp(radiance, ssr.rgb * GetInvPreExposureMultiplier(), ssr.a);
#endif
    }
    return radiance;
}

half3 ToonGlobalIllumination(ToonBRDFData brdfData, half3 bakedGI, TsukuyomiBRDFOcclusionFactor aoFactor,
    half3 normalWS, half3 viewDirectionWS, float3 positionWS, float2 screenUV, half3 geometricNormalWS)
{
    if (IsOnlyAOLightingFeatureEnabled())
    {
        return aoFactor.indirectAmbientOcclusion + aoFactor.indirectSpecularOcclusion;
    }

    half3 indirectDiffuse = bakedGI * brdfData.diffuse * aoFactor.indirectAmbientOcclusion * _IndirectDiffuseIntensity;
#if defined(_ENVIRONMENTREFLECTIONS_OFF)
    return indirectDiffuse;
#else
    float3 reflectVector = reflect(-float3(viewDirectionWS), float3(normalWS));
    half3 indirectSpecular = TsukuyomiToonEnvironmentReflection(reflectVector, positionWS,
        brdfData.perceptualRoughness, screenUV);

    half NoV = saturate(dot(normalWS, viewDirectionWS));
    half fresnelTerm = Pow4(1.0h - NoV);
    half horizon = saturate(1.0h + dot(reflectVector, geometricNormalWS));
    indirectSpecular *= pow(horizon, _HorizonOcclusionPower);
    indirectSpecular *= ToonEnvironmentBRDFSpecularDFG(brdfData, NoV, fresnelTerm)
        * aoFactor.indirectSpecularOcclusion * _IndirectSpecularIntensity;
    return indirectDiffuse + indirectSpecular;
#endif
}

TsukuyomiBRDFOcclusionFactor TsukuyomiToonOcclusion(InputData inputData, ToonSurfaceData surfaceData, ToonBRDFData brdfData)
{
    return TsukuyomiEvaluateBRDFOcclusion(inputData, TsukuyomiToonBaseBRDF(brdfData),
        surfaceData.metallic, surfaceData.occlusion);
}

half3 TsukuyomiEvaluateToonLight(ToonBRDFData brdfData, inout TsukuyomiToonRim rim,
    Light light, InputData inputData,
    TsukuyomiBRDFOcclusionFactor aoFactor, half4 diffuseOverride = 0.0h)
{
    return TsukuyomiToonDirect(brdfData, rim, light.color, light.direction,
        light.distanceAttenuation, light.shadowAttenuation,
        inputData.normalWS, inputData.viewDirectionWS, inputData.positionWS,
        inputData.normalizedScreenSpaceUV, aoFactor, diffuseOverride);
}

URP_LIGHT_ACCUM4 TsukuyomiFragmentToon(InputData inputData, ToonSurfaceData surfaceData, half3 geometricNormalWS)
{
    // Filter highlights smaller than a pixel before building the BRDF so the
    // toon mask and GGX amplitude use the same antialiased roughness.
    surfaceData.smoothness = GeometricNormalFiltering(surfaceData.smoothness, inputData.normalWS, 0.25, 0.1);

    ToonBRDFData brdfData;
    InitializeToonBRDFData(surfaceData, brdfData);

#if defined(DEBUG_DISPLAY)
    half4 debugColor;
    if (CanDebugOverrideOutputColor(inputData, surfaceData, brdfData, debugColor))
    {
        return debugColor;
    }
#endif

#if defined(_CLEARCOAT) || defined(_CLEARCOATMAP)
    CreateToonClearCoatBRDFData(surfaceData, brdfData);
#endif
    half4 shadowMask = CalculateShadowMask(inputData);
    TsukuyomiBRDFOcclusionFactor brdfOcclusionFactor = TsukuyomiToonOcclusion(inputData, surfaceData, brdfData);

    TsukuyomiToonRim rim = TsukuyomiPrepareToonRim(inputData.positionWS, inputData.normalWS, brdfData.ToonData.y);
    uint meshRenderingLayers = GetMeshRenderingLayer();
    half4 mainDiffuseOverride;
    Light mainLight = TsukuyomiGetToonMainLight(inputData, shadowMask, mainDiffuseOverride);

    MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);

    TsukuyomiLightingData lightingData = TsukuyomiCreateLightingData(inputData, surfaceData.emission);
    lightingData.giColor = ToonGlobalIllumination(brdfData, inputData.bakedGI, brdfOcclusionFactor,
        inputData.normalWS, inputData.viewDirectionWS, inputData.positionWS, inputData.normalizedScreenSpaceUV, geometricNormalWS);

    TSUKUYOMI_IF_LIGHT_LAYER_MATCHES(mainLight, meshRenderingLayers)
    {
        lightingData.mainLightColor = TsukuyomiEvaluateToonLight(brdfData, rim,
            mainLight, inputData, brdfOcclusionFactor, mainDiffuseOverride);
    }

#if defined(_ADDITIONAL_LIGHTS)
    TSUKUYOMI_ADDITIONAL_LIGHTS(light, shadowMask, meshRenderingLayers,
        lightingData.additionalLightsColor += TsukuyomiEvaluateToonLight(
            brdfData, rim, light, inputData, brdfOcclusionFactor));
#elif defined(_ADDITIONAL_LIGHTS_VERTEX)
    // Vertex irradiance has no per-light direction for a ramp, highlight or rim.
    lightingData.vertexLightingColor = inputData.vertexLighting * brdfData.diffuse * brdfOcclusionFactor.directAmbientOcclusion;
    #if TSUKUYOMI_CAPTURE_DIFFUSE
        tsukuyomiDirectDiffuse += lightingData.vertexLightingColor;
    #endif
#endif

    return TsukuyomiFinishLighting(lightingData, surfaceData.alpha);
}

#endif
