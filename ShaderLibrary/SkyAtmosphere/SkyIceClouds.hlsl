#ifndef TSUKUYOMI_SKY_ICE_INCLUDED
#define TSUKUYOMI_SKY_ICE_INCLUDED

// Short softened optical-depth march toward the sun or moon. Grazing
// illumination is capped so sparse strands do not cast a solid dark wall.
float TsIceShadow(float3 pointKm, float3 light, float footprint)
{
    float reach = min(4.5, max(0, _SkyIce.x + _SkyIce.y - pointKm.y) / max(0.08, light.y));
    float sum = 0.22 * TsFilteredIceDensity(pointKm + light * (0.11 * reach), 0, footprint);
    sum += 0.32 * TsFilteredIceDensity(pointKm + light * (0.38 * reach), 0, footprint);
    sum += 0.46 * TsFilteredIceDensity(pointKm + light * (0.77 * reach), 0, footprint);
    return reach * TsIceExtinction() * sum;
}

float4 TsTraceIce(float3 eye, float3 ray, float jitter, float3 background,
    float3 ambient, float3 light, float3 phase, float solar, float lunar, out float distanceKm)
{
    distanceKm = 0;
    float2 slab = TsCloudSlab(eye.y, ray.y, _SkyIce.x, _SkyIce.y);
    if (slab.y <= slab.x || _SkyIce.z <= 0) return float4(0, 0, 0, 1);
    float grazing = 1 - smoothstep(0.045, 0.38, abs(ray.y));
    float budget = _SkyIce.w * (1 + 0.94 * grazing);
    float focus = (1 - smoothstep(0, 7, slab.x)) * smoothstep(2, 14, slab.y - slab.x);
    float3 sun = TsSolarTransmission(_SkyIce.x + _SkyIce.y * 0.52, max(0.006, _SkySun.y));
    float3 key = (sun * (_SkySun.w * solar) + TsMoonColor * (_SkyMoon.w * lunar)) * TsTint(ray.y) / (4 * PI);
    float3 sum = 0;
    float moment = 0, T = 1;
    [loop] for (int j = 0; j < (int)ceil(budget); ++j)
    {
        float2 u = min(float2(j, j + 1) / budget, 1);
        float2 edges = TsCloudNearSteps(lerp(slab.x, slab.y, lerp(u, u * u, focus)), u, slab.x, slab.y);
        float ds = edges.y - edges.x;
        float t = edges.x + ds * (0.5 + (jitter - 0.5) * 0.24 * smoothstep(0.25, 3, edges.x));
        float3 p = eye + ray * t;
        float detail = 1 - smoothstep(0.08, 0.24, ds);
        float footprint = ds * 0.333;
        float density = TsFilteredIceDensity(p, detail, footprint);
        if (ds > 0.045)
        {
            float3 spread = ray * (ds * 0.333 * smoothstep(0.045, 0.125, ds));
            density = (density + TsFilteredIceDensity(p + spread, detail, footprint)
                + TsFilteredIceDensity(p - spread, detail, footprint)) / 3;
        }
        density *= 1 - smoothstep(36, 64, t);
        if (density < 0.0001) continue;
        float tau = TsIceShadow(p, light, ds);
        float height = saturate((p.y - _SkyIce.x) / _SkyIce.y);
        float3 diffuse = ambient * lerp(0.61 * _SkyCloudShadowTint.rgb, 1.14, saturate(0.22 + height - 0.19 * density));
        float3 source = diffuse + key * dot(phase * float3(0.69, 0.88, 1.1), exp(-tau * float3(1, 0.40, 0.13)));
        float4 local = TsInteriorLight(t * ray, ray);
        float weight = T * (1 - exp(-density * ds * TsIceExtinction()));
        sum += weight * lerp(source, local.rgb, local.a);
        moment += t * weight;
        T -= weight;
        if (T < 0.003) break;
    }
    distanceKm = clamp(moment / max(1 - T, 1e-6), 0, 64);
    return float4(clamp(TsLayerAir(ray, background, sum, 1 - T, distanceKm), 0, 64000), saturate(T));
}

#endif
