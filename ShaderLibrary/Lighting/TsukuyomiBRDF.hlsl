#ifndef TSUKUYOMI_BRDF_INCLUDED
#define TSUKUYOMI_BRDF_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/BRDF.hlsl"

#ifndef TSUKUYOMI_USE_DIFFUSE_LAMBERT_BRDF
    #define TSUKUYOMI_USE_DIFFUSE_LAMBERT_BRDF 0
#endif

#ifndef TSUKUYOMI_GGX_BRDF
    #define TSUKUYOMI_GGX_BRDF 1
#endif

// Keep signed dot products. Smith visibility, toon highlights and the
// back-facing ramp use different domains and Fresnel angles.
struct TsukuyomiBRDFAngles
{
    float3 halfDir;
    float NoH;
    float NoL;
    float NoV;
};

TsukuyomiBRDFAngles TsukuyomiGetBRDFAngles(half3 normalWS, half3 lightDirectionWS, half3 viewDirectionWS)
{
    TsukuyomiBRDFAngles a;
    a.halfDir = SafeNormalize(float3(lightDirectionWS) + float3(viewDirectionWS));
    a.NoH = saturate(dot(float3(normalWS), a.halfDir));
    a.NoL = dot(float3(normalWS), float3(lightDirectionWS));
    a.NoV = dot(float3(normalWS), float3(viewDirectionWS));
    return a;
}

half3 TsukuyomiAnalyticDFG(BRDFData brdfData, half NoV)
{
    // Analytic split-sum DFG approximation used as a lightweight replacement for a preintegrated LUT.
    float4 c0 = float4(-1.0, -0.0275, -0.572, 0.022);
    float4 c1 = float4(1.0, 0.0425, 1.04, -0.04);
    float4 r = brdfData.perceptualRoughness * c0 + c1;
    float a004 = min(r.x * r.x, exp2(-9.28 * NoV)) * r.x + r.y;
    float2 ab = float2(-1.04, 1.04) * a004 + r.zw;

    return max(half3(0.0h, 0.0h, 0.0h), brdfData.specular * ab.x + ab.y);
}

half TsukuyomiPow5(half x)
{
    return x * x * x * x * x;
}

half3 TsukuyomiDiffuseGGXRoughNoPI(half3 diffuseColor, half perceptualRoughness, half NoV, half NoL, half VoH, half NoH)
{
    VoH = saturate(VoH);
    NoH = saturate(NoH);

    half roughness = perceptualRoughness;
    half alpha = roughness * roughness;
    half scale = max(0.55h - 0.2h * roughness, 1.25h - 1.6h * roughness);
    half bias = saturate(4.0h * alpha);
    half diffuseSingleScatter = lerp(1.0h, scale * (NoH + bias) * rcp(NoH + 0.025h) * VoH * VoH, roughness);
    half diffuseMultiScatter = alpha * 0.38h;

    return diffuseColor * (diffuseSingleScatter + diffuseMultiScatter);
}

half TsukuyomiDirectBRDFDiffuseTermNoPI(float NdotL, float clampNdotV, float LdotV, half perceptualRoughness)
{
#if TSUKUYOMI_USE_DIFFUSE_LAMBERT_BRDF
    return half(1.0);
#else
    return half(DisneyDiffuseNoPI(clampNdotV, abs(NdotL), LdotV, perceptualRoughness));
#endif
}

half3 TsukuyomiGGXBRDFSpecular(BRDFData brdfData, half3 normalWS, half3 lightDirectionWS, half3 viewDirectionWS)
{
    TsukuyomiBRDFAngles angles = TsukuyomiGetBRDFAngles(normalWS, lightDirectionWS, viewDirectionWS);
    float clampNdotV = ClampNdotV(angles.NoV);
    float LoH = saturate(dot(float3(lightDirectionWS), angles.halfDir));
    float partLambdaV = GetSmithJointGGXPartLambdaV(clampNdotV, brdfData.roughness);
    float3 F = F_Schlick(brdfData.specular, LoH);
    float DV = DV_SmithJointGGX(angles.NoH, abs(angles.NoL), clampNdotV, brdfData.roughness, partLambdaV);
    half3 specularTerm = half3(DV * F);

    // URP diffuse is not multiplied by INV_PI, so the specular lobe is scaled to the same convention.
    specularTerm *= PI;

#if REAL_IS_HALF
    specularTerm = specularTerm - HALF_MIN;
    specularTerm = clamp(specularTerm, 0.0h, 1000.0h);
#endif

    return specularTerm;
}

half3 TsukuyomiLitSpecular(BRDFData brdfData, half3 normalWS, half3 lightDirectionWS, half3 viewDirectionWS)
{
#if TSUKUYOMI_GGX_BRDF
    return TsukuyomiGGXBRDFSpecular(brdfData, normalWS, lightDirectionWS, viewDirectionWS);
#else
    return DirectBRDFSpecular(brdfData, normalWS, lightDirectionWS, viewDirectionWS) * brdfData.specular;
#endif
}

#endif
