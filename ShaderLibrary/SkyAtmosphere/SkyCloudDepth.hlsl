#ifndef TSUKUYOMI_CLOUD_DEPTH_INCLUDED
#define TSUKUYOMI_CLOUD_DEPTH_INCLUDED
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

// Published only from the depth composite through the end of transparents.
// Geometry samples the same advected fields as the sky, independent of scene Z format.
float4 _TsFlightParams; // km/unit (0 disables), eye altitude, steps, active upper layers
float4 _SkyCloud, _SkyCloudShape, _SkyWind, _SkyDeck, _SkyDeckStyle, _SkyDrift;
TEXTURE2D(_TsFlightLow);
TEXTURE2D(_TsFlightMiddle);
TEXTURE2D(_TsFlightIce);
TEXTURE3D(_TsFlightNoise);
SAMPLER(sampler_TsFlightLow);
#define _TsSkyNoise _TsFlightNoise
#define sampler_TsSkyNoise sampler_LinearRepeat
#define TS_SKY_RASTER 1
#include "SkyCloudField.hlsl"
#undef TS_SKY_RASTER
#undef sampler_TsSkyNoise
#undef _TsSkyNoise

float4 _TsFlightTint;

float TsClipDensity(float3 p, float detail, int deck)
{
    if (deck == 3) return TsIceDensity(p, detail);
    return deck == 2 ? TsMiddleDensity(p, detail) : TsDensity(p, detail);
}

// Integrate only up to the surface, including local incident light for nearby
// samples. Outside that field fall back to the layer's filtered source colour.
float4 TsClipDeck(float4 layer, float3 ray, float2 interval, float depth, int deck)
{
    float coverage = 1 - saturate(layer.a);
    if (coverage < 0.00001 || depth <= interval.x || interval.y <= interval.x)
        return float4(0, 0, 0, 1);
    if (depth >= interval.y) return layer;
    float3 eye = float3(_SkyWind.x, _TsFlightParams.y, _SkyWind.y);
    float lengthKm = depth - interval.x;
    float span = interval.y - interval.x;
    float budget = _TsFlightParams.z;
    float sigma = deck == 3 ? TsIceExtinction() : (deck == 2 ? 3.4 : _SkyCloudShape.w);
    float scale = deck == 3 ? 0.45 : (deck == 2 ? _SkyDeck.z : _SkyCloud.z);
    float4 localLight = 0;
    float T = 1;
    // Do not distribute a mountain's samples over the invisible portion of a
    // 64 km grazing ray. Use a fixed grid close up, then extend it to the hit.
    float reach = min(span, max(lengthKm, scale * 4));
    float stepKm = reach / budget;
    float tau = 0;
    [loop] for (int j = 0; j < (int)budget; ++j)
    {
        float start = interval.x + j * stepKm;
        float ds = min(stepKm, depth - start);
        if (ds <= 0 || tau > 8) break;
        float3 pos = eye + (start + 0.5 * ds) * ray;
        float footprint = ds / scale;
        float detail = 1 - smoothstep(0.19, 0.54, footprint);
        float3 offset = (0.25 * ds * smoothstep(0.12, 0.25, footprint)) * ray;
        float rho = TsClipDensity(pos - offset, detail, deck);
        if (footprint > 0.12)
        {
            float other = TsClipDensity(pos + offset, detail, deck);
            rho = (rho + other) * 0.5;
        }
        if (deck == 3) rho *= 1 - smoothstep(36, 64, start + 0.5 * ds);
        tau += rho * ds * sigma;
        if (_SkyLightGrid.w > 0 && rho > 0 && start < 2.8)
        {
            float4 light = TsInteriorLight(pos - eye, ray);
            float endT = exp(-tau);
            localLight += float4(light.rgb, 1) * (light.a * (T - endT));
            T = endT;
        }
    }
    float rawCoverage = 1 - exp(-tau);
    float c = min(coverage, rawCoverage);
    // Ease the last few percent to the temporally filtered endpoint.
    c = lerp(c, coverage, smoothstep(0.92, 1, lengthKm / span));
    float3 mean = layer.rgb / coverage;
    float3 correction = localLight.rgb * _TsFlightTint.rgb - localLight.a * mean;
    // A clipped segment approaches the exact filtered result as the last
    // visible part of the ray is included. A clear pane must not double-fog.
    float blend = 1 - smoothstep(0.72, 1, c / coverage);
    float3 lit = mean * c + correction * (blend * min(1, c / max(rawCoverage, 1e-6)));
    return float4(max(0, lit), 1 - c);
}

float4 TsCloudPrefix(float3 toSurfaceWS)
{
    const float4 clearLayer = float4(0, 0, 0, 1);
    float4 result = clearLayer;
    UNITY_BRANCH if (_TsFlightParams.x > 0)
    {
        float4 low = clearLayer;
        float4 mid = clearLayer;
        float4 ice = clearLayer;
        float distanceWS = max(length(toSurfaceWS), 1e-6);
        float3 dir = toSurfaceWS / distanceWS;
        float depth = distanceWS * _TsFlightParams.x;
        float eye = _TsFlightParams.y;
        float2 uv = TsFlightUV(dir);
        float2 ab = TsCloudSlab(eye, dir.y, _SkyCloud.x, _SkyCloud.y);
        UNITY_BRANCH if (depth > ab.x && ab.y > ab.x)
            low = TsClipDeck(SAMPLE_TEXTURE2D_LOD(_TsFlightLow, sampler_TsFlightLow, uv, 0), dir, ab, depth, 1);
        ab = TsCloudSlab(eye, dir.y, _SkyDeck.x, _SkyDeck.y);
        UNITY_BRANCH if (((int)_TsFlightParams.w & 1) && depth > ab.x && ab.y > ab.x)
            mid = TsClipDeck(SAMPLE_TEXTURE2D_LOD(_TsFlightMiddle, sampler_TsFlightLow, uv, 0), dir, ab, depth, 2);
        ab = TsCloudSlab(eye, dir.y, _SkyIce.x, _SkyIce.y);
        if (_TsFlightParams.w >= 2 && depth > ab.x && ab.y > ab.x)
        {
            float w = saturate((depth - ab.x) / max(ab.y - ab.x, 1e-6));
            float4 whole = SAMPLE_TEXTURE2D_LOD(_TsFlightIce, sampler_TsFlightLow, uv, 0);
            if (_SkyIce.w > 0) ice = TsClipDeck(whole, dir, ab, depth, 3);
            else ice = lerp(ice, whole, w);
        }
        result = dir.y >= 0 ? TsOverCloud(low, TsOverCloud(mid, ice)) : TsOverCloud(ice, TsOverCloud(mid, low));
    }
    return result;
}
#endif
