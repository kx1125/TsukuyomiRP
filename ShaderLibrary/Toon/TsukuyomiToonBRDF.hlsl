#ifndef TSUKUYOMI_TOON_BRDF_INCLUDED
#define TSUKUYOMI_TOON_BRDF_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonLighting.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiBRDF.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Toon/ToonBRDFData.hlsl"

float ToonBand(float lo, float hi, float x)
{
    return hi > lo ? smoothstep(lo, hi, x) : step(lo, x);
}

half3 TsukuyomiToonRamp(float value, float position, float smoothness, half shadowAttenuation)
{
    half normalLight = ToonBand(position - smoothness, position + smoothness, value);
    return lerp(_ShadowColor.rgb, 1.0h, min(normalLight, shadowAttenuation));
}

half3 SpecularLightingToon(ToonBRDFData brdfData, half3 normalWS, half3 lightDirectionWS, half3 viewDirectionWS)
{
    TsukuyomiBRDFAngles angles = TsukuyomiGetBRDFAngles(normalWS, lightDirectionWS, viewDirectionWS);
    float NdotH = angles.NoH;
    float NdotL = saturate(angles.NoL);
    float NdotV = saturate(angles.NoV);
    float HdotV = saturate(dot(angles.halfDir, float3(viewDirectionWS)));
    float roughness = brdfData.roughness;
    float roughnessSquare = brdfData.roughness2;

    // GGX distribution, evaluated in float to retain narrow highlights.
    float NdotH2 = NdotH * NdotH;
    float distributionDenominator = (1.0 - NdotH2) + NdotH2 * roughnessSquare;
    float NDF = roughnessSquare / max(PI * distributionDenominator * distributionDenominator, FLT_MIN);

    // Separable Schlick-GGX geometry with k = (roughness + 1)^2 / 8.
    float k = Sq(roughness + 1.0) * 0.125;
    float geometryL = NdotL / (NdotL * (1.0 - k) + k);
    float geometryV = NdotV / (NdotV * (1.0 - k) + k);
    float G = geometryL * geometryV;

    // InitializeBRDFData already supplies F0 = lerp(0.04, albedo, metallic).
    float3 F = F_Schlick(brdfData.specular, HdotV);
    float denominator = 4.0 * NdotV * NdotL + 0.0001;
    float3 BRDFSpec = NDF * G * F / denominator;

#if defined(SPECULAR_REMAP)
    float DV = NDF * G / denominator;
    float specRange = saturate(DV);
    float highlight = _SpecularSmoothness > 0.0h
        ? smoothstep(_SpecularPosition - _SpecularSmoothness, _SpecularPosition + _SpecularSmoothness, specRange)
        : step(_SpecularPosition, specRange);
    float3 specRampCol = highlight;

    // DV * PI is BRDFSpec * PI / F without dividing by zero Fresnel channels.
    // The caller applies the existing shadow and light attenuation once.
    return half3(clamp(specRampCol * 3.0 + DV * PI, 0.0, 10.0) * F * _SpecularColor.rgb);
#else
    return _SpecularColor.rgb * BRDFSpec * PI;
#endif
}

half3 ToonEnvironmentBRDFSpecularDFG(ToonBRDFData brdfData, half NoV, half fresnelTerm)
{
    BRDFData baseBRDF = TsukuyomiToonBaseBRDF(brdfData);
    half3 dfgSpecular = TsukuyomiAnalyticDFG(baseBRDF, NoV);
    half3 urpSpecular = EnvironmentBRDFSpecular(baseBRDF, fresnelTerm);
    return lerp(urpSpecular, dfgSpecular, saturate(_IndirectSpecularFGDStrength));
}

#endif
