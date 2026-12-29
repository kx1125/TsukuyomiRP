#ifndef TSUKUYOMI_TOON_LIGHTING_INCLUDED
#define TSUKUYOMI_TOON_LIGHTING_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiDiffuseMrt.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiEvaluateMaterial.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Toon/TsukuyomiToonBRDF.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Toon/TsukuyomiToonRim.hlsl"

half3 TsukuyomiToonDirect(ToonBRDFData brdfData, inout TsukuyomiToonRim rim,
    half3 lightColor, float3 lightDirectionWS,
    float distanceAttenuation, half shadowAttenuation,
    float3 normalWS, float3 viewDirectionWS, float3 positionWS, float2 normalizedScreenSpaceUV,
    TsukuyomiBRDFOcclusionFactor aoFactor, half4 diffuseOverride = 0.0h)
{
    half NdotL = dot(normalWS, lightDirectionWS);
    half3 NdotLRemap = TsukuyomiToonRamp(NdotL * 0.5 + 0.5, _ShadowPosition, _ShadowSmoothness, shadowAttenuation);

    // The diffuse ramp replaces Lambert's cosine; multiplying it by NdotL again
    // would darken the lit band and introduce negative back-facing illumination.
    half3 radiance = lightColor * distanceAttenuation;
    half3 diffuseTerm = brdfData.diffuse * lerp(NdotLRemap, diffuseOverride.rgb, diffuseOverride.a);
    half NdotV = saturate(dot(normalWS, viewDirectionWS));
#if defined(_DISNEY_DIFFUSE_BURLEY)
    // Modulate the existing band before AO and diffuse history capture. The
    // no-PI response matches the pipeline's direct lighting convention.
    float LdotV = clamp(dot(lightDirectionWS, viewDirectionWS), -1.0, 1.0);
    half burley = TsukuyomiDirectBRDFDiffuseTermNoPI(saturate(NdotL), ClampNdotV(NdotV),
        LdotV, brdfData.perceptualRoughness);
    diffuseTerm *= lerp(1.0h, burley, saturate(_RoughDiffuseStrength));
#endif
    half3 specularAttenuation = NdotLRemap;
    half3 specularTerm = 0.0h;
#if !defined(_SPECULARHIGHLIGHTS_OFF)
    specularTerm = SpecularLightingToon(brdfData, normalWS, lightDirectionWS, viewDirectionWS);
    // Apply the direct AO weight once, without dimming the authored edge accents.
    #if defined(_SCREEN_SPACE_OCCLUSION) && TSUKUYOMI_SURFACE_TYPE_RECEIVE_OCCLUSION && !TSUKUYOMI_NOT_RECEIVE_OCCLUSION
        specularTerm *= aoFactor.directSpecularOcclusion;
    #endif
#endif

#if TSUKUYOMI_CAPTURE_DIFFUSE
    tsukuyomiDirectDiffuse += diffuseTerm * aoFactor.directAmbientOcclusion * radiance;
#endif
    half3 brdf = diffuseTerm * aoFactor.directAmbientOcclusion + specularTerm * specularAttenuation;

    // These accents belong to this light. Use its visibility independently of
    // the diffuse ramp so a tinted shadow cannot light a fully occluded edge.
    half visibility = saturate(shadowAttenuation);
    half edgeMask = brdfData.ToonData.x;
    float3 halfDir = SafeNormalize(float3(lightDirectionWS) + float3(viewDirectionWS));
    float NdotH = dot(float3(normalWS), halfDir);
    float nohRemap = ToonBand(_EdgeLightPosition - _EdgeLightSmoothness, _EdgeLightPosition + _EdgeLightSmoothness, NdotH * 0.5 + 0.5);
    half edgeTerm = nohRemap * edgeMask;
    half3 edgeColor = edgeTerm * _EdgeLightColor.rgb * brdfData.ToonData.z;

    half3 depthRimColor = TsukuyomiToonDepthRim(rim, positionWS, normalizedScreenSpaceUV, lightDirectionWS, visibility);
    half fresnelMask = ToonBand(_FresnelPosition, _FresnelPosition + _FresnelSmoothness, 1 - NdotV);
    brdf += (edgeColor + depthRimColor + fresnelMask * _FresnelColor.rgb) * visibility;
    return brdf * radiance;
}

#endif
