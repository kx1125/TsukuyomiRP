#ifndef TSUKUYOMI_UPPER_CLOUDS_INCLUDED
#define TSUKUYOMI_UPPER_CLOUDS_INCLUDED

float4 _SkyDeck;      // base km, thickness km, horizontal scale, density
float4 _SkyDeckStyle; // cover, ice altitude km, shadow weight, integration budget
float4 _SkyDrift;     // offsets relative to the main weather field, XZ for each layer
Texture3D<float4> _SkyCloudAir, _SkyCloudAirRGB;
SamplerState sampler_SkyCloudAir;
float _SkyCloudHasAir;
int _SkyTraceLayer; // 0 = legacy, 1 = low, 2 = middle, 3 = ice, 4 = full sphere capture

#include "SkyCloudField.hlsl"

// Cheap low-frequency shadow on the main cloud tops. The surface cookie below
// integrates actual 3D density, including the spaces between cells.
float TsDeckLight(float3 pointKm, float3 light)
{
    if (_SkyDeck.w <= 0 || light.y <= 0.01 || _SkyDeckStyle.z <= 0) return 1;
    float reach = (_SkyDeck.x + 0.45 * _SkyDeck.y - pointKm.y) / max(light.y, 0.045);
    float cover = TsMiddleField(pointKm.xz + reach * light.xz);
    float tau = _SkyDeck.w * _SkyCloud.w * _SkyDeck.y * cover * cover * 1.7 / max(light.y, 0.28);
    return lerp(1, exp(-tau), _SkyDeckStyle.z * smoothstep(0.01, 0.15, light.y));
}

// L_layer is premultiplied by layer coverage. Air in front of the uncovered
// fraction already belongs to the more distant layer (or to the sky).
float3 TsLayerAir(float3 dir, float3 background, float3 radiance, float coverage, float distanceKm)
{
    float3 colored = radiance * _SkyCloudTint.rgb;
    float3 original = lerp(background * coverage, colored, exp(-0.028 * distanceKm));
    if (_SkyCloudHasAir < 0.5 || coverage <= 0) return original;
    float depth = sqrt(saturate(distanceKm / _TsukuyomiAerialParams.y));
    float3 coord = float3(TsSkyUV(dir), (depth * 31.0 + 0.5) / 32.0);
    float4 air = _SkyCloudAir.SampleLevel(sampler_SkyCloudAir, coord, 0);
    float3 through = air.a;
    if (_SkyCloudHasAir > 1.5) through = _SkyCloudAirRGB.SampleLevel(sampler_SkyCloudAir, coord, 0).rgb;
    float3 lit = colored * through + air.rgb * coverage;
    // The table ends at the authored distance. Continue into the same background
    // over the remaining grazing-ray range, instead of clamping clouds to one hue.
    float tail = 1 - exp(-0.06 * max(0, distanceKm - _TsukuyomiAerialParams.y));
    return lerp(original, lerp(lit, background * coverage, tail), _SkyFarAir.x);
}

float4 TsTraceMiddle(float3 origin, float3 dir, float jitter, float3 background, float3 ambient,
    float3 light, float3 phase, float solar, float lunar, out float moment)
{
    moment = 0;
    float2 slab = TsCloudSlab(origin.y, dir.y, _SkyDeck.x, _SkyDeck.y);
    float start = slab.x;
    float end = slab.y;
    if (end <= start) return float4(0, 0, 0, 1);
    float budget = _SkyDeckStyle.w * (1 + 0.62 * (1 - smoothstep(0.12, 0.45, abs(dir.y))));
    float stepKm = (end - start) / budget;
    float detail = 1 - smoothstep(0.24, 0.85, stepKm / _SkyDeck.z);
    float3 gas = TsSolarTransmission(_SkyDeck.x + 0.5 * _SkyDeck.y, max(0.007, _SkySun.y));
    float3 direct = (gas * (_SkySun.w * solar) + TsMoonColor * (_SkyMoon.w * lunar)) * TsTint(dir.y) / (4 * PI);
    float3 sum = 0;
    float T = 1;
    float extinction = 3.4;
    [loop] for (int j = 0; j < (int)ceil(budget); ++j)
    {
        float left = start + stepKm * j;
        float span = clamp(end - left, 0, stepKm);
        if (_SkyTraceLayer > 0)
        {
            float2 q = min(float2(j, j + 1) / budget, 1);
            float focus = smoothstep(3, 18, end - start) * (1 - smoothstep(0, 6, start));
            float2 edge = TsCloudNearSteps(lerp(start, end, lerp(q, q * q, focus)), q, start, end);
            left = edge.x;
            span = edge.y - edge.x;
        }
        float t = left + (0.5 + 0.34 * (jitter - 0.5)) * span;
        float3 p = origin + t * dir;
        float rho = TsMiddleDensity(p, detail);
        if (rho <= 0.0001) continue;
        float height = saturate((p.y - _SkyDeck.x) / _SkyDeck.y);
        float lightPath = _SkyDeck.y * min(1.6, (1 - height) / max(light.y, 0.08));
        float occlusion = TsMiddleDensity(p + light * (0.16 * lightPath), 0);
        float farSample = TsMiddleDensity(p + light * (0.60 * lightPath), 0);
        float tau = extinction * lightPath * (0.17 * rho + 0.42 * occlusion + 0.41 * farSample);
        float3 diffuse = ambient * lerp(_SkyCloudShadowTint.rgb * 0.54, 1.15, saturate(height + 0.23 - rho * 0.23));
        float3 lit = direct * dot(phase, exp(-tau * float3(1, 0.36, 0.11)));
        float a = 1 - exp(-rho * span * extinction);
        float w = T * a;
        float4 field = TsInteriorLight(dir * t, dir);
        sum += w * lerp(diffuse + lit, field.rgb, field.a);
        moment += w * t;
        T *= 1 - a;
        if (T < 0.006) break;
    }
    float fade = 1 - smoothstep(38.0, 64.0, start);
    float c = 1 - T;
    float3 result = TsLayerAir(dir, background, sum, c, moment / max(c, 1e-6));
    moment *= fade;
    return float4(result * fade, 1 - c * fade);
}
#endif
