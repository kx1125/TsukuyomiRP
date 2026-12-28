#ifndef TSUKUYOMI_CLOUD_INTERIOR_INCLUDED
#define TSUKUYOMI_CLOUD_INTERIOR_INCLUDED

#include "SkyCloudReceivers.hlsl"

RWTexture3D<float4> _SkyInteriorOutput;
float4 _SkyLightCenter; // world km; w is active emitter count
float4 _SkyCloudLamps[12];

float TsInteriorSigma(float3 p, int layer, float detail)
{
    float sigma = 0;
    if (layer == 3) sigma = TsIceDensity(p, detail) * TsIceExtinction();
    else if (layer == 2) sigma = TsMiddleDensity(p, detail) * 3.4;
    else sigma = TsDensity(p, detail) * _SkyCloudShape.w;
    return sigma;
}

// Integrate extinction to a light using short steps close to the scatterer.
float TsInteriorDepth(float3 p, int layer, float3 dir, float path, int count)
{
    float tau = 0;
    float scale = path / (count * count);
    [loop] for (int j = 0; j < count; ++j)
    {
        float ds = (2 * j + 1) * scale;
        float t = (j * j + j + 0.5) * scale;
        tau += TsInteriorSigma(p + dir * t, layer, j < 3 ? 0.55 : 0) * ds;
        if (tau > 22) break;
    }
    return tau;
}

float3 TsInteriorEmitters(float3 world, float3 p, int layer)
{
    float3 sum = 0;
    [loop] for (int j = 0; j < (int)_SkyLightCenter.w; ++j)
    {
        float4 lamp = _SkyCloudLamps[j * 3];
        float3 delta = lamp.xyz - world;
        float d2 = max(dot(delta, delta), 1e-8);
        float falloff = saturate(1 - d2 / (lamp.w * lamp.w));
        if (falloff <= 0) continue;
        float4 axis = _SkyCloudLamps[j * 3 + 1];
        float4 rgb = _SkyCloudLamps[j * 3 + 2];
        float d = sqrt(d2);
        float3 toward = delta / d;
        float cone = saturate((-dot(toward, axis.xyz) - axis.w) * rgb.w);
        if (cone <= 0) continue;
        float visibility = TsCloudLampVisibility(j, world, toward);
        if (visibility <= 0) continue;
        float tau = TsInteriorDepth(p, layer, toward, min(d, 6), 5);
        float strength = falloff * cone;
        // A 46 m soft core keeps a sub-voxel source finite while it moves.
        sum += rgb.rgb * (visibility * strength * strength) * exp(-0.85 * tau) / ((d2 + 0.0021) * 4 * PI);
    }
    return sum;
}

[numthreads(4, 4, 4)]
void SKY_INTERIOR_ENTRY(uint3 id : SV_DispatchThreadID)
{
    uint w, h, d;
    _SkyInteriorOutput.GetDimensions(w, h, d);
    float3 v = ((id + 0.5) / float3(w, h, d) - 0.5) / _SkyLightGrid.w;
    float3 world = _SkyLightCenter.xyz + v;
    float3 p = float3(_SkyWind.x, _SkyView.x, _SkyWind.y) + _SkyLightGrid.xyz + v;
    int layer = 1;
    float2 slab = _SkyCloud.xy;
    if (_SkyDeck.w > 0 && _SkyDeckStyle.x > 0 && p.y >= _SkyDeck.x - 0.04)
    {
        layer = 2;
        slab = _SkyDeck.xy;
    }
    if (_SkyIce.w > 0 && _SkyIce.z > 0 && p.y >= _SkyIce.x - 0.04)
    {
        layer = 3;
        slab = _SkyIce.xy;
    }
    if (p.y < slab.x - 0.065 || p.y > slab.x + slab.y + 0.065)
    {
        _SkyInteriorOutput[id] = 0;
        return;
    }
    float3 light = _SkyInterior.yzw;
    float up = max(0, slab.x + slab.y - p.y);
    float height = saturate(1 - up / slab.y);
    float sunPath = min(7, up / max(light.y, 0.055));
    float optical = TsInteriorDepth(p, layer, light, sunPath, 9);
    float zenith = TsInteriorDepth(p, layer, float3(0, 1, 0), min(up, 1.1), 5);
    // Wide lobes gather light through adjacent clearings. Use the same offsets
    // on every frame so the lighting is stable when the view is rotated.
    float3 across = float3(0.21, 0.15, -0.12);
    float shadow = TsInteriorSigma(p + across, layer, 0.25) + TsInteriorSigma(p - across, layer, 0.25);
    shadow += TsInteriorSigma(p + across.zyx, layer, 0.25) + TsInteriorSigma(p - across.zyx, layer, 0.25);
    float open = exp(-0.09 * shadow);
    float skyAccess = exp(-0.53 * zenith);
    float day = smoothstep(-0.18, 0.10, _SkySun.y);
    float3 top = _TsSkyRadiance.SampleLevel(sampler_TsSkyRadiance, TsSkyUV(float3(0, 1, 0)), 0);
    float3 ambient = 0.61 * top + 0.32 * TsTint(0.55) * day + _SkyNightTop.rgb * (1 - day);
    float3 key = TsSolarTransmission(max(0.002, p.y), max(_SkySun.y, 0.006)) *
        (_SkySun.w * smoothstep(-0.10, 0.02, _SkySun.y)) +
        TsMoonColor * (_SkyMoon.w * smoothstep(0.10, 0.19, _SkyMoon.y));
    key *= TsTint(0.37) / (4 * PI);
    if (layer == 1) key *= TsDeckLight(p, light);
    float3 tint = lerp(_SkyCloudShadowTint.rgb, 1, skyAccess);
    float3 indirect = ambient * tint * (0.14 + 0.21 * height + 0.46 * skyAccess + 0.28 * open);
    float3 direct = key * exp(-optical);
    float3 wrap = key * _SkyCloudLighting.x *
        (0.26 * exp(-0.34 * optical) + (0.07 + 0.12 * open) * exp(-0.082 * optical));
#ifdef SKY_SUN_MAP
    float visibility = TsCloudSunVisibility(world);
    direct *= visibility;
    // Multiple scattering still gathers light around an occluder.
    wrap *= lerp(0.36, 1, visibility);
#endif
    float3 total = direct + wrap + indirect + TsInteriorEmitters(world, p, layer);
    float fraction = dot(direct, float3(1, 1, 1)) / max(0.0001, dot(total, float3(1, 1, 1)));
    _SkyInteriorOutput[id] = float4(clamp(total, 0, 64000), saturate(fraction));
}
#endif
