#ifndef TSUKUYOMI_SKY_CLOUDS_INCLUDED
#define TSUKUYOMI_SKY_CLOUDS_INCLUDED

Texture3D<float4> _TsSkyNoise;
SamplerState sampler_TsSkyNoise;
Texture2D<float4> _TsSkyClouds;
SamplerState sampler_TsSkyClouds;

uint TsHashCell(uint3 id)
{
    uint h = id.x + 64 * (id.y + 64 * id.z);
    h ^= h >> 16;
    h *= 0x7feb352du;
    h ^= h >> 15;
    h *= 0x846ca68bu;
    h ^= h >> 16;
    return h;
}

// Tileable cellular noise. Bake the 27-neighbour searches once, outside the ray march.
float TsCellular(float3 uv, int period)
{
    float3 p = uv * period;
    int3 cell = (int3)floor(p);
    float d2 = 1;
    [loop] for (int z = -1; z <= 1; ++z)
    [loop] for (int y = -1; y <= 1; ++y)
    [loop] for (int x = -1; x <= 1; ++x)
    {
        int3 neighbour = cell + int3(x, y, z);
        uint h = TsHashCell((uint3)(neighbour & (period - 1)));
        float3 jitter = (float3)(uint3(h, h >> 8, h >> 16) & 255u) / 255;
        float3 delta = neighbour + jitter - p;
        d2 = min(d2, dot(delta, delta));
    }
    return 1 - sqrt(d2);
}

[numthreads(4, 4, 4)]
void CloudNoise(uint3 id : SV_DispatchThreadID)
{
    float3 uv = (id + 0.5) / 64;
    _SkyNoiseOutput[id] = float4((TsHashCell(id) & 255u) / 255.0,
        TsCellular(uv, 8), TsCellular(uv, 16), TsCellular(uv, 32));
}

float4 _SkyCloudShape;       // cumulus, erosion, inverse grouping scale, extinction / km
float4 _SkyCloudLighting;    // multiple scattering, silver lining, light steps, cirrus
float4 _SkyCloudShadowTint;

#include "SkyUpperClouds.hlsl"
#include "SkyIceClouds.hlsl"

// Quadratic intervals concentrate the light march near the scattering point. Far taps
// use the un-eroded shape so a wide step does not sparkle as a sunlit edge moves.
float TsCloudOpticalDepth(float3 pos, float3 lightDir, float refine)
{
    float thickness = _SkyCloud.y;
    float reach = min(thickness * 2.0, (_SkyCloud.x + thickness - pos.y) / max(lightDir.y, 0.04));
    float tau = 0;
    int steps = (int)_SkyCloudLighting.z;
    float stepKm = reach / (steps * steps);
    [loop] for (int i = 0; i < steps; ++i)
    {
        float stride = (2 * i + 1) * stepKm;
        float t = (i * i + i + 0.5) * stepKm;
        // Split the widest shadow intervals on backlit silhouettes. Moving
        // the taps apart continuously avoids a contour when the sun rotates.
        float split = refine * smoothstep(0.26, 0.80, stride / _SkyCloud.z);
        float detail = i < 2 ? 0.65 : 0;
        float a = TsDensity(pos + lightDir * (t - split * 0.25 * stride), detail);
        if (split > 0)
            a = 0.5 * (a + TsDensity(pos + lightDir * (t + split * 0.25 * stride), detail));
        tau += a * stride;
        if (tau * _SkyCloudShape.w > 18) break;
    }
    return tau * _SkyCloudShape.w;
}

// Henyey-Greenstein divided by the uniform phase. Two broader, less attenuated
// orders model light returning to the viewer through the sunlit cloud interior.
float TsCloudPhase(float mu, float g)
{
    float d = max(1 + g * g - 2 * g * mu, 0.0001);
    return (1 - g * g) * rsqrt(d) / d;
}

float3 TsCloudLobes(float mu)
{
    float edge = _SkyCloudLighting.y;
    float direct = 0.62 * TsCloudPhase(mu, 0.48) + 0.33 * TsCloudPhase(mu, -0.24)
        + 0.05 * TsCloudPhase(mu, 0.82) * edge;
    float wide = 0.32 * TsCloudPhase(mu, 0.26);
    return float3(direct, wide * _SkyCloudLighting.x, 0.13 * _SkyCloudLighting.x);
}

// Thin, stretched ice-cloud filaments above the main volume. Evaluate on a
// single plane so the clear regions do not require a second volume march.
float TsCirrus(float2 xz)
{
    float2 p = mul(float2x2(0.94, -0.341, 0.341, 0.94), xz);
    float body = TsNoise(float3(p.x * 0.11, 4.0, p.y * 0.19));
    float bend = TsNoise(float3(p.x * 0.13, p.y * 0.36, 19.9));
    p.y += 2.1 * bend + 1.2 * body;
    if (_SkyDeck.w > 0)
    {
        float curl = TsNoise(float3(p.x * 0.09, p.y * 0.15, 3.42));
        float eddy = TsNoise(float3(p.x * 0.31, p.y * 0.72, 2.55));
        p.y += (2.6 * curl + 0.55 * eddy) * smoothstep(0, 0.15, _SkyDeck.w);
        body *= lerp(1, smoothstep(0.12, 0.56, eddy), smoothstep(0, 0.15, _SkyDeck.w));
    }
    float trail = TsNoise(float3(p.x * 0.26, p.y * 1.10, 7.76));
    float threads = TsNoise(float3(p.x * 0.56, p.y * 3.2, 29.1));
    float fibres = TsNoise(float3(p.x * 0.68, p.y * 8.5, 8.7));
    float value = dot(float4(body, trail, threads, fibres), float4(0.51, 0.26, 0.16, 0.07));
    return smoothstep(0.49, 0.86, value) * _SkyCloudLighting.w * saturate(3.0 * _SkyWind.z);
}

// Integrate scattering and extinction together. The output is radiance premultiplied
// by coverage, with residual transmittance in alpha. Camera exposure is applied later.
float4 TsTraceCloud(float3 dir, float jitter, int layer, out float distanceKm)
{
    float3 origin = float3(_SkyWind.x, _SkyView.x, _SkyWind.y);
    float bottom = _SkyCloud.x, top = bottom + _SkyCloud.y;
    float start = max(0, (bottom - origin.y) / max(dir.y, 0.001));
    float end = min(64, (top - origin.y) / max(dir.y, 0.001));
    distanceKm = 0;
    bool multi = _SkyDeck.w > 0;
    if (layer > 0)
    {
        float2 slab = TsCloudSlab(origin.y, dir.y, bottom, _SkyCloud.y);
        start = slab.x;
        end = slab.y;
        if (layer == 1 && end <= start) return float4(0, 0, 0, 1);
        if (layer == 2 && !multi) return float4(0, 0, 0, 1);
    }
    else if (dir.y <= 0.001 || (end <= start && !multi)) return float4(0, 0, 0, 1);
    float day = smoothstep(-0.18, 0.10, _SkySun.y);
    float3 light = _SkySun.y > -0.1 ? _SkySun.xyz : _SkyMoon.xyz;
    float mu = dot(dir, light);
    float3 phase = TsCloudLobes(mu);
    float refine = smoothstep(0.72, 0.98, mu) * smoothstep(0, 0.25, _SkyDeck.w);
    float sunHeight = max(_SkySun.y, 0.005);
    float3 sun = TsSolarTransmission(bottom + 0.72 * _SkyCloud.y, sunHeight);
    float solarVisibility = smoothstep(-0.10, 0.02, _SkySun.y);
    float lunarVisibility = smoothstep(0.10, 0.19, _SkyMoon.y);
    float3 direct = sun * (_SkySun.w / (4 * PI)) * solarVisibility +
        TsMoonColor * (_SkyMoon.w / (4 * PI)) * lunarVisibility;
    direct *= TsTint(dir.y);
    float3 skyTop = _TsSkyRadiance.SampleLevel(sampler_TsSkyRadiance, TsSkyUV(float3(0, 1, 0)), 0);
    float3 ambient = 0.61 * skyTop + float3(0.32, 0.33, 0.34) * TsTint(dir.y) * day + _SkyNightTop.rgb * (1 - day);
    // The middle volume and high ice veil have their own lighting, wind and
    // depth moments. Neither is clipped against the extent of the bottom deck.
    if (layer >= 2)
    {
        float3 sky = _TsSkyRadiance.SampleLevel(sampler_TsSkyRadiance, TsSkyUV(dir), 0);
        if (layer == 2)
        {
            float m;
            float4 c = TsTraceMiddle(origin, dir, jitter, sky, ambient, light, phase,
                solarVisibility, lunarVisibility, m);
            distanceKm = clamp(m / max(1 - c.a, 1e-6), 0, 64);
            return c;
        }
        if (_SkyIce.w > 0)
            return TsTraceIce(origin, dir, jitter, sky, ambient, light, phase, solarVisibility, lunarVisibility, distanceKm);
        // Give the ice sheet a small finite extent. Rays crossing its central
        // altitude keep their optical thickness during a vertical flight.
        float2 ice = TsCloudSlab(origin.y, dir.y, _SkyDeckStyle.y - 0.12, 0.24);
        if (ice.y <= ice.x || _SkyCloudLighting.w <= 0) return float4(0, 0, 0, 1);
        float dist = min(0.5 * (ice.x + ice.y), ice.x + 6.0);
        float2 xz = origin.xz + dir.xz * dist + _SkyDrift.zw;
        float veil = TsCirrus(xz) * (1 - smoothstep(36, 64, dist));
        veil *= saturate((ice.y - ice.x) * max(0.035, abs(dir.y)) / 0.24);
        float3 key = TsSolarTransmission(_SkyDeckStyle.y, sunHeight) * (_SkySun.w * solarVisibility)
            + TsMoonColor * (_SkyMoon.w * lunarVisibility);
        float3 iceLight = ambient + key * TsTint(dir.y) * (min(1.5, 0.43 * phase.x) / (4 * PI));
        distanceKm = dist;
        return float4(TsLayerAir(dir, sky, iceLight * veil, veil, dist), 1 - veil);
    }
    float3 shade = ambient * _SkyCloudShadowTint.rgb;
    float horizon = 1 - smoothstep(0.05, 0.44, abs(dir.y));
    // Keep the sampling interval continuous as the view crosses the horizon.
    // Rounding the ray count before division creates visible horizontal bands.
    float segments = _SkyQuality.z * (1 + 0.85 * horizon);
    int steps = end > start ? (int)ceil(segments) : 0;
    if (layer == 0 && multi && steps > 0)
        direct *= TsDeckLight(origin + dir * lerp(start, end, 0.33), light);
    float stepKm = (end - start) / segments;
    float rayFootprint = stepKm / _SkyCloud.z;
    float detail = 1 - smoothstep(0.19, 0.54, rayFootprint);
    float pair = smoothstep(0.06, 0.115, rayFootprint);
    float triple = smoothstep(0.155, 0.24, rayFootprint);
    float offset = (jitter - 0.5) * (1 - pair * 0.26 - triple * 0.25) + 0.5;
    float3 radiance = 0;
    float moment = 0;
    float T = 1;
    float3 sunScatter = 0;
    [loop] for (int i = 0; i < steps; ++i)
    {
        // At grazing angles a single interval can cross a whole billow. Sample
        // two or three subintervals, then evaluate lighting once at the visible centroid.
        float left = start + i * stepKm;
        float span = clamp(end - left, 0, stepKm);
        if (layer == 1)
        {
            // Grazing rays from within the volume require short initial steps.
            float2 q = min(float2(i, i + 1) / segments, 1);
            float focus = smoothstep(5, 24, end - start) * (1 - smoothstep(0, 8, start));
            float2 edges = TsCloudNearSteps(lerp(start, end, lerp(q, q * q, focus)), q, start, end);
            left = edges.x;
            span = edges.y - edges.x;
            float footprint = span / _SkyCloud.z;
            detail = 1 - smoothstep(0.19, 0.54, footprint);
            pair = smoothstep(0.06, 0.115, footprint);
            triple = smoothstep(0.155, 0.24, footprint);
            // Centre samples near the eye to stabilize the light march inside
            // a billow. Retain jitter for distant, under-sampled density.
            float amount = lerp(0.03, 1, smoothstep(0.12, 2.4, left));
            offset = 0.5 + amount * (jitter - 0.5) * (1 - pair * 0.26 - triple * 0.25);
        }
        float halfSpan = lerp(0.25 * pair, 1.0 / 3, triple) * span;
        float t = left + offset * span;
        float3 rho = float3(TsDensity(origin + (t - halfSpan) * dir, detail), 0, 0);
        if (pair > 0)
        {
            rho.z = TsDensity(origin + (t + halfSpan) * dir, detail);
            if (triple > 0) rho.y = triple * TsDensity(origin + t * dir, detail);
        }
        float norm = pair > 0 ? rcp(2 + triple) : 1;
        float density = (rho.x + rho.y + rho.z) * norm;
        if (density <= 0.0001) continue;
        // A dense front hides the back within the same interval. Weight the light
        // evaluation point by the opacity actually visible to the camera.
        float3 trans = exp(-rho * (span * norm * _SkyCloudShape.w));
        float attenuation = trans.x * trans.y * trans.z;
        float front = 1 - trans.x;
        float back = trans.x * trans.y * (1 - trans.z);
        t += halfSpan * (back - front) / max(1 - attenuation, 0.00001);
        float3 pos = origin + t * dir;
        float tau = TsCloudOpticalDepth(pos, light, refine);
        float height = saturate((pos.y - bottom) / _SkyCloud.y);
        float3 through = exp(-tau * float3(1.0, 0.32, 0.095));
        float powder = 1 - exp(-density * 3.0);
        // Short upward occlusion resolves billows in the shade even with a low sun.
        float skyPath = _SkyCloud.y * 0.16;
        float local = TsDensity(pos + float3(0, skyPath * 0.27, 0), 0.55 * detail);
        float broad = TsDensity(pos + float3(0, skyPath, 0), 0);
        float skyDepth = (local * 0.42 + broad * 0.58) * skyPath * _SkyCloudShape.w;
        float occlusion = exp(-0.34 * skyDepth - 0.58 * density);
        // Fade directional fill at the sun/moon handoff to prevent a jump in the cloud base.
        float diffuseWeight = saturate(height * 0.88 + 0.52 * occlusion
            + 0.14 * through.y * (solarVisibility + lunarVisibility));
        float3 diffuse = lerp(shade * 0.15, ambient * 1.13, diffuseWeight);
        float3 scatter = direct * dot(phase, through) * (0.71 + 0.41 * powder);
        float weight = T * (1 - attenuation);
        if (layer == 1 && multi)
        {
            float4 field = TsInteriorLight(dir * t, dir);
            sunScatter += weight * scatter * (1 - field.a);
            radiance += weight * lerp(diffuse, field.rgb, field.a);
        }
        else
        {
            float4 field = layer == 1 ? TsInteriorLight(dir * t, dir) : 0;
            radiance += weight * lerp(diffuse + scatter, field.rgb, field.a);
        }
        moment += weight * t;
        T *= attenuation;
        if (T < 0.004) break;
    }
    float3 background = _TsSkyRadiance.SampleLevel(sampler_TsSkyRadiance, TsSkyUV(dir), 0);
    float fade = 1 - smoothstep(28.0, 63.0, start);
    if (layer == 1)
    {
        if (T >= 0.99999) return float4(0, 0, 0, 1);
        distanceKm = clamp(moment / (1 - T), 0, 64);
        // The first occupied tap jumps as wisps cross a grazing ray.
        // Filter the projection point by visibility instead.
        if (multi) radiance += sunScatter * TsDeckLight(origin + dir * distanceKm, light);
        float3 lit = TsLayerAir(dir, background, radiance, 1 - T, distanceKm);
        return float4(clamp(lit * fade, 0, 64000), lerp(1, T, fade));
    }
    fade *= smoothstep(0, 0.05, dir.y);
    // Preserve the old trace and its common moment when neither new path is active.
    if (!multi && _SkyCloudHasAir < 0.5)
    {
        if (_SkyCloudLighting.w > 0 && T > 0.015 && dir.y > 0.08)
        {
            float farKm = (top + 3.6 - origin.y) / dir.y;
            float veil = TsCirrus(origin.xz + farKm * dir.xz) * (1 - smoothstep(36, 64, farKm));
            float weight = T * veil;
            radiance += weight * (ambient + direct * min(1.5, 0.43 * phase.x));
            moment += weight * farKm;
            T *= 1 - veil;
        }
        if (T >= 0.99999) return float4(0, 0, 0, 1);
        distanceKm = moment / (1 - T);
        float3 lit = TsLayerAir(dir, background, radiance, 1 - T, distanceKm);
        return float4(clamp(lit * fade, 0, 64000), lerp(1, T, fade));
    }
    float3 composite = TsLayerAir(dir, background, radiance, 1 - T, moment / max(1 - T, 1e-6)) * fade;
    moment *= fade;
    T = lerp(1, T, fade);
    if (multi && T > 0.004)
    {
        float midMoment;
        float4 layer = TsTraceMiddle(origin, dir, jitter, background, ambient, light, phase,
            solarVisibility, lunarVisibility, midMoment);
        composite += T * layer.rgb;
        moment += T * midMoment;
        T *= layer.a;
    }
    if (_SkyCloudLighting.w > 0 && T > 0.004)
    {
        float shear = smoothstep(0, 0.15, _SkyDeck.w);
        float altitude = lerp(top + 3.6, _SkyDeckStyle.y, shear);
        float farKm = (altitude - origin.y) / dir.y;
        if (farKm > 0 && farKm < 64)
        {
            float2 ice = origin.xz + farKm * dir.xz + shear * _SkyDrift.zw;
            float veil = TsCirrus(ice) * (1 - smoothstep(36, 64, farKm)) * smoothstep(0, 0.2, farKm);
            float3 iceKey = TsSolarTransmission(altitude, sunHeight) * (_SkySun.w * solarVisibility)
                + TsMoonColor * (_SkyMoon.w * lunarVisibility);
            float3 wisps = ambient + iceKey * TsTint(dir.y) * (min(1.5, 0.43 * phase.x) / (4 * PI));
            composite += T * TsLayerAir(dir, background, wisps * veil, veil, farKm);
            moment += T * veil * farKm;
            T *= 1 - veil;
        }
    }
    if (T >= 0.99999) return float4(0, 0, 0, 1);
    distanceKm = clamp(moment / (1 - T), 0, 64);
    return float4(clamp(composite, 0, 64000), saturate(T));
}

float TsCloudJitter(float2 pixel)
{
    return frac(52.982 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
}

[numthreads(8, 8, 1)]
void Clouds(uint3 id : SV_DispatchThreadID)
{
    float2 uv = (id.xy + 0.5) / float2(_SkyQuality.w, _SkyQuality.w * 0.5);
    float distanceKm;
    float3 d = _SkyTraceLayer == 0 ? TsCloudDirection(uv) : TsFlightDirection(uv);
    float4 result = float4(0, 0, 0, 1);
    // Isolated world-weather captures do not borrow a camera's history.
    int count = _SkyTraceLayer == 4 ? 3 : 1;
    [loop] for (int j = 0; j < count; ++j)
    {
        int layer = count > 1 ? (d.y >= 0 ? j + 1 : 3 - j) : _SkyTraceLayer;
        result = TsOverCloud(result, TsTraceCloud(d, 0.2 + 0.6 * TsCloudJitter(id.xy), layer, distanceKm));
    }
    _SkyOutput[id.xy] = result;
}

RWTexture2D<float> _SkyShadowOutput;
float4 _SkyShadowX, _SkyShadowY;

// Orthographic light-plane coordinates match URP's directional cookie transform.
// Fade out before the edge so distant terrain never samples a repeated cloud tile.
[numthreads(8, 8, 1)]
void CloudShadow(uint3 id : SV_DispatchThreadID)
{
    float2 p = (id.xy + 0.5) / 256.0 - 0.5;
    float3 pos = float3(_SkyWind.x, 0, _SkyWind.y) + p.x * _SkyShadowX.xyz + p.y * _SkyShadowY.xyz;
    float3 sun = _SkySun.xyz;
    float edge = 1 - smoothstep(0.36, 0.495, max(abs(p.x), abs(p.y)));
    float strength = _SkyShadowX.w * edge * smoothstep(0.04, 0.20, sun.y);
    float3 shadowOrigin = pos;
    const int samples = 16;
    float stepKm = _SkyCloud.y / (samples * max(sun.y, 0.04));
    pos += sun * ((_SkyCloud.x - pos.y) / max(sun.y, 0.04) + 0.5 * stepKm);
    float tau = 0;
    [loop] for (int i = 0; i < samples; ++i)
    {
        tau += TsDensity(pos, 0) * stepKm;
        pos += sun * stepKm;
        if (tau * _SkyCloudShape.w > 10) break;
    }
    float optical = tau * _SkyCloudShape.w;
    if (_SkyDeck.w > 0 && _SkyDeckStyle.z > 0 && optical < 8)
    {
        float ds = _SkyDeck.y / (8 * max(sun.y, 0.04));
        float t = (_SkyDeck.x - shadowOrigin.y) / max(sun.y, 0.04);
        float middle = 0;
        [loop] for (int j = 0; j < 8; ++j)
            middle += TsMiddleDensity(shadowOrigin + sun * (t + (j + 0.5) * ds), 0);
        optical += 3.4 * ds * middle * _SkyDeckStyle.z;
    }
    _SkyShadowOutput[id.xy] = lerp(1, exp(-optical), strength);
}

#endif
