#ifndef TSUKUYOMI_FROXEL_LIGHTING_INCLUDED
#define TSUKUYOMI_FROXEL_LIGHTING_INCLUDED

#if defined(FOG_MAIN_SINGLE)
    #define _MAIN_LIGHT_SHADOWS 1
#elif defined(FOG_MAIN_CASCADE)
    #define _MAIN_LIGHT_SHADOWS_CASCADE 1
#endif
#if defined(FOG_ADD_SHADOWS)
    #define _ADDITIONAL_LIGHT_SHADOWS 1
#endif
#if defined(FOG_MAIN_COOKIE) || defined(FOG_ADD_COOKIE)
    #define _LIGHT_COOKIES 1
#endif
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/VolumeRendering.hlsl"
#include "../VolumetricShadows.hlsl"

Texture2D<float4> _FogIrradiance;
Texture3D<float4> _FogHistory;
SamplerState sampler_FogHistory;
float4 _FogEye;
float4 _FogHeight;       // base, top, ground, density
float4 _FogLayers;       // height falloff, low mist relative density, inverse half-height
float4 _FogMedium;       // inverse attenuation distance, sky weight, APV weight, light count
float4 _FogMain;         // anisotropy, direct scattering
float4 _FogTint;
float4 _FogLights[256];  // URP slot, anisotropy, scattering, exclusion radius squared
float4x4 _FogPreviousProjection;
float4 _FogEyeOffset;    // current eye - previous eye
float4 _FogTemporal;     // history weight, sequence / 64, local lights changed
TEXTURE2D_SHADOW(_FogShadow);
float4x4 _FogShadowMatrix;
float4 _FogShadowParams; // strength, inverse near shadow range, texel size, resolution

float TsFogDensity(float y)
{
    float h = _FogHeight.y - _FogHeight.x;
    float shape = h > 0 ? saturate((_FogHeight.y - y) / max(h, 1e-5)) : (y < _FogHeight.x ? 1 : 0);
    float above = max(y - _FogHeight.x, 0);
    float mist = 1 + _FogLayers.y * exp2(-above * _FogLayers.z);
    shape *= exp2(-(1 - shape) * _FogLayers.x);
    return y >= _FogHeight.z ? shape * _FogHeight.w * mist : 0;
}

float TsFogJitter(uint3 cell)
{
    if (_FogTemporal.x <= 0) return 0;
    // Distinct phases along the ray keep an atlas edge from shifting a whole column together.
    uint hash = cell.x * 1597334677u ^ cell.y * 3812015801u ^ cell.z * 2798796415u;
    hash = (hash ^ (hash >> 16)) * 2246822519u;
    return frac((hash & 65535u) / 65536.0 + _FogTemporal.y * 39) - 0.5;
}

float TsDistantVisibility(float3 ws)
{
    float3 coord = mul(_FogShadowMatrix, float4(ws, 1)).xyz;
    if (any(coord <= 0) || any(coord >= 1)) return 1;
    float2 edge = min(coord.xy, 1 - coord.xy);
    float fade = saturate(min(edge.x, edge.y) * _FogShadowParams.w * 0.25);
    float2 d = _FogShadowParams.z * float2(0.67, 0.31);
    float a = SAMPLE_TEXTURE2D_SHADOW(_FogShadow, sampler_LinearClampCompare, coord + float3(d, 0));
    float b = SAMPLE_TEXTURE2D_SHADOW(_FogShadow, sampler_LinearClampCompare, coord - float3(d, 0));
    return lerp(1, 0.5 * (a + b), fade * _FogShadowParams.x);
}

float3 TsFogSunAt(float3 ws)
{
    float near = 1, blend = 1;
    #if defined(FOG_MAIN_CASCADE) || defined(FOG_MAIN_SINGLE)
        blend = GetMainLightShadowFade(ws);
        if (_FogShadowParams.x > 0)
            blend = max(blend, smoothstep(0.72, 0.96, length(ws - _FogEye.xyz) * _FogShadowParams.y));
        if (blend < 1) near = VolumetricMainLightRealtimeShadow(ws);
    #endif
    float far = _FogShadowParams.x > 0 && blend > 0 ? TsDistantVisibility(ws) : 1;
    float3 visibility = lerp(near, far, blend);
    #if defined(FOG_MAIN_COOKIE)
        visibility *= SampleMainLightCookie(ws);
    #endif
    return visibility;
}

float3 TsFogSun(float3 ray, float3 center, float ds, float jitter)
{
    if (_FogMain.y <= 0) return 0;
    Light sun = GetMainLight();
    float phase = CornetteShanksPhaseFunction(_FogMain.x, clamp(dot(ray, sun.direction), -1, 1));
    // Estimate fractional visibility through this cell. Keep the jitter inside each
    // stratum so even a newly exposed column has a useful first-frame estimate.
    float3 offset = center + ray * (ds * jitter * 0.15);
    float3 stepRay = ray * (ds * 0.125);
    float3 direct = 0.25 * (TsFogSunAt(offset - 3 * stepRay) + TsFogSunAt(offset - stepRay)
        + TsFogSunAt(offset + stepRay) + TsFogSunAt(offset + 3 * stepRay));
    return direct * sun.color * _FogTint.rgb * (phase * _FogMain.y);
}

// Ray-cone intersection for a side view of the beam. The function clips a single
// froxel segment. For an axial view, march its forward half-space without dividing
// by an ill-conditioned quadratic coefficient.
float2 TsClipCone(float3 v, float3 ray, float3 axis, float cos2, float2 interval)
{
    float h = dot(v, axis);
    float b = dot(ray, axis);
    float k = cos2 - b * b;
    if (k > 1e-4)
    {
        float p = b * h - cos2 * dot(v, ray);
        float d = p * p + k * (h * h - cos2 * dot(v, v));
        if (d <= 0) return 0;
        float2 roots = (p + float2(-1, 1) * sqrt(d)) / k;
        interval = float2(max(interval.x, roots.x), min(interval.y, roots.y));
    }
    if (abs(b) > 1e-5)
    {
        float apex = -h / b;
        if (b > 0) interval.x = max(interval.x, apex);
        else interval.y = min(interval.y, apex);
    }
    return h + b * (interval.x + interval.y) * 0.5 > 0 ? interval : 0;
}

float3 TsFogLightAt(uint slot, float3 ws, float3 ray, float4 source, float4 fog)
{
    Light light = GetAdditionalPerObjectLight(slot, ws);
    if (light.distanceAttenuation <= 0) return 0;
    float3 toLight = source.xyz - source.w * ws;
    float r2 = dot(toLight, toLight);
    float falloff = source.w > 0 ? smoothstep(0, max(fog.w, 0.0025), r2) : 1;
    float phase = CornetteShanksPhaseFunction(fog.y, clamp(dot(ray, light.direction), -1, 1));
    float visibility = 1;
    #if defined(FOG_ADD_SHADOWS)
        visibility = lerp(VolumetricAdditionalLightRealtimeShadow(slot, ws, light.direction),
                          1, GetAdditionalLightShadowFade(ws));
    #endif
    #if defined(FOG_ADD_COOKIE)
        light.color *= SampleAdditionalLightCookie(slot, ws);
    #endif
    return light.color * (visibility * light.distanceAttenuation * phase * falloff * falloff);
}

float3 TsFogPunctual(float3 ray, float3 center, float ds, float jitter, float4 fog, float3 dx, float3 dy)
{
    uint slot = (uint)fog.x;
    float4 source = _AdditionalLightsPosition[slot];
    float4 attenuation = _AdditionalLightsAttenuation[slot];
    float3 v = center - source.xyz;
    float footprint = sqrt(max(dot(dx, dx), dot(dy, dy)));
    float extent = 0.5 * ds + 0.71 * footprint;
    float nearest = max(0, length(v) - extent);
    if (source.w > 0 && nearest * nearest * attenuation.x >= 1) return 0;
    bool spot = attenuation.z > 0;
    float3 axis = -_AdditionalLightsSpotDir[slot].xyz;
    float cosine = saturate(-attenuation.w / max(1e-5, attenuation.z));
    float cos2 = cosine * cosine;
    float transverse = nearest;
    if (spot)
    {
        float h = dot(v, axis);
        float tangent = sqrt(saturate(1 - cos2)) / max(cosine, 0.001);
        if (h + extent <= 0 || length(v - h * axis) > (h + extent) * tangent + extent) return 0;
        transverse *= tangent;
    }

    // Average the footprint only where the cone or point source is narrower than
    // a few pixels. Far from the emitter, keep a single ray and three samples.
    uint side = transverse < 0.32 * footprint ? 6 : (transverse < 0.8 * footprint ? 4 : (transverse < 1.8 * footprint ? 2 : 1));
    uint n = nearest < 2 * ds ? 6 : (nearest < 6 * ds ? 4 : 3);
    if (source.w == 0) side = n = 1;
    float offset = 0.5 + (1 - _FogTemporal.z) * 0.08 * jitter;
    float3 sum = 0;
    [loop] for (uint i = 0; i < side * side; ++i)
    {
        float2 uv = (float2(i % side, i / side) + 0.5) / side - 0.5;
        float3 offsetWS = dx * uv.x + dy * uv.y;
        float2 interval = float2(-0.5, 0.5) * ds;
        if (spot)
        {
            interval = TsClipCone(v + offsetWS, ray, axis, cos2, interval);
            if (interval.y <= interval.x) continue;
        }
        float3 lighting = 0;
        [loop] for (uint j = 0; j < n; ++j)
        {
            float t = lerp(interval.x, interval.y, (j + offset) / n);
            lighting += TsFogLightAt(slot, center + offsetWS + ray * t, ray, source, fog);
        }
        sum += lighting * ((interval.y - interval.x) / ds);
    }
    return sum * (fog.z / (n * side * side));
}

float3 TsFogIndirect(float2 uv, float3 center)
{
    float3 sky = _FogIrradiance.Load(int3(0, 0, 0)).rgb * _FogMedium.y;
    #if defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2)
        if (_EnableProbeVolumes && _FogMedium.z > 0)
        {
            float3 gi;
            EvaluateAdaptiveProbeVolume(GetAbsolutePositionWS(center), uv * _ScaledScreenParams.xy, gi);
            sky = lerp(sky, max(gi, 0), _FogMedium.z);
        }
    #endif
    return sky * _FogMedium.x;
}

// Reproject the *local* source, never a camera-dependent accumulated integral. Extinction
// always comes from this frame. A relative color bound catches disocclusions and light cuts.
float3 TsFilterFog(float3 fromEye, float3 current, float sigma, float3 local)
{
    if (_FogTemporal.x <= 0) return current;
    float3 v = fromEye + _FogEyeOffset.xyz;
    float4 clip = mul(_FogPreviousProjection, float4(v, 1));
    float distanceWS = length(v);
    if (clip.w <= 0 || distanceWS > _TsFroxelGrid.w) return current;
    float3 uvw = float3(clip.xy * (0.5 / clip.w) + 0.5, TsFroxelCoord(distanceWS, true));
    float3 margin = min(uvw, 1 - uvw) * _TsFroxelGrid.xyz;
    if (any(margin <= 0)) return current;
    float4 history = _FogHistory.SampleLevel(sampler_FogHistory, uvw, 0);
    float weight = _FogTemporal.x * saturate(min(margin.x, min(margin.y, margin.z)));
    weight *= 1 - smoothstep(0.04, 0.25, abs(history.a - sigma) / max(sigma, 1e-7));
    // Wind advects extinction, not the sun, its shadows or the lights. Reuse incident
    // lighting at this world point at the new density. Do not advect the visibility field.
    history.rgb *= clamp(sigma / max(history.a, 1e-7), 0.75, 1.34);
    float3 scale = max(current, history.rgb);
    float peak = max(max(scale.r, scale.g), scale.b) + 1e-7;
    float3 diff = abs(history.rgb - current);
    float relative = max(max(diff.r, diff.g), diff.b) / peak;
    weight *= 1 - smoothstep(0.22, 0.72, relative);
    if (_FogTemporal.z > 0 && any(local > 0)) weight = min(weight, 0.1);
    return current + clamp(history.rgb - current, -0.4 * peak, 0.4 * peak) * weight;
}

#endif
