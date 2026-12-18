#ifndef TSUKUYOMI_ENVIRONMENT_REFLECTION_INCLUDED
#define TSUKUYOMI_ENVIRONMENT_REFLECTION_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GlobalIllumination.hlsl"

TEXTURE2D(_TsukuyomiPlanarReflectionTexture);
SAMPLER(sampler_TsukuyomiPlanarReflectionTexture);

float4 _TsukuyomiPlanarReflectionTexelSize;
float _TsukuyomiPlanarReflectionEnabled;

bool TsukuyomiHasPlanarReflection()
{
#if defined(_TSUKUYOMI_PLANAR_REFLECTION) && !defined(_ENVIRONMENTREFLECTIONS_OFF)
    return _TsukuyomiPlanarReflectionEnabled > 0.5 && all(_TsukuyomiPlanarReflectionTexelSize.zw > 0);
#else
    return false;
#endif
}

half3 TsukuyomiSamplePlanarReflection(float2 uv, half roughness)
{
    float size = max(_TsukuyomiPlanarReflectionTexelSize.z, _TsukuyomiPlanarReflectionTexelSize.w);
    uint lastMip = (uint)floor(log2(max(size, 1.0)));
    half mip = PerceptualRoughnessToMipmapLevel(saturate(roughness), lastMip);
    // Planar and SSR both contain pre-exposed camera radiance. Return lighting-space RGB.
    return SAMPLE_TEXTURE2D_LOD(_TsukuyomiPlanarReflectionTexture,
        sampler_TsukuyomiPlanarReflectionTexture, saturate(uv), mip).rgb * GetInvPreExposureMultiplier();
}

half3 TsukuyomiGlossyEnvironmentReflection(half3 reflectVector, float3 positionWS,
    half perceptualRoughness, half occlusion, float2 normalizedScreenSpaceUV, float2 planarUV)
{
    half3 radiance = 0;
#if defined(_TSUKUYOMI_PLANAR_REFLECTION) && !defined(_ENVIRONMENTREFLECTIONS_OFF)
    UNITY_BRANCH
    if (TsukuyomiHasPlanarReflection())
        radiance = TsukuyomiSamplePlanarReflection(planarUV, perceptualRoughness) * occlusion;
    else
#endif
        radiance = GlossyEnvironmentReflection(reflectVector, positionWS, perceptualRoughness,
            occlusion, normalizedScreenSpaceUV);
    return radiance;
}

half3 TsukuyomiGlossyEnvironmentReflection(half3 reflectVector, float3 positionWS,
    half perceptualRoughness, half occlusion, float2 normalizedScreenSpaceUV)
{
    return TsukuyomiGlossyEnvironmentReflection(reflectVector, positionWS, perceptualRoughness,
        occlusion, normalizedScreenSpaceUV, normalizedScreenSpaceUV);
}

#endif
