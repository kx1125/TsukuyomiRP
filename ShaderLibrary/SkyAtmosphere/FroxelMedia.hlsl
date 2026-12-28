#ifndef TSUKUYOMI_FROXEL_MEDIA_INCLUDED
#define TSUKUYOMI_FROXEL_MEDIA_INCLUDED

Texture3D<float4> _FogField;
SamplerState sampler_FogField;
float4 _FogWind;      // integrated wind in metres, curl strength (negative if unbound)
float4 _FogPattern;   // height noise, reciprocal cell scale, local volume count, clear volume count
float4 _FogVolumes[16 * 6];

// Keep the field in world space. Flow and density advect at different speeds so
// the banks curl as they travel. Fade unresolved detail instead of jittering it.
float TsFogErosion(float3 ws, float invScale, float amount, float footprint, float vertical)
{
    if (amount <= 0 || _FogWind.w < 0) return 1;
    float width = footprint * invScale;
    float contrast = amount * (1 - smoothstep(0.35, 1.4, width));
    if (contrast <= 0) return 1;
    float3 scale = (invScale * 0.25) * float3(1, vertical, 1);
    float3 p = (ws - _FogWind.xyz) * scale;
    float detail = 1 - smoothstep(0.09, 0.55, width);
    if (_FogWind.w > 0 && detail > 0)
    {
        float3 flow = _FogField.SampleLevel(sampler_FogField, (ws - _FogWind.xyz * 0.57) * scale * 0.79, 0).xyz;
        p += flow * (0.073 * detail * _FogWind.w);
    }
    float n = _FogField.SampleLevel(sampler_FogField, p, 0).w;
    if (detail > 0)
        n += detail * 0.34 * _FogField.SampleLevel(sampler_FogField, p.zxy * 2.4 + 0.371, 0).w;
    return lerp(1, 2 * smoothstep(-0.56, 0.56, n), contrast);
}

// Clip an actual segment, rather than testing only its centre. A thin box or a
// distant ellipsoid can be considerably shorter than a single depth slice.
float2 TsFogIntersection(float3 p, float3 v, float ds, bool ball)
{
    float2 limits = float2(-0.5, 0.5) * ds;
    if (ball)
    {
        float a = max(dot(v, v), 1e-15);
        float b = dot(p, v);
        float disc = b * b - a * (dot(p, p) - 1);
        if (disc <= 0) return 0;
        float2 t = (-b + float2(-1, 1) * sqrt(disc)) / a;
        return float2(max(t.x, limits.x), min(t.y, limits.y));
    }
    float3 safe = lerp(-1, 1, step(0, v)) * max(abs(v), 1e-10);
    float3 t0 = (-1 - p) / safe, t1 = (1 - p) / safe;
    float3 lo = min(t0, t1), hi = max(t0, t1);
    return float2(max(limits.x, max(lo.x, max(lo.y, lo.z))), min(limits.y, min(hi.x, min(hi.y, hi.z))));
}

float TsFogShape(float3 p, float4 desc)
{
    float3 q = abs(p);
    float radius = desc.w > 0 ? length(p) : max(q.x, max(q.y, q.z));
    float edge = desc.y > 0 ? smoothstep(0, max(1e-5, desc.y), 1 - radius) : 1;
    return edge * exp2(-desc.z * saturate(0.5 + 0.5 * p.y));
}

float TsFogCoverage(uint k, float3 ray, float s, float ds, float width, out float2 chord)
{
    chord = 0;
    float4 bounds = _FogVolumes[k + 5];
    if (s + ds * 0.5 <= bounds.y || s - ds * 0.5 >= bounds.z) return 0;
    float4 r0 = _FogVolumes[k], r1 = _FogVolumes[k + 1], r2 = _FogVolumes[k + 2];
    float3 v = float3(dot(r0.xyz, ray), dot(r1.xyz, ray), dot(r2.xyz, ray));
    float3 p = v * s + float3(r0.w, r1.w, r2.w);
    float4 desc = _FogVolumes[k + 3];
    float2 limits = TsFogIntersection(p, v, ds, desc.w > 0);
    if (limits.y <= limits.x) return 0;
    float interval = limits.y - limits.x;
    float midpoint = 0.5 * (limits.x + limits.y);
    chord = float2(s + midpoint, interval);
    float3 mid = p + v * midpoint;
    float3 offset = v * (0.288675135 * interval);
    float coverage = 0.5 * (TsFogShape(mid + offset, desc) + TsFogShape(mid - offset, desc)) * (interval / ds);
    float3 ws = _FogEye.xyz + ray * chord.x;
    float vertical = bounds.w;
    // Short chords can be thinner than a single column. Filtering still needs to
    // account for the distance between rays, particularly on stratified layers.
    float spanY = max(abs(ray.y) * interval * 0.5, 0.65 * chord.x / _TsFroxelGrid.y);
    float footprint = max(min(width, interval), spanY * vertical);
    return coverage * desc.x * TsFogErosion(ws, bounds.x, _FogVolumes[k + 4].w, footprint, vertical);
}

// Intersect clear volumes with each contributing chord. Multiplying two independently
// averaged masks gives a bright rim when a thin bank and a cutout share a boundary.
float TsFogKeep(float3 ray, float s, float ds, float width)
{
    float keep = 1;
    [loop] for (uint i = 0; i < (uint)_FogPattern.w; ++i)
    {
        float2 chord;
        keep *= saturate(1 + TsFogCoverage(6 * i, ray, s, ds, width, chord));
    }
    return keep;
}

// RGB is scattering-weighted density, W is the scalar extinction density. Clear
// volumes affect both, independent of the component order and the number of overlaps.
float4 TsFogMediumAt(float3 ray, float s, float ds, float3 ws, out float2 lighting)
{
    float halfHeight = abs(ray.y) * ds * 0.5;
    float above = ws.y - _FogHeight.z;
    float coverage = above >= halfHeight ? 1 : saturate((above + halfHeight) / max(2 * halfHeight, 1e-7));
    float offset = sign(ray.y) * (0.5 * ds) * (1 - coverage);
    ws += ray * offset;
    s += offset;
    ds *= coverage;
    lighting = float2(s, ds);
    if (coverage <= 0) return 0;
    float nearEnd = _TsFroxelPartition.x;
    float range = _TsFroxelGrid.w;
    float fade = 1 - smoothstep(0.85 * range, range, s);
    float ratio = range > nearEnd
        ? lerp(1, _TsFroxelPartition.w, smoothstep(0.85 * nearEnd, nearEnd, s)) : 1;
    float density = TsFogDensity(ws.y) * ratio;
    float width = max(0.5 * ds, s / _TsFroxelGrid.y);
    if (density > 0) density *= TsFogErosion(ws, _FogPattern.y, _FogPattern.x, width, 1.88);
    // Interiors share one clear mask. Only boundary chords need their own
    // intersection and noise evaluation, even with many overlapping banks.
    float fullKeep = TsFogKeep(ray, s, ds, width);
    float4 result = density * fullKeep;
    // Fit one lighting interval to the first two moments of the occupied chords.
    // A short bank at a shadow edge should see the light at that bank, even when
    // it fills only a small part of the far slice. Work relative to the cell centre.
    float2 moments = float2(0, result.a * ds * ds);
    float added = 0;
    [loop] for (uint i = (uint)_FogPattern.w; i < (uint)_FogPattern.z; ++i)
    {
        uint k = 6 * i;
        float2 chord;
        float f = TsFogCoverage(k, ray, s, ds, width, chord);
        if (f > 0)
        {
            [branch] if (chord.y < ds)
                f *= TsFogKeep(ray, chord.x, chord.y, width);
            else
                f *= fullKeep;
            result += float4(_FogVolumes[k + 4].rgb, 1) * f;
            float delta = chord.x - s;
            moments += f * float2(delta, chord.y * chord.y + 12 * delta * delta);
            added += f;
        }
    }
    if (added > 0)
    {
        moments /= max(result.a, 1e-10);
        float lengthWS = sqrt(max(0, moments.y - 12 * moments.x * moments.x));
        lighting = float2(s + moments.x, max(1e-5, min(lengthWS, ds - 2 * abs(moments.x))));
    }
    return result * (fade * coverage);
}

#endif
