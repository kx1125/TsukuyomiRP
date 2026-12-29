#ifndef TSUKUYOMI_GLOBAL_ILLUMINATION_INCLUDED
#define TSUKUYOMI_GLOBAL_ILLUMINATION_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/BRDF.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GlobalIllumination.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiEvaluateMaterial.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiBRDF.hlsl"

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiEnvironmentReflection.hlsl"

half3 TsukuyomiEnvironmentBRDFSpecularDFG(BRDFData brdfData, half NoV, half fresnelTerm)
{
    half3 dfgSpecular = TsukuyomiAnalyticDFG(brdfData, NoV);
    half3 urpSpecular = EnvironmentBRDFSpecular(brdfData, fresnelTerm);
    return lerp(urpSpecular, dfgSpecular, saturate(_IndirectSpecularFGDStrength));
}

half3 TsukuyomiGlobalIllumination(BRDFData brdfData, BRDFData brdfDataClearCoat, float clearCoatMask,
    half3 bakedGI, TsukuyomiBRDFOcclusionFactor aoFactor, float3 positionWS,
    half3 normalWS, half3 viewDirectionWS, float2 normalizedScreenSpaceUV,
    uint renderingLayers, half3 geometricNormalWS)
{
    half3 reflectVector = reflect(-viewDirectionWS, normalWS);
    half NoV = saturate(dot(normalWS, viewDirectionWS));
    half fresnelTerm = Pow4(1.0h - NoV);

    half3 indirectDiffuse = bakedGI;
    half3 indirectSpecular = TsukuyomiGlossyEnvironmentReflection(
        reflectVector, positionWS, brdfData.perceptualRoughness, 1.0h, normalizedScreenSpaceUV);

    // Filament-style horizon falloff reduces reflection leaks near grazing normal-map angles.
    half horizon = saturate(1.0h + dot(reflectVector, geometricNormalWS));
    indirectSpecular *= (_HorizonOcclusionPower > 0.0h ? pow(horizon, _HorizonOcclusionPower) : 1.0h);

    indirectDiffuse = indirectDiffuse * brdfData.diffuse * aoFactor.indirectAmbientOcclusion * _IndirectDiffuseIntensity;
    indirectSpecular = indirectSpecular * TsukuyomiEnvironmentBRDFSpecularDFG(brdfData, NoV, fresnelTerm) * aoFactor.indirectSpecularOcclusion * _IndirectSpecularIntensity;

    half3 color = indirectDiffuse + indirectSpecular;

    if (IsOnlyAOLightingFeatureEnabled())
    {
        color = aoFactor.indirectAmbientOcclusion + aoFactor.indirectSpecularOcclusion;
    }

#if defined(_CLEARCOAT) || defined(_CLEARCOATMAP)
    half3 coatIndirectSpecular = TsukuyomiGlossyEnvironmentReflection(
        reflectVector, positionWS, brdfDataClearCoat.perceptualRoughness, 1.0h, normalizedScreenSpaceUV);
    half3 coatColor = EnvironmentBRDFClearCoat(brdfDataClearCoat, clearCoatMask, coatIndirectSpecular, fresnelTerm);
    half coatFresnel = kDielectricSpec.x + kDielectricSpec.a * fresnelTerm;
    color = color * (1.0h - coatFresnel * clearCoatMask) + coatColor * aoFactor.indirectSpecularOcclusion;
#endif

    return color;
}

half3 TsukuyomiGlobalIllumination(BRDFData brdfData, BRDFData brdfDataClearCoat, float clearCoatMask,
    half3 bakedGI, TsukuyomiBRDFOcclusionFactor aoFactor, float3 positionWS,
    half3 normalWS, half3 viewDirectionWS, float2 normalizedScreenSpaceUV,
    uint renderingLayers)
{
    return TsukuyomiGlobalIllumination(brdfData, brdfDataClearCoat, clearCoatMask, bakedGI,
        aoFactor, positionWS, normalWS, viewDirectionWS, normalizedScreenSpaceUV, renderingLayers, normalWS);
}

#endif
