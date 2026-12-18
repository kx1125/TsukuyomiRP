#ifndef DEPTH_AWARE_UPSAMPLE_INCLUDED
#define DEPTH_AWARE_UPSAMPLE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/DeclareDownsampledDepthTexture.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/ProjectionUtils.hlsl"

// Upsamples the given texture using both the downsampled and full resolution depth information.
float4 DepthAwareUpsample(float2 uv, TEXTURE2D_X(textureToUpsample))
{
    float fullResDepth = SampleSceneDepth(uv);
    float2 downsampledTexelSize = rcp(ceil(_ScaledScreenParams.xy * 0.5));
    // Keep each pair of full-resolution pixels aligned to one half-resolution texel.
    uv *= 0.5 * _ScaledScreenParams.xy * downsampledTexelSize;
    float2 downsampledTopLeftCornerUv = uv - (downsampledTexelSize * 0.5);
    float2 uvs[4] =
    {
        downsampledTopLeftCornerUv + float2(0.0, downsampledTexelSize.y),
        downsampledTopLeftCornerUv + downsampledTexelSize.xy,
        downsampledTopLeftCornerUv + float2(downsampledTexelSize.x, 0.0),
        downsampledTopLeftCornerUv
    };

    float4 downsampledDepths;
    
#if SHADER_TARGET >= 45
    downsampledDepths = GATHER_RED_TEXTURE2D_X(_DownsampledCameraDepthTexture, sampler_PointClamp, uv);
#else
    downsampledDepths.x = SampleDownsampledSceneDepth(uvs[0]);
    downsampledDepths.y = SampleDownsampledSceneDepth(uvs[1]);
    downsampledDepths.z = SampleDownsampledSceneDepth(uvs[2]);
    downsampledDepths.w = SampleDownsampledSceneDepth(uvs[3]);
#endif

    float fullResLinearEyeDepth = LinearEyeDepthConsiderProjection(fullResDepth);
    float relativeDepthThreshold = fullResLinearEyeDepth * 0.1;
    
    float linearEyeDepth = LinearEyeDepthConsiderProjection(downsampledDepths[0]);
    float minLinearEyeDepthDist = abs(fullResLinearEyeDepth - linearEyeDepth);
    
    float2 nearestUv = uvs[0];
    int numValidDepths = minLinearEyeDepthDist < relativeDepthThreshold;
    
    UNITY_UNROLL
    for (int i = 1; i < 4; ++i)
    {
        linearEyeDepth = LinearEyeDepthConsiderProjection(downsampledDepths[i]);
        float linearEyeDepthDist = abs(fullResLinearEyeDepth - linearEyeDepth);

        bool updateNearest = linearEyeDepthDist < minLinearEyeDepthDist;
        minLinearEyeDepthDist = updateNearest ? linearEyeDepthDist : minLinearEyeDepthDist;
        nearestUv = updateNearest ? uvs[i] : nearestUv;
        
        numValidDepths += (linearEyeDepthDist < relativeDepthThreshold);
    }

    // This input only has mip 0. Avoid implicit gradients in a depth-dependent branch.
    float4 result;
    UNITY_BRANCH
    if (numValidDepths == 4)
        result = SAMPLE_TEXTURE2D_X_LOD(textureToUpsample, sampler_LinearClamp, uv, 0);
    else
        result = SAMPLE_TEXTURE2D_X_LOD(textureToUpsample, sampler_PointClamp, nearestUv, 0);
    return result;
}

#endif
