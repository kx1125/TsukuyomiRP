#ifndef TSUKUYOMI_LIGHTING_TOON_INCLUDED
#define TSUKUYOMI_LIGHTING_TOON_INCLUDED

// Compatibility for shaders using the original public Toon include and overloads.
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Toon/TsukuyomiToonURP.hlsl"

half3 TsukuyomiLightingToon(ToonBRDFData brdfData, ToonBRDFData brdfDataClearCoat,
    half3 lightColor, float3 lightDirectionWS,
    float distanceAttenuation, half shadowAttenuation, half occlusion,
    float3 normalWS, float3 viewDirectionWS, float3 positionWS, float2 normalizedScreenSpaceUV,
    half clearCoatMask, TsukuyomiBRDFOcclusionFactor aoFactor, half4 diffuseOverride = 0.0h)
{
    TsukuyomiToonRim rim = TsukuyomiPrepareToonRim(positionWS, normalWS, brdfData.ToonData.y);
    return TsukuyomiToonDirect(brdfData, rim, lightColor, lightDirectionWS, distanceAttenuation, shadowAttenuation,
        normalWS, viewDirectionWS, positionWS, normalizedScreenSpaceUV, aoFactor, diffuseOverride);
}

half3 TsukuyomiLightingToon(ToonBRDFData brdfData, ToonBRDFData brdfDataClearCoat, Light light,
    InputData inputData, ToonSurfaceData surfaceData, TsukuyomiBRDFOcclusionFactor aoFactor, half4 diffuseOverride = 0.0h)
{
    TsukuyomiToonRim rim = TsukuyomiPrepareToonRim(inputData.positionWS, inputData.normalWS, brdfData.ToonData.y);
    return TsukuyomiEvaluateToonLight(brdfData, rim, light, inputData, aoFactor, diffuseOverride);
}

// Keep the existing entry points for external Toon includes.
URP_LIGHT_ACCUM4 TsukuyomiFragmentToon(InputData inputData, ToonSurfaceData surfaceData)
{
    return TsukuyomiFragmentToon(inputData, surfaceData, inputData.normalWS);
}

half3 ToonGlobalIllumination(ToonBRDFData brdfData, half3 bakedGI, TsukuyomiBRDFOcclusionFactor aoFactor,
    half3 normalWS, half3 viewDirectionWS, float3 positionWS, float2 screenUV)
{
    return ToonGlobalIllumination(brdfData, bakedGI, aoFactor, normalWS, viewDirectionWS, positionWS, screenUV, normalWS);
}

#endif
