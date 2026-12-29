#ifndef TSUKUYOMI_SURFACE_INPUT_INCLUDED
#define TSUKUYOMI_SURFACE_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceData.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/DebugMipmapStreamingMacros.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/MetallicSpecGloss.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/SpecGloss.hlsl"

TEXTURE2D(_BaseMap);
#ifndef sampler_BaseMap
SAMPLER(sampler_BaseMap);
#endif
UNITY_TEXTURE_STREAMING_DEBUG_VARS_FOR_TEX(_BaseMap);
TEXTURE2D(_BumpMap);
SAMPLER(sampler_BumpMap);
TEXTURE2D(_EmissionMap);
SAMPLER(sampler_EmissionMap);

// URP shadow, depth and motion passes supply transformed UVs and apply tint and cutoff themselves.
half4 SampleBaseMap(float2 uv)
{
    return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
}

half TsukuyomiAlpha(half baseAlpha, half4 color, half cutoff)
{
    half alpha = (UseSmoothnessTextureAlbedoChannelA() || UseGlossinessFromBaseAlpha())
        ? color.a : baseAlpha * color.a;
    return AlphaDiscard(alpha, cutoff);
}

// Use the same handedness and precision in Forward and DepthNormals.
half3x3 TsukuyomiTangentToWorld(half3 normalWS, half4 tangentWS)
{
    float tangentSign = tangentWS.w;
    float3 bitangent = tangentSign * cross(normalWS, tangentWS.xyz);
    return half3x3(tangentWS.xyz, bitangent, normalWS);
}

// The base normal and OpenPBR coat use distinct texture bindings and scales.
half3 TsukuyomiSampleNormal(float2 uv, TEXTURE2D_PARAM(map, mapSampler), half scale)
{
#if DEFINED_NONZERO(_NORMALMAP)
    half4 packed = SAMPLE_TEXTURE2D(map, mapSampler, uv);
    #if BUMP_SCALE_NOT_SUPPORTED
        return UnpackNormal(packed);
    #else
        return UnpackNormalScale(packed, scale);
    #endif
#else
    return half3(0.0h, 0.0h, 1.0h);
#endif
}

#endif
