#ifndef TSUKUYOMI_SKY_MAPPING_INCLUDED
#define TSUKUYOMI_SKY_MAPPING_INCLUDED

// Fixed local up with world-space azimuth. Longitude wraps, elevation clamps.
// The square-root distribution spends most latitude samples around the horizon.
float3 TsSkyDirection(float2 uv)
{
    float azimuth = (uv.x - 0.5) * TWO_PI;
    float s = uv.y * 2 - 1;
    float latitude = s * abs(s) * HALF_PI;
    return float3(sin(azimuth) * cos(latitude), sin(latitude), cos(azimuth) * cos(latitude));
}

float2 TsSkyUV(float3 dir)
{
    float azimuth = atan2(dir.x, dir.z + 1e-8);
    float s = asin(clamp(dir.y, -1, 1)) / HALF_PI;
    return 0.5 + float2(azimuth / TWO_PI, 0.5 * sign(s) * sqrt(abs(s)));
}

float2 TsCloudUV(float3 dir)
{
    // Quadratic elevation distributes samples near the horizon with finite spacing at the pole.
    float elevation = asin(saturate(dir.y)) / HALF_PI;
    return float2(0.5 + atan2(dir.x, dir.z + 1e-8) / TWO_PI, sqrt(0.25 + 2 * elevation) - 0.5);
}

float3 TsCloudDirection(float2 uv)
{
    float y = sin((uv.y * (0.5 + 0.5 * uv.y)) * HALF_PI);
    float phi = (uv.x - 0.5) * TWO_PI;
    float r = sqrt(saturate(1 - y * y));
    return float3(sin(phi) * r, y, cos(phi) * r);
}

// Full sphere with a fixed pole and an unbroken latitude coordinate at the horizon.
// Keeping the projection identical above, below and inside a deck avoids remapping
// temporal data when the camera crosses a boundary.
float2 TsFlightUV(float3 d)
{
    return float2(0.5 + atan2(d.x, d.z + 1e-8) / TWO_PI, 0.5 + asin(clamp(d.y, -1, 1)) / PI);
}

float3 TsFlightDirection(float2 uv)
{
    float2 a = (uv - 0.5) * float2(TWO_PI, PI);
    return float3(sin(a.x) * cos(a.y), sin(a.y), cos(a.x) * cos(a.y));
}

// Positions and distances are kilometres. Horizontal rays inside a layer
// traverse the full range. Outside they must never leak through a parallel slab.
float2 TsCloudSlab(float eye, float dy, float bottom, float thickness)
{
    if (abs(dy) < 1e-6) return float2(0, eye > bottom && eye < bottom + thickness ? 64 : 0);
    float2 ends = (float2(bottom, bottom + thickness) - eye) / dy;
    return clamp(float2(min(ends.x, ends.y), max(ends.x, ends.y)), 0, 64);
}

float4 TsOverCloud(float4 front, float4 back)
{
    return float4(front.rgb + front.a * back.rgb, front.a * back.a);
}
#endif
