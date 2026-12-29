#ifndef TSUKUYOMI_PBR_LIGHTING_INCLUDED
#define TSUKUYOMI_PBR_LIGHTING_INCLUDED

// Single-light response shared with Glass. Shadow ramps, GI and light
// enumeration stay with the pass that chooses the light sources.
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiDiffuseMrt.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonLighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiEvaluateMaterial.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiBRDF.hlsl"

half3 TsukuyomiLightingPhysicallyBased(BRDFData brdfData, BRDFData brdfDataClearCoat,
    half3 lightColor, half3 lightDirectionWS,
    float lightAttenuation, half occlusion,
    half3 normalWS, half3 viewDirectionWS,
    half clearCoatMask, bool specularHighlightsOff,
    TsukuyomiBRDFOcclusionFactor aoFactor, half3 diffuseShadow = 1.0h, half specularShadow = 1.0h)
{
    float3 halfDir = SafeNormalize(float3(viewDirectionWS) + float3(lightDirectionWS));
    half NdotL = dot(normalWS, lightDirectionWS);
    float HdotV = max(dot(halfDir, viewDirectionWS), 0.0);
    half NdotH = saturate(dot(normalWS, halfDir));

    lightAttenuation *= NdotL >= 0.0h ? ComputeMicroShadowing(occlusion, NdotL, _MicroShadowOpacity) : 1.0h;
    NdotL = saturate(NdotL);

    half3 radiance = lightColor * (lightAttenuation * NdotL);
    float NdotV = dot(normalWS, viewDirectionWS);
    float clampNdotV = ClampNdotV(NdotV);
    float LdotV = dot(lightDirectionWS, viewDirectionWS);

#ifdef _DISNEY_DIFFUSE_BURLEY
    half3 diffuseTerm = TsukuyomiDirectBRDFDiffuseTermNoPI(NdotL, clampNdotV, LdotV, brdfData.perceptualRoughness).xxx;
    diffuseTerm *= brdfData.diffuse;
#else
    half3 roughDiffuseTerm = TsukuyomiDiffuseGGXRoughNoPI(brdfData.diffuse, brdfData.perceptualRoughness, clampNdotV, NdotL, HdotV, NdotH);
    half3 diffuseTerm = lerp(brdfData.diffuse, roughDiffuseTerm, saturate(_RoughDiffuseStrength));
#endif

    half3 brdf = diffuseTerm * aoFactor.directAmbientOcclusion * diffuseShadow;
#if TSUKUYOMI_CAPTURE_DIFFUSE
    float3 directDiffuse = brdf * radiance;
#endif

#ifndef _SPECULARHIGHLIGHTS_OFF
    [branch] if (!specularHighlightsOff)
    {
        half3 specularVisibility = aoFactor.directSpecularOcclusion * specularShadow;
        brdf += TsukuyomiLitSpecular(brdfData, normalWS, lightDirectionWS, viewDirectionWS) * specularVisibility;

        #if defined(_CLEARCOAT) || defined(_CLEARCOATMAP)
        half brdfCoat = kDielectricSpec.r * DirectBRDFSpecular(brdfDataClearCoat, normalWS, lightDirectionWS, viewDirectionWS);
        half NoV = saturate(dot(normalWS, viewDirectionWS));
        half coatFresnel = kDielectricSpec.x + kDielectricSpec.a * Pow4(1.0h - NoV);
        #if TSUKUYOMI_CAPTURE_DIFFUSE
        directDiffuse *= 1.0h - clearCoatMask * coatFresnel;
        #endif
        brdf = brdf * (1.0h - clearCoatMask * coatFresnel) + brdfCoat * clearCoatMask * specularVisibility;
        #endif
    }
#endif

#if TSUKUYOMI_CAPTURE_DIFFUSE
    tsukuyomiDirectDiffuse += directDiffuse;
#endif
    return brdf * radiance;
}

half3 TsukuyomiLightingPhysicallyBased(BRDFData brdfData, BRDFData brdfDataClearCoat, Light light,
    InputData inputData, SurfaceData surfaceData, bool specularHighlightsOff,
    TsukuyomiBRDFOcclusionFactor aoFactor)
{
    return TsukuyomiLightingPhysicallyBased(brdfData, brdfDataClearCoat,
        light.color, light.direction,
        light.distanceAttenuation * light.shadowAttenuation, surfaceData.occlusion,
        inputData.normalWS, inputData.viewDirectionWS,
        surfaceData.clearCoatMask, specularHighlightsOff, aoFactor);
}

#endif
