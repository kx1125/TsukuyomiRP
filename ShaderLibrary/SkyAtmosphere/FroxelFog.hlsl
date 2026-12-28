#ifndef TSUKUYOMI_FROXEL_FOG_INCLUDED
#define TSUKUYOMI_FROXEL_FOG_INCLUDED

// xy = columns, z = slices, w = radial range in world units. The same non-jittered,
// Y-up projection is used for ray generation, history and arbitrary surface samples.
float4 _TsFroxelGrid;
float4 _TsFroxelPartition; // near end, near slices, far slope, far height-density ratio
float4x4 _TsFroxelDirectionToClip;
TEXTURE3D(_TsFroxelIntegrated);
SAMPLER(sampler_TsFroxelIntegrated);

float TsFroxelDistance(float q)
{
    float i = q * _TsFroxelGrid.z;
    float2 split = _TsFroxelPartition.xy;
    if (i <= split.y)
    {
        float t = i / split.y;
        return split.x * t * (0.4 + 0.6 * t);
    }
    float u = (i - split.y) / max(1, _TsFroxelGrid.z - split.y);
    return split.x + (_TsFroxelGrid.w - split.x) * u * lerp(_TsFroxelPartition.z, 1, u);
}

// For reprojection invert the midpoint of adjacent boundaries, not a boundary.
float TsFroxelCoord(float distanceWS, bool midpoint)
{
    float2 split = _TsFroxelPartition.xy;
    bool tail = distanceWS > split.x && _TsFroxelGrid.z > split.y;
    float count = tail ? _TsFroxelGrid.z - split.y : split.y;
    float slope = tail ? _TsFroxelPartition.z : 0.4;
    float start = tail ? split.x : 0;
    float extent = tail ? _TsFroxelGrid.w - start : split.x;
    float t = (distanceWS - start) / max(extent, 1e-5);
    if (midpoint) t -= 0.25 * (1 - slope) / (count * count);
    t = saturate(t);
    float q = 2 * t / max(1e-6, slope + sqrt(slope * slope + 4 * (1 - slope) * t));
    return ((tail ? split.y : 0) + q * count) / _TsFroxelGrid.z;
}

float4 TsukuyomiFroxelSample(float3 toSurfaceWS)
{
    const float4 identity = float4(0, 0, 0, 1);
    if (_TsFroxelGrid.w <= 0) return identity;
    float4 clip = mul(_TsFroxelDirectionToClip, float4(toSurfaceWS, 1));
    if (clip.w <= 0) return identity;
    float2 uv = clip.xy * (0.5 / clip.w) + 0.5;
    // Layer i holds the integral through boundary i+1. Insert the identity at the eye.
    float q = TsFroxelCoord(length(toSurfaceWS), false);
    float3 uvw = float3(uv, q - 0.5 / _TsFroxelGrid.z);
    float4 fog = SAMPLE_TEXTURE3D_LOD(_TsFroxelIntegrated, sampler_TsFroxelIntegrated, uvw, 0);
    return lerp(identity, fog, saturate(q * _TsFroxelGrid.z));
}

#endif
