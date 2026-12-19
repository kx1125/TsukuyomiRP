#ifndef TSUKUYOMI_LIGHTING_TOON_INCLUDED
#define TSUKUYOMI_LIGHTING_TOON_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonLighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/BRDF.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Toon/ToonDebugging3D.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiEnvironmentReflection.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiLightingData.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiEvaluateMaterial.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiPcssShadow.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Toon/ToonBRDFData.hlsl"

#ifndef TSUKUYOMI_EVALUATE_AO_MULTI_BOUNCE
    #define TSUKUYOMI_EVALUATE_AO_MULTI_BOUNCE 1
#endif

float4 _TsukuyomiPcssPenumbraTint;

float ToonBand(float lo, float hi, float x)
{
    return hi > lo ? smoothstep(lo, hi, x) : step(lo, x);
}

half3 TsukuyomiToonRamp(float value, float position, float smoothness, half shadowAttenuation)
{
    half normalLight = ToonBand(position - smoothness, position + smoothness, value);
    return lerp(_ShadowColor.rgb, 1.0h, min(normalLight, shadowAttenuation));
}

Light TsukuyomiGetToonMainLight(InputData inputData, half4 shadowMask, out half4 diffuseOverride)
{
    diffuseOverride = 0.0h;
#if TSUKUYOMI_PCSS_SCREEN_SHADOWS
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

half3 SpecularLightingToon(ToonBRDFData brdfData, half3 normalWS, half3 lightDirectionWS, half3 viewDirectionWS)
{
    float3 halfDir = SafeNormalize(float3(lightDirectionWS) + float3(viewDirectionWS));
    float NdotH = saturate(dot(float3(normalWS), halfDir));
    float NdotL = saturate(dot(float3(normalWS), float3(lightDirectionWS)));
    float NdotV = saturate(dot(float3(normalWS), float3(viewDirectionWS)));
    float HdotV = saturate(dot(halfDir, float3(viewDirectionWS)));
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
    float4 c0 = float4(-1.0, -0.0275, -0.572, 0.022);
    float4 c1 = float4(1.0, 0.0425, 1.04, -0.04);
    float4 r = brdfData.perceptualRoughness * c0 + c1;
    float a004 = min(r.x * r.x, exp2(-9.28 * NoV)) * r.x + r.y;
    float2 ab = float2(-1.04, 1.04) * a004 + r.zw;

    half3 dfgSpecular = max(half3(0.0h, 0.0h, 0.0h), brdfData.specular * ab.x + ab.y);
#if (UNITY_PLATFORM_META_QUEST)
    half surfaceReduction = half(1.0) / (brdfData.roughness2 + half(1.0));
#else
    float surfaceReduction = 1.0 / (brdfData.roughness2 + 1.0);
#endif
    half3 urpSpecular = surfaceReduction * lerp(brdfData.specular, brdfData.grazingTerm, fresnelTerm);
    return lerp(urpSpecular, dfgSpecular, saturate(_IndirectSpecularFGDStrength));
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
    half3 indirectSpecular;
#if defined(_TSUKUYOMI_PLANAR_REFLECTION) || (defined(_SCREEN_SPACE_REFLECTION) && !defined(_SCREENSPACEREFLECTIONS_OFF))
    // Keep the authored lat-long map whenever no reflection provider is active.
    bool useProvider = TsukuyomiHasPlanarReflection();
#if defined(_SCREEN_SPACE_REFLECTION) && !defined(_SCREENSPACEREFLECTIONS_OFF)
    useProvider = true;
#endif
    if (useProvider)
        indirectSpecular = TsukuyomiGlossyEnvironmentReflection(reflectVector, positionWS,
            brdfData.perceptualRoughness, 1.0h, screenUV);
    else
#endif
    {
        float2 uv = DirectionToLatLongCoordinate(reflectVector);
        uint maxMip = (uint)log2(max(1.0, max(_EnvironmentMap_TexelSize.z, _EnvironmentMap_TexelSize.w)));
        half mip = PerceptualRoughnessToMipmapLevel(brdfData.perceptualRoughness, maxMip);
        indirectSpecular = SAMPLE_TEXTURE2D_LOD(_EnvironmentMap, sampler_Trilinear_RepeatU_ClampV, uv, mip).rgb;
    }

    half NoV = saturate(dot(normalWS, viewDirectionWS));
    half fresnelTerm = Pow4(1.0h - NoV);
    half horizon = saturate(1.0h + dot(reflectVector, geometricNormalWS));
    indirectSpecular *= pow(horizon, _HorizonOcclusionPower);
    indirectSpecular *= ToonEnvironmentBRDFSpecularDFG(brdfData, NoV, fresnelTerm)
        * aoFactor.indirectSpecularOcclusion * _IndirectSpecularIntensity;
    return indirectDiffuse + indirectSpecular;
#endif
}

half3 TsukuyomiLightingToon(ToonBRDFData brdfData, ToonBRDFData brdfDataClearCoat,
    half3 lightColor, float3 lightDirectionWS,
    float distanceAttenuation, half shadowAttenuation, half occlusion,
    float3 normalWS, float3 viewDirectionWS, float3 positionWS, float2 normalizedScreenSpaceUV,
    half clearCoatMask,TsukuyomiBRDFOcclusionFactor aoFactor, half4 diffuseOverride = 0.0h)
{
    half NdotL = dot(normalWS, lightDirectionWS);
    half3 NdotLRemap = TsukuyomiToonRamp(NdotL * 0.5 + 0.5, _ShadowPosition, _ShadowSmoothness, shadowAttenuation);

    // The diffuse ramp replaces Lambert's cosine; multiplying it by NdotL again
    // would darken the lit band and introduce negative back-facing illumination.
    half3 radiance = lightColor * distanceAttenuation;
    half3 diffuseTerm = brdfData.diffuse * lerp(NdotLRemap, diffuseOverride.rgb, diffuseOverride.a);
    half3 specularAttenuation = NdotLRemap;
    half3 specularTerm = 0.0h;
#if !defined(_SPECULARHIGHLIGHTS_OFF)
    specularTerm = SpecularLightingToon(brdfData, normalWS, lightDirectionWS, viewDirectionWS);
#endif

    half3 brdf = diffuseTerm * aoFactor.directAmbientOcclusion + specularTerm * specularAttenuation;

    //EDGE
    half edgeMask = brdfData.ToonData.x;
    float3 halfDir = SafeNormalize(float3(lightDirectionWS) + float3(viewDirectionWS));
    float NdotH = dot(float3(normalWS), halfDir);
    float nohRemap = ToonBand(_EdgeLightPosition - _EdgeLightSmoothness, _EdgeLightPosition + _EdgeLightSmoothness, NdotH * 0.5 + 0.5);
    half edgeTerm = nohRemap * edgeMask;
    brdf += edgeTerm * _EdgeLightColor.rgb * brdfData.ToonData.y;

    // A depth rim requires a prepass containing this surface. A placeholder
    // depth or a previous camera's texture must not outline the background.
    half3 depthRimColor = 0;
    UNITY_BRANCH
    if (_RimWidth > 0 && any(_RimColor.rgb) && all(_CameraDepthTexture_TexelSize.zw > 1.0))
    {
        float3 originWS = TransformObjectToWorld(_RimOriginBias.xyz);
        float3 sphereNormal = SafeNormalize(positionWS - originWS);
        half NSdotL = saturate(dot(sphereNormal, lightDirectionWS));
        float referenceDistance = max(_RimReferenceDistance, 0.0001);
        float rimDistanceScale = referenceDistance / max(distance(GetCameraPositionWS(), positionWS), referenceDistance);
        float rimWidth = _RimWidth * NSdotL * lerp(1.0, rimDistanceScale, _RimDistanceFade);
        float2 screenSize = GetScaledScreenParams().xy;
        float2 rimOffsetUV = TransformWorldToViewDir(normalWS, true).xy * (rimWidth / 1080.0);
        rimOffsetUV.x *= screenSize.y / screenSize.x;
        float2 rimUV = normalizedScreenSpaceUV + rimOffsetUV;
        UNITY_BRANCH
        if (NSdotL > 0 && all(rimUV >= 0.0) && all(rimUV <= 1.0))
        {
            float raw = SampleSceneDepth(normalizedScreenSpaceUV);
            float z = IsPerspectiveProjection() ? LinearEyeDepth(raw, _ZBufferParams) : LinearDepthToEyeDepth(raw);
            float surfaceDepth = -TransformWorldToView(positionWS).z;
            if (abs(z - surfaceDepth) <= max(0.002, surfaceDepth * 0.002))
            {
                float rimRaw = SampleSceneDepth(rimUV);
                float rimZ = IsPerspectiveProjection() ? LinearEyeDepth(rimRaw, _ZBufferParams) : LinearDepthToEyeDepth(rimRaw);
                float rim = ToonBand(_RimPosition, _RimPosition + _RimSmoothness, rimZ - z);
                half noise = lerp(1.0h, brdfData.ToonData.y * brdfData.ToonData.y, _RimNoiseStrength);
                depthRimColor = rim * NSdotL * _RimColor.rgb * noise;
            }
        }
    }

    half NdotV = saturate(dot(normalWS, viewDirectionWS));
    half fresnelMask = ToonBand(_FresnelPosition, _FresnelPosition + _FresnelSmoothness, 1 - NdotV);
    brdf += depthRimColor + fresnelMask * _FresnelColor.rgb;
    return brdf * radiance;
}

half3 TsukuyomiLightingToon(ToonBRDFData brdfData, ToonBRDFData brdfDataClearCoat, Light light,
    InputData inputData, ToonSurfaceData surfaceData,TsukuyomiBRDFOcclusionFactor aoFactor, half4 diffuseOverride = 0.0h)
{
    return TsukuyomiLightingToon(brdfData, brdfDataClearCoat,
        light.color, light.direction,
        light.distanceAttenuation, light.shadowAttenuation, surfaceData.occlusion,
        inputData.normalWS, inputData.viewDirectionWS,inputData.positionWS, inputData.normalizedScreenSpaceUV,
        surfaceData.clearCoatMask, aoFactor, diffuseOverride);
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

    ToonBRDFData brdfDataClearCoat = CreateToonClearCoatBRDFData(surfaceData, brdfData);
    half4 shadowMask = CalculateShadowMask(inputData);
    AmbientOcclusionFactor aoFactor = TsukuyomiGetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV);
    half screenVisibility = aoFactor.indirectAmbientOcclusion;
    aoFactor.indirectAmbientOcclusion = min(aoFactor.indirectAmbientOcclusion, surfaceData.occlusion);

#if TSUKUYOMI_EVALUATE_AO_MULTI_BOUNCE
    #ifdef _SPECULAR_SETUP
        half3 brdfDiffuse = brdfData.albedo;
    #else
        half3 brdfDiffuse = ComputeDiffuseColor(brdfData.albedo, surfaceData.metallic);
    #endif
    float NdotV = max(saturate(dot(inputData.normalWS, inputData.viewDirectionWS)), 0.00001);
    TsukuyomiBRDFOcclusionFactor brdfOcclusionFactor = TsukuyomiCreateBRDFOcclusionFactorMultiBounce(aoFactor, NdotV, brdfData.perceptualRoughness,
        surfaceData.occlusion, brdfDiffuse, surfaceData.occlusion, brdfData.specular, screenVisibility);
#else
    TsukuyomiBRDFOcclusionFactor brdfOcclusionFactor = TsukuyomiCreateBRDFOcclusionFactor(aoFactor, screenVisibility, surfaceData.occlusion);
#endif

    uint meshRenderingLayers = GetMeshRenderingLayer();
    half4 mainDiffuseOverride;
    Light mainLight = TsukuyomiGetToonMainLight(inputData, shadowMask, mainDiffuseOverride);

    MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);

    TsukuyomiLightingData lightingData = (TsukuyomiLightingData)0;
    lightingData.emissionColor = surfaceData.emission;
    lightingData.giColor = ToonGlobalIllumination(brdfData, inputData.bakedGI, brdfOcclusionFactor,
        inputData.normalWS, inputData.viewDirectionWS, inputData.positionWS, inputData.normalizedScreenSpaceUV, geometricNormalWS);

#ifdef _LIGHT_LAYERS
    if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
#endif
    {
        lightingData.mainLightColor = TsukuyomiLightingToon(brdfData, brdfDataClearCoat,
            mainLight, inputData, surfaceData, brdfOcclusionFactor, mainDiffuseOverride);
    }

#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();

    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK

        Light light = TsukuyomiAdditionalLight(lightIndex, inputData.positionWS, shadowMask);

        #ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
        #endif
        {
            lightingData.additionalLightsColor += TsukuyomiLightingToon(brdfData, brdfDataClearCoat,
                light, inputData, surfaceData, brdfOcclusionFactor);
        }
    }
    #endif

    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light light = TsukuyomiAdditionalLight(lightIndex, inputData.positionWS, shadowMask);

        #ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
        #endif
        {
            lightingData.additionalLightsColor += TsukuyomiLightingToon(brdfData, brdfDataClearCoat,
                light, inputData, surfaceData, brdfOcclusionFactor);
        }
    LIGHT_LOOP_END
#endif

#if REAL_IS_HALF && !defined(_EXPOSURE)
    return min(TsukuyomiCalculateFinalColor(lightingData, surfaceData.alpha), HALF_MAX);
#else
    //lightingData.mainLightColor = 0;
    return TsukuyomiCalculateFinalColor(lightingData, surfaceData.alpha);
#endif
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
