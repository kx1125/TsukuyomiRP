#ifndef TSUKUYOMI_CLOUD_FIELD_INCLUDED
#define TSUKUYOMI_CLOUD_FIELD_INCLUDED
// Shared by the directional trace, light cookie and the surface-depth integral.
float TsNoise(float3 p)
{
    float3 f = frac(p);
    return _TsSkyNoise.SampleLevel(sampler_TsSkyNoise, (floor(p) + f * f * (3 - 2 * f) + 0.5) / 64, 0).r;
}

// A stationary weather field in the same advected coordinates as the shadow projection.
// Broad weather systems decide where groups can grow. The 3D cellular field carves their silhouette.
float TsDensity(float3 pos, float detail)
{
    float h = (pos.y - _SkyCloud.x) / _SkyCloud.y;
    if (h <= 0 || h >= 1) return 0;
    float3 p = pos / _SkyCloud.z;
    p.xz = mul(float2x2(0.8, -0.6, 0.6, 0.8), p.xz);
    float2 field = p.xz * _SkyCloudShape.z;
    float weather = TsNoise(float3(field.x * 0.19, 10.32, field.y * 0.19) + 9.8);
    float convection = TsNoise(float3(field.x * 0.36, 1.31, field.y * 0.36) + 3.76);
    float cover = _SkyWind.z;
    float tower = _SkyCloudShape.x * saturate(0.23 + convection * 0.81 + weather * 0.29);
    float3 cell = _TsSkyNoise.SampleLevel(sampler_TsSkyNoise, p * 0.089 + 0.34, 0).gba;
    float base = max(0.009, 0.03 + 0.055 * convection + (0.078 + 0.12 * cover) *
        (0.73 - cell.x - 0.46 * cell.y));
    float top = min(1, 0.23 + 0.79 * tower + 0.14 * cover);
    float z = saturate((h - base) / (top - base));
    if (z <= 0 || z >= 1) return 0;
    // Flat condensation level, rounded shoulders, narrow cauliflower tops.
    float bottom = smoothstep(0, 0.115, z);
    float crown = smoothstep(0.18, 1, z);
    float envelope = bottom * (1 - smoothstep(0.67, 1, z));
    float threshold = 0.753 - 0.58 * cover + 0.15 * smoothstep(0.5, 0.96, cover)
        + (0.245 - 0.105 * tower) * crown + 0.108 * (1 - bottom);
    float group = 0.34 * weather + 0.10 * convection;
    if (group + 0.64 < threshold) return 0;
    p.x += 0.13 * z;
    p.y *= lerp(1.42, 0.78, tower);
    p += (cell - 0.5) * (0.16 + 0.18 * z);
    float3 lobe = _TsSkyNoise.SampleLevel(sampler_TsSkyNoise, p * 0.047 + 0.746, 0).gba;
    float shape = group + dot(lobe, float3(0.232, 0.086, 0.022)) + 0.095 * cell.x
        + TsNoise(p * float3(0.49, 0.42, 0.49) + 31.17) * 0.125;
    float edge = shape - threshold;
    if (detail > 0 && abs(edge - 0.055) < 0.175)
    {
        float3 erosion = _TsSkyNoise.SampleLevel(sampler_TsSkyNoise, p * 0.31 + 0.13, 0).gba;
        float3 fray = _TsSkyNoise.SampleLevel(sampler_TsSkyNoise, p * 0.83 + erosion * 0.014, 0).gba;
        float ripple = dot(erosion - 0.46, float3(0.158, 0.063, 0.025)) +
            dot(fray - 0.46, float3(0.048, 0.028, 0.013));
        edge += _SkyCloudShape.y * detail * (ripple + 0.088 * (cell.y - 0.46));
    }
    return smoothstep(0, 0.064, edge) * envelope * _SkyCloud.w;
}

// Compact, flattened altocumulus cells in elongated, warped banks. The large
// mask is also used by the lower layer lighting and by the cookie integral.
float TsMiddleField(float2 xz)
{
    float2 p = (xz + _SkyDrift.xy) / _SkyDeck.z;
    p = mul(float2x2(0.82, 0.572, -0.572, 0.82), p);
    float w = TsNoise(float3(p.x * 0.105 + 3.2, 23.7, p.y * 0.126));
    float b = TsNoise(float3(p.x * 0.17, 6.45, p.y * 0.36 + w * 1.7));
    float mask = 0.56 * w + 0.44 * b;
    float cover = saturate(_SkyDeckStyle.x * (1 + 1.1 * (_SkyWind.z - 0.36)));
    float edge = 0.77 - cover * 0.54;
    return smoothstep(edge - 0.08, edge + 0.20, mask) * saturate(cover * 5) * saturate(_SkyWind.z * 5);
}

float TsMiddleDensity(float3 pos, float detail)
{
    float h = (pos.y - _SkyDeck.x) / _SkyDeck.y;
    if (h <= 0 || h >= 1) return 0;
    float cover = TsMiddleField(pos.xz);
    if (cover <= 0.002) return 0;
    float2 u = (pos.xz + _SkyDrift.xy) / _SkyDeck.z;
    float3 p = float3(0.77 * u.x + 0.54 * u.y + 0.4 * h, 1.23 * h, u.y - 0.70 * u.x);
    p.xz += 0.21 * (_TsSkyNoise.SampleLevel(sampler_TsSkyNoise, p * 0.115, 0).gb - 0.45);
    float3 lobe = _TsSkyNoise.SampleLevel(sampler_TsSkyNoise, p * 0.064 + 0.216, 0).gba;
    float bump = dot(lobe, float3(0.58, 0.28, 0.14)) - 0.47;
    float center = 0.44 + 0.19 * bump;
    float profile = abs(h - center) * 1.16;
    float density = 0.46 * cover + bump * 1.15 - profile - 0.10;
    if (detail > 0 && abs(density) < 0.22)
    {
        float2 fine = _TsSkyNoise.SampleLevel(sampler_TsSkyNoise, p * 0.22 + 0.631, 0).gb;
        density += detail * dot(fine - 0.47, float2(0.24, 0.112));
    }
    float shape = smoothstep(-0.055, 0.14, density) * smoothstep(0, 0.19, h) * (1 - smoothstep(0.65, 1, h));
    return shape * cover * _SkyDeck.w * _SkyCloud.w;
}

// The high cloud's footprint is defined in the same advected coordinates as
// its history. Height shears the strands, not the view-dependent sample UV.
float _SkyIceFibres;
float4 _SkyIce; // base km, depth km, opacity, zero steps selects thin cirrus
float TsFilteredIceDensity(float3 pos, float detail, float footprint)
{
    float h = (pos.y - _SkyIce.x) / _SkyIce.y;
    if (h <= 0 || h >= 1) return 0;
    // Fixed seed offset separates the ice banks from the cumulus system.
    float2 xz = pos.xz + _SkyDrift.zw + float2(10.85, -1.3);
    float2 p = mul(float2x2(0.94, -0.341, 0.341, 0.94), xz);
    float weather = TsNoise(float3(p.x * 0.103, 4.0, p.y * 0.18));
    float cover = smoothstep(0.355, 0.755, weather + 0.32 * (_SkyWind.z - 0.4));
    if (cover <= 0.001) return 0;
    float bend = TsNoise(float3(p.x * 0.104, p.y * 0.3, 19.9));
    float curl = TsNoise(float3(p.x * 0.27, p.y * 0.38, h * 0.88 + 4.7));
    float lift = h - 0.48 - 0.38 * (bend - 0.5) - 0.18 * (curl - 0.5);
    float fall = max(0, -lift);
    p += float2(2.5 * lift + 5 * fall * fall,
        1.85 * bend + 1.12 * weather + 0.58 * curl + 0.8 * lift * lift);
    // Fine cross-wind shear breaks up long straight bands.
    p.y += 0.28 * (TsNoise(float3(p.x * 0.56, p.y * 1.73, 3.8 + h)) - 0.5);
    float body = TsNoise(float3(p.x * 0.24, p.y * 1.17, h * 1.58 + 7.76));
    float threads = TsNoise(float3(p.x * 0.42 + 6, p.y * 3.4, h * 2.9 + 29.1));
    // Suppress frequencies that no longer fit a subinterval on a long
    // tangent ray. The broad bank still controls openings in the veil.
    threads = lerp(threads, 0.50, smoothstep(0.09, 0.35, footprint));
    body = lerp(body, 0.50, smoothstep(0.3, 0.92, footprint));
    float edge = 0.57 * body + 0.43 * threads + 0.13 * cover - abs(lift) * 0.81;
    if (detail > 0 && edge > 0.25)
    {
        float fibres = TsNoise(float3(p.x * 0.84, p.y * 9.6 + 0.88 * threads, h * 4.6 + 8.7));
        float split = TsNoise(float3(p.x * 1.31, p.y * 18 + 1.3 * fibres, h * 5.9));
        edge += detail * (0.30 * (fibres - 0.5) + 0.15 * (split - 0.5));
    }
    // A second, vertically coherent field survives integration through the
    // entire deck. Falling ice curves downwind. Resolve thinner combs only
    // when the density subinterval can represent them.
    float filamentDensity = 1;
    float fibreWeight = _SkyIceFibres * (1 - smoothstep(0.11, 0.37, footprint));
    if (fibreWeight > 0 && edge > 0.17)
    {
        float2 q = mul(float2x2(0.94, -0.341, 0.341, 0.94), xz);
        float drift = 0.96 * fall * fall + 0.054 * lift;
        float arc = TsNoise(float3(q.x * 0.43, q.y * 0.91, 13.56)) - 0.5;
        q.y += 1.16 * bend + 0.59 * weather + 0.47 * arc + drift;
        // Vary the cross-wind curvature along a strand. The three scales
        // share the existing cellular texture and drift with the ice bank.
        float3 billow = _TsSkyNoise.SampleLevel(sampler_TsSkyNoise,
            float3(q.x * 0.24, q.y * 0.53, lift * 0.115) + 0.386, 0).gba - 0.46;
        float ripple = TsNoise(float3(1.65 * q.x, 4.36 * q.y, 12.2 + lift)) - 0.5;
        q.y += dot(billow, float3(0.32, 0.113, 0.035)) + 0.24 * ripple;
        float breakup = TsNoise(float3(q.x * 1.07 + 12, q.y * 3.3, 8.5 + lift * 0.8));
        float filament = TsNoise(float3(q.x * 0.82 + 3 * drift, q.y * 7.8 + 1.7 * breakup, 14.7 + lift * 0.94));
        float fine = 0;
        float fineWeight = 1 - smoothstep(0.033, 0.106, footprint);
        if (fineWeight > 0)
        {
            float2 grain = float2(q.x * 2.35, q.y * 17.9 + 2.3 * breakup + 0.83 * filament);
            float whisker = TsNoise(float3(grain, 9.8 + 1.22 * lift));
            float fray = TsNoise(float3(grain * float2(1.7, 1.93), 23 + 2.3 * h));
            fine = (whisker - 0.5) * 0.27 + (fray - 0.5) * 0.11;
        }
        float veil = dot(billow, float3(0.39, 0.20, 0.07)) + 0.25 * ripple;
        float delta = 0.37 * (breakup - 0.57) + 0.54 * (filament - 0.58) + veil + fineWeight * fine;
        float strength = fibreWeight * smoothstep(0.17, 0.32, edge);
        edge += strength * delta;
        // Concentrate ice in a thin, undulating generating region. Leave a
        // broad translucent skirt below it instead of flattening the layer.
        float crest = lift - 0.12 * (breakup - 0.42);
        float core = exp2(-105 * crest * crest);
        float comb = smoothstep(0.37, 0.71, filament + 1.74 * fineWeight * fine + veil);
        filamentDensity = lerp(1, 0.105 + core * (0.28 + 1.84 * comb) + 0.32 * comb, strength);
    }
    float envelope = smoothstep(0, 0.18, h) * (1 - smoothstep(0.80, 1, h));
    return filamentDensity * smoothstep(0.34, 0.70, edge) * envelope * cover * saturate(4 * _SkyWind.z)
        * min(1.55, _SkyCloud.w);
}

float TsIceDensity(float3 pos, float detail)
{
    return TsFilteredIceDensity(pos, detail, 0);
}

float TsIceExtinction()
{
    return 2.2 * _SkyIce.z / max(0.48, _SkyIce.y);
}

// Camera-relative lookup of a world-aligned incident light field. The alpha
// channel represents the directional fraction of the total incident light.
float4 _SkyInterior; // strength, key direction
float4 _SkyLightGrid; // snapped center relative to camera in km, reciprocal span
Texture3D<float4> _TsCloudIrradiance;
#ifndef TS_SKY_RASTER
SamplerState sampler_TsCloudIrradiance;
#endif

// Keep the first samples inside the local light volume close together
// even on long grazing rays. The end points still coincide with the slab.
float2 TsCloudNearSteps(float2 edges, float2 u, float start, float end)
{
    if (_SkyLightGrid.w <= 0 || start >= 1.5) return edges;
    float2 focused = start + 0.22 * (exp2(log2(1 + (end - start) / 0.22) * u) - 1);
    return lerp(edges, focused, (1 - smoothstep(0, 1.5, start)) * smoothstep(0.5, 2.8, end - start));
}

float4 TsInteriorLight(float3 offset, float3 dir)
{
    float3 grid = (offset - _SkyLightGrid.xyz) * _SkyLightGrid.w;
    float edge = max(abs(grid.x), max(abs(grid.y), abs(grid.z)));
    float w = _SkyInterior.x * (1 - smoothstep(0.31, 0.48, edge));
    if (w <= 0 || _SkyLightGrid.w <= 0) return 0;
#ifdef TS_SKY_RASTER
    float4 field = _TsCloudIrradiance.SampleLevel(sampler_LinearClamp, grid + 0.5, 0);
#else
    float4 field = _TsCloudIrradiance.SampleLevel(sampler_TsCloudIrradiance, grid + 0.5, 0);
#endif
    float mu = dot(dir, _SkyInterior.yzw);
    float forward = 0.48 * pow(max(0.1, 1.25 - mu), -1.5);
    float phase = 0.46 + forward + 0.20 * saturate(-mu);
    return float4(field.rgb * lerp(1, phase, saturate(field.a)), w);
}

#endif
