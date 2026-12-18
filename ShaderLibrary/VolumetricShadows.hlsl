#ifndef VOLUMETRIC_SHADOWS_INCLUDED
#define VOLUMETRIC_SHADOWS_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

// Never look up the main view's screen-space attenuation at a point inside the medium.
half VolumetricMainLightRealtimeShadow(float3 positionWS)
{
    if (!MainLightShadowsAvailable() || MainLightScreenShadowsAvailable())
        return 1.0;
    return SampleMainLightRealtimeShadow(TransformWorldToShadowCoord(positionWS, true), true);
}

half VolumetricAdditionalLightRealtimeShadow(int lightIndex, float3 positionWS, half3 lightDirection)
{
    if (!AdditionalLightShadowsAvailable())
        return 1.0;

    half4 parameters = GetAdditionalLightShadowParams(lightIndex);
    int slice = (int)parameters.w;
    if (slice < 0)
        return 1.0;

    // The fullscreen pass is neither a deferred light volume nor an opaque forward material.
    if (parameters.z > 0.0)
        slice += (int)CubeMapFaceID(-lightDirection);

    float4 coord = mul(_AdditionalLightsWorldToShadow[slice], float4(positionWS, 1.0));
    return SampleShadowmap(TEXTURE2D_ARGS(_AdditionalLightsShadowmapTexture, sampler_LinearClampCompare),
        coord, GetAdditionalLightShadowSamplingData(lightIndex), parameters, true);
}

#endif
