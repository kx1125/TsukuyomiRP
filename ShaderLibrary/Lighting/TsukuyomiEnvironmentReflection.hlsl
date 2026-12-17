#ifndef TSUKUYOMI_ENVIRONMENT_REFLECTION_INCLUDED
#define TSUKUYOMI_ENVIRONMENT_REFLECTION_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GlobalIllumination.hlsl"

TEXTURE2D(_TsukuyomiPlanarReflectionTexture);
SAMPLER(sampler_TsukuyomiPlanarReflectionTexture);

float4 _TsukuyomiPlanarReflectionTexelSize;
float _TsukuyomiPlanarReflectionEnabled;

half3 TsukuyomiGlossyEnvironmentReflection(half3 reflectVector, float3 positionWS,
    half perceptualRoughness, half occlusion, float2 normalizedScreenSpaceUV)
{
#if defined(_TSUKUYOMI_PLANAR_REFLECTION) && !defined(_ENVIRONMENTREFLECTIONS_OFF)
    if (_TsukuyomiPlanarReflectionEnabled > 0.5)
    {
        float maxDimension = max(_TsukuyomiPlanarReflectionTexelSize.z, _TsukuyomiPlanarReflectionTexelSize.w);
        uint maxMipLevel = (uint)max(0.0, floor(log2(max(maxDimension, 1.0))));
        half mip = PerceptualRoughnessToMipmapLevel(perceptualRoughness, maxMipLevel);
        half3 reflection = SAMPLE_TEXTURE2D_LOD(
            _TsukuyomiPlanarReflectionTexture,
            sampler_TsukuyomiPlanarReflectionTexture,
            saturate(normalizedScreenSpaceUV),
            mip).rgb;
        // Planar color was written by the reflected camera's forward passes.
        return reflection * (occlusion * GetInvPreExposureMultiplier());
    }
#endif

    return GlossyEnvironmentReflection(
        reflectVector,
        positionWS,
        perceptualRoughness,
        occlusion,
        normalizedScreenSpaceUV);
}

#endif
