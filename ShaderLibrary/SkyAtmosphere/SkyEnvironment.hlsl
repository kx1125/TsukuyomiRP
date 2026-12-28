#ifndef TSUKUYOMI_SKY_ENVIRONMENT_INCLUDED
#define TSUKUYOMI_SKY_ENVIRONMENT_INCLUDED

RWStructuredBuffer<float4> _SkyCubeFaces;
float4 _SkyCapture; // face size, mip, output index, has clouds

// Cubemap.SetPixels uses bottom-up rows, ordered +X, -X, +Y, -Y, +Z, -Z.
float3 TsCubeRay(uint face, float2 p)
{
    if (face == 0) return float3( 1, -p.y, -p.x);
    if (face == 1) return float3(-1, -p.y,  p.x);
    if (face == 2) return float3( p.x, 1,  p.y);
    if (face == 3) return float3( p.x,-1, -p.y);
    if (face == 4) return float3( p.x, -p.y, 1);
    return float3(-p.x, -p.y, -1);
}

float3 TsEnvironment(float3 dir)
{
    float3 sky = _TsSkyRadiance.SampleLevel(sampler_TsSkyRadiance, TsSkyUV(dir), 0);
    if (_SkyCapture.w > 1 || (_SkyCapture.w > 0 && dir.y > 0))
    {
        float4 clouds = _TsSkyClouds.SampleLevel(sampler_TsSkyClouds, _SkyCapture.w > 1 ? TsFlightUV(dir) : TsCloudUV(dir), 0);
        sky = sky * clouds.a + clouds.rgb;
    }
    return sky;
}

// Exclude the analytical discs: the directional light already supplies their specular term.
[numthreads(8, 8, 1)]
void Environment(uint3 id : SV_DispatchThreadID)
{
    uint size = (uint)_SkyCapture.x;
    if (any(id.xy >= size)) return;
    float3 n = normalize(TsCubeRay(id.z, (id.xy + 0.5) * (2.0 / size) - 1));
    float3 filtered = 0;
    if (_SkyCapture.y == 0) filtered = TsEnvironment(n);
    else
    {
        float3 tangent = normalize(cross(abs(n.y) > 0.96 ? float3(1, 0, 0) : float3(0, 1, 0), n));
        float3 bitangent = cross(n, tangent);
        float roughness = _SkyCapture.y / 5;
        float alpha = roughness * roughness;
        float weight = 0;
        [loop] for (int i = 0; i < 48; ++i)
        {
            float u = (i + 0.5) / 48;
            float az = i * 2.39996323;
            float ct = sqrt((1 - u) / (1 + (alpha * alpha - 1) * u));
            float3 h = n * ct + sqrt(saturate(1 - ct * ct)) * (tangent * cos(az) + bitangent * sin(az));
            float3 dir = reflect(-n, h);
            float ndl = saturate(dot(n, dir));
            filtered += TsEnvironment(dir) * ndl;
            weight += ndl;
        }
        filtered /= max(weight, 0.0001);
    }
    _SkyCubeFaces[(uint)_SkyCapture.z + id.z * size * size + id.y * size + id.x] = float4(filtered, 1);
}

#endif
