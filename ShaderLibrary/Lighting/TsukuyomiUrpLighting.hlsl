#ifndef TSUKUYOMI_URP_LIGHTING_INCLUDED
#define TSUKUYOMI_URP_LIGHTING_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GlobalIllumination.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareExposureTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

// Surface data stays scene-linear until the single camera-color write.
URP_LIGHT_ACCUM3 TsukuyomiCameraColor(URP_LIGHT_ACCUM3 linearColor)
{
    return ClampExposed(linearColor * GetPreExposureMultiplier());
}

URP_LIGHT_ACCUM3 TsukuyomiFoggedColor(URP_LIGHT_ACCUM3 linearColor, half fog)
{
    return TsukuyomiCameraColor(MixFog(linearColor, fog));
}

// Opaque color already includes distance fog. Preserve its transmitted share and
// only attenuate the local response. All arguments are in lighting space.
URP_LIGHT_ACCUM3 TsukuyomiCompositeTransmission(URP_LIGHT_ACCUM3 color,
    URP_LIGHT_ACCUM3 transmitted, half3 throughput, float eyeDepth)
{
    if (DistanceFogAvailable() && IsFogEnabled())
    {
        float visibility = DistanceFogOcclusionFactor(max(eyeDepth - _ProjectionParams.y, 0.0));
        float3 fogged = transmitted + unity_FogColor.rgb * (1.0 - saturate(throughput));
        color = lerp(fogged, color, visibility);
    }
    return TsukuyomiCameraColor(color);
}

// Transparent receivers must select the cascade per fragment and sample the
// world shadow atlas, even if a screen mask exists for the background.
Light TsukuyomiTransparentMainLight(float3 positionWS, half4 mask)
{
#if defined(_RECEIVE_SHADOWS_OFF)
    return GetMainLight(0.0.xxxx, positionWS, mask, false, true);
#else
    float4 shadowCoord = TransformWorldToShadowCoord(positionWS, true);
    return GetMainLight(shadowCoord, positionWS, mask, true, true);
#endif
}

Light TsukuyomiMainLight(InputData data, half4 mask)
{
    return GetMainLight(data.shadowCoord, data.positionWS, mask);
}

Light TsukuyomiAdditionalLight(uint index, float3 positionWS, half4 mask)
{
    return GetAdditionalLight(index, positionWS, mask);
}

float2 TsukuyomiEncodeNormal(float3 ws) { return PackNormalOctQuadEncode(ws) * .5 + .5; }
float3 TsukuyomiDecodeNormal(float2 uv) { return UnpackNormalOctQuadEncode(uv * 2 - 1); }

void TsukuyomiInitializeGI(inout InputData data, float2 positionSS, half3 normalWS,
    float2 staticUV, float2 dynamicUV, half3 sh, float4 occlusion, bool transparent)
{
    GIParams gi = (GIParams)0;
    gi.staticLightmapUV = staticUV;
    gi.dynamicLightmapUV = dynamicUV;
    gi.vertexSH = sh;
    gi.vertexProbeOcclusion = occlusion;
    gi.positionWS = data.positionWS;
    gi.normalWS = normalWS;
    gi.positionSS = positionSS;
    gi.viewDirWS = data.viewDirectionWS;
    gi.isSurfaceTypeTransparent = transparent;
    data.preExposureMultiplier = GetPreExposureMultiplier();
    InitializeBakedGI(gi, data.bakedGI, data.shadowMask);
}

// Only reference varyings actually emitted by this variant.
#if defined(LIGHTMAP_ON)
    #define TSUKUYOMI_GI_STATIC(i) i.staticLightmapUV
    #define TSUKUYOMI_GI_SH(i) half3(0,0,0)
#else
    #define TSUKUYOMI_GI_STATIC(i) float2(0,0)
    #define TSUKUYOMI_GI_SH(i) i.vertexSH
#endif
#if defined(DYNAMICLIGHTMAP_ON)
    #define TSUKUYOMI_GI_DYNAMIC(i) i.dynamicLightmapUV
#else
    #define TSUKUYOMI_GI_DYNAMIC(i) float2(0,0)
#endif
#if defined(USE_APV_PROBE_OCCLUSION) && !defined(LIGHTMAP_ON)
    #define TSUKUYOMI_GI_OCCLUSION(i) i.probeOcclusion
#else
    #define TSUKUYOMI_GI_OCCLUSION(i) float4(1,1,1,1)
#endif
#endif
