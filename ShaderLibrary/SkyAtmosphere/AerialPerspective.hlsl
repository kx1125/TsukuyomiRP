#ifndef TSUKUYOMI_AERIAL_PERSPECTIVE_INCLUDED
#define TSUKUYOMI_AERIAL_PERSPECTIVE_INCLUDED
#include "SkyMapping.hlsl"
#include "FroxelFog.hlsl"
#include "SkyCloudDepth.hlsl"

// The producer publishes this texture after opaque lighting, before CopyColor.
// A cleared parameter selects identity, including cameras without the atmosphere node.
TEXTURE3D(_TsukuyomiAerialLut);
SAMPLER(sampler_TsukuyomiAerialLut);
TEXTURE3D(_TsukuyomiAirTransmission);
float4 _TsukuyomiAerialParams;

float3 TsAirUVW(float3 toSurfaceWS)
{
    float distanceWS = max(length(toSurfaceWS), 1e-5);
    float2 uv = TsSkyUV(toSurfaceWS / distanceWS);
    float depth = sqrt(saturate(distanceWS * _TsukuyomiAerialParams.x));
    return float3(uv, (depth * 31.0 + 0.5) / 32.0);
}

float4 TsukuyomiAirOnly(float3 toSurfaceWS)
{
    if (_TsukuyomiAerialParams.x <= 0) return float4(0, 0, 0, 1);
    float3 uvw = TsAirUVW(toSurfaceWS);
    return SAMPLE_TEXTURE3D_LOD(_TsukuyomiAerialLut, sampler_TsukuyomiAerialLut, uvw, 0);
}

float3 TsAirTransmission(float3 toSurfaceWS)
{
    return SAMPLE_TEXTURE3D_LOD(_TsukuyomiAirTransmission, sampler_TsukuyomiAerialLut, TsAirUVW(toSurfaceWS), 0).rgb;
}

float4 TsukuyomiAerialSample(float3 toSurfaceWS, out float3 through)
{
    float4 air = TsukuyomiAirOnly(toSurfaceWS);
    float4 fog = TsukuyomiFroxelSample(toSurfaceWS);
    through = fog.a * air.a;
    if (_TsukuyomiAerialParams.w > 0) through = fog.a * TsAirTransmission(toSurfaceWS);
    float4 clouds = TsCloudPrefix(toSurfaceWS);
    through *= clouds.a;
    air = float4(clouds.rgb + clouds.a * air.rgb, clouds.a * air.a);
    // The local integral includes the correction for co-located air (see IntegrateFog).
    return float4(fog.rgb + fog.a * air.rgb, fog.a * air.a);
}

float4 TsukuyomiAerialSample(float3 toSurfaceWS)
{
    float3 ignored;
    return TsukuyomiAerialSample(toSurfaceWS, ignored);
}

float3 TsukuyomiApplyAerial(float3 sceneLinear, float3 positionWS)
{
    float3 through;
    float4 fog = TsukuyomiAerialSample(positionWS - GetCameraPositionWS(), through);
    return sceneLinear * through + fog.rgb;
}

// Blend factors follow UnityEngine.Rendering.BlendMode. Additive lighting contributes
// no air of its own. One/OneMinusSrcAlpha needs premultiplied in-scatter while
// SrcAlpha/OneMinusSrcAlpha gets its coverage from the fixed-function blend.
float3 TsukuyomiAerialTransparent(float4 surface, float3 positionWS, float srcBlend, float dstBlend,
    float exposure)
{
    const float one = 1, dstColor = 2;
    if ((_TsukuyomiAerialParams.x <= 0 && _TsFroxelGrid.w <= 0 && _TsFlightParams.x <= 0) || srcBlend == dstColor) return surface.rgb;
    float3 through;
    float4 fog = TsukuyomiAerialSample(positionWS - GetCameraPositionWS(), through);
    float coverage = dstBlend == one ? 0 : (srcBlend == one ? saturate(surface.a) : 1);
    return surface.rgb * through + fog.rgb * (coverage * exposure);
}

// Only the local surface term traverses the camera-to-surface segment. The background
// already contains aerial perspective, including the segment in front of the surface.
float3 TsukuyomiAerialTransmission(float3 sceneLinear, float3 transmitted, float3 throughput, float3 positionWS)
{
    if (_TsukuyomiAerialParams.x <= 0 && _TsFroxelGrid.w <= 0 && _TsFlightParams.x <= 0) return sceneLinear;
    float3 through;
    float4 fog = TsukuyomiAerialSample(positionWS - GetCameraPositionWS(), through);
    return transmitted + (sceneLinear - transmitted) * through + (1 - saturate(throughput)) * fog.rgb;
}
#endif
