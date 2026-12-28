#ifndef TSUKUYOMI_SKY_CLOUD_RECONSTRUCTION_INCLUDED
#define TSUKUYOMI_SKY_CLOUD_RECONSTRUCTION_INCLUDED

// The red channel stores the opacity-weighted first moment in km. Filtering the
// moment and the opacity together avoids pulling thin edges towards the camera.
RWTexture2D<float> _SkyCloudMomentOutput;
Texture2D<float4> _SkyCloudTrace, _SkyCloudPrevious;
Texture2D<float> _SkyCloudTraceMoment, _SkyCloudPreviousMoment;
SamplerState sampler_SkyCloudPrevious, sampler_SkyCloudPreviousMoment;
float4 _SkyDriftMotion;     // relative middle and high layer wind, km
float4 _SkyCloudEvolution; // relighting, weather, flight, cut proximity
int _SkyCloudRowStep;
float4 _SkyTraceCone; // xyz reflected into the upper half-space, w = conservative aperture

float TsCloudAlignment(float3 dir)
{
    return dot(float3(dir.x, abs(dir.y), dir.z), _SkyTraceCone.xyz);
}
float4 _SkyCloudPattern;   // XY lattice offset, Z stride, W jitter rotation
float4 _SkyCloudMotion;    // current minus previous origin in cloud space, confidence

[numthreads(8, 8, 1)]
void CloudSamples(uint3 id : SV_DispatchThreadID)
{
    // Separate the four parity classes into contiguous thread groups. Outside
    // the two view cones only even/even threads need to execute the march.
    bool focused = _SkyTraceCone.w > 0;
    if (focused)
    {
        uint halfSide = (uint)_SkyQuality.w >> 2;
        id.xy = ((id.xy & (halfSide - 1)) << 1) + (uint2)(id.xy >= halfSide);
    }
    float2 pixel = id.xy * float2(_SkyCloudPattern.z, _SkyCloudRowStep) + _SkyCloudPattern.xy;
    float2 uv = (pixel + 0.5) / float2(_SkyQuality.w, _SkyQuality.w * 0.5);
    // Evaluate interleaved gradient noise on the actual trace grid. Taking
    // every other texel of a full grid aliases to diagonal bands in flight.
    float gradient = TsCloudJitter(_SkyTraceLayer == 0 || _SkyCloudRowStep == 1 ? pixel : id.xy);
    float jitter = 0.90 * gradient + 0.10 * frac(gradient + _SkyCloudPattern.w);
    float distanceKm;
    float3 ray = _SkyTraceLayer == 0 ? TsCloudDirection(uv) : TsFlightDirection(uv);
    // Keep enough overlap for the resolve filter (four columns and two
    // rows). The angular bound also holds across poles and longitude wrap.
    if (focused && ((id.x | id.y) & 1u) && TsCloudAlignment(ray) < _SkyTraceCone.w - 40 / _SkyQuality.w)
    {
        _SkyOutput[id.xy] = float4(0, 0, 0, 1);
        _SkyCloudMomentOutput[id.xy] = 0;
        return;
    }
    float4 value = TsTraceCloud(ray, 0.20 + 0.60 * jitter, _SkyTraceLayer, distanceKm);
    _SkyOutput[id.xy] = value;
    _SkyCloudMomentOutput[id.xy] = distanceKm * (1 - value.a);
}

int2 TsAddressCloud(int2 p, int width)
{
    // All supported maps have power-of-two widths. Longitude wraps, latitude clamps.
    return int2(p.x & (width - 1), clamp(p.y, 0, (width >> 1) - 1));
}

bool TsOutsideLayer(float2 uv)
{
    float2 slab = _SkyTraceLayer == 1 ? _SkyCloud.xy : (_SkyTraceLayer == 2 ?
        _SkyDeck.xy : _SkyIce.xy);
    float2 span = TsCloudSlab(_SkyView.x, sin((uv.y - 0.5) * PI), slab.x, slab.y);
    return span.y <= span.x;
}

// Seed from a full trace. A compact spatial filter also smooths unanimated skies,
// where no further work will be scheduled until lighting or density changes.
[numthreads(8, 8, 1)]
void CloudSeed(uint3 id : SV_DispatchThreadID)
{
    int width = (int)_SkyQuality.w;
    if (_SkyTraceLayer > 0 && TsOutsideLayer((id.xy + 0.5) / float2(width, width >> 1)))
    {
        _SkyOutput[id.xy] = float4(0, 0, 0, 1);
        _SkyCloudMomentOutput[id.xy] = 0;
        return;
    }
    float4 sum = 0;
    float moment = 0;
    [unroll] for (int y = -1; y <= 1; ++y)
    [unroll] for (int x = -1; x <= 1; ++x)
    {
        int2 p = TsAddressCloud(int2(id.xy) + int2(x, y), width);
        // Binary fractions keep an all-clear neighbourhood exactly transparent on FP16 stores.
        float w = (x == 0 ? 0.75 : 0.125) * (y == 0 ? 0.75 : 0.125);
        sum += _SkyCloudTrace[p] * w;
        moment += _SkyCloudTraceMoment[p] * w;
    }
    _SkyOutput[id.xy] = sum;
    _SkyCloudMomentOutput[id.xy] = moment;
}

// A five-tap cubic approximation reduces the repeated bilinear diffusion of
// reprojected fronts. Limit negative lobes before storing premultiplied light.
float4 TsHistoryRadiance(float2 uv, float2 size, float4 linearValue)
{
    float2 p = uv * size - 0.5;
    float2 center = floor(p) + 0.5;
    float2 t = frac(p);
    float2 w0 = -0.5 * t * (1 - t) * (1 - t);
    float2 w3 = -0.5 * t * t * (1 - t);
    float2 w12 = 1 - w0 - w3;
    float2 w2 = t * (0.5 + t * (2 - 1.5 * t));
    float2 middle = (center + w2 / w12) / size;
    float2 left = (center - 1) / size;
    float2 right = (center + 2) / size;
    float2 edge0 = w0 * w12.yx;
    float2 edge3 = w3 * w12.yx;
    float wc = w12.x * w12.y;
    float4 c = _SkyCloudPrevious.SampleLevel(sampler_SkyCloudPrevious, middle, 0) * wc;
    c += _SkyCloudPrevious.SampleLevel(sampler_SkyCloudPrevious, float2(left.x, middle.y), 0) * edge0.x;
    c += _SkyCloudPrevious.SampleLevel(sampler_SkyCloudPrevious, float2(middle.x, left.y), 0) * edge0.y;
    c += _SkyCloudPrevious.SampleLevel(sampler_SkyCloudPrevious, float2(right.x, middle.y), 0) * edge3.x;
    c += _SkyCloudPrevious.SampleLevel(sampler_SkyCloudPrevious, float2(middle.x, right.y), 0) * edge3.y;
    c /= wc + dot(edge0 + edge3, float2(1, 1));
    float4 limit = float4(linearValue.rgb * 0.20, min(linearValue.a, 1 - linearValue.a) * 0.20);
    return linearValue + clamp(c - linearValue, -limit, limit) * 0.84;
}

[numthreads(8, 8, 1)]
void CloudResolve(uint3 id : SV_DispatchThreadID)
{
    int width = (int)_SkyQuality.w;
    float2 size = float2(width, width >> 1);
    float2 uv = (id.xy + 0.5) / size;
    float3 ray = _SkyTraceLayer == 0 ? TsCloudDirection(uv) : TsFlightDirection(uv);
    if (_SkyTraceLayer > 0 && TsOutsideLayer(uv))
    {
        _SkyOutput[id.xy] = float4(0, 0, 0, 1);
        _SkyCloudMomentOutput[id.xy] = 0;
        return;
    }
    bool sparse = _SkyTraceCone.w > 0 && TsCloudAlignment(ray) < _SkyTraceCone.w;
    float2 stride = sparse ? float2(4, 2) : float2(2, _SkyCloudRowStep);
    float2 grid = (float2(id.xy) - _SkyCloudPattern.xy) / stride;
    int2 cell = (int2)floor(grid);
    float2 f = frac(grid);

    // Get the four fresh rays surrounding this direction, including the wrap across -Z.
    // An exact lattice match gives the current ray a weight of one.
    float4 cur = 0, lo = 65504, hi = 0;
    float moment = 0;
    [unroll] for (int y = 0; y < 2; ++y)
    [unroll] for (int x = 0; x < 2; ++x)
    {
        int2 p = cell + int2(x, y);
        int shift = sparse ? 1 : 0;
        p.x &= (width >> (1 + shift)) - 1;
        p.y = clamp(p.y, 0, (width >> (_SkyCloudRowStep + shift)) - 1);
        p <<= shift;
        float4 sampleValue = _SkyCloudTrace[p];
        float w = (x == 0 ? 1 - f.x : f.x) * (y == 0 ? 1 - f.y : f.y);
        lo = min(lo, sampleValue);
        hi = max(hi, sampleValue);
        cur += w * sampleValue;
        moment += w * _SkyCloudTraceMoment[p];
    }
    float rapid = _SkyCloudEvolution.z;
    if (!sparse && rapid > 0 && any(f > 0))
    {
        // Limited high-frequency reconstruction for the stable half-width
        // lattice. Match longitude wrapping and do not sharpen past fresh taps.
        float2 inv = stride / size;
        float2 p = (grid + 0.5) * inv;
        float4 wide = _SkyCloudTrace.SampleLevel(sampler_SkyCloudPrevious, p + float2(inv.x, 0), 0)
            + _SkyCloudTrace.SampleLevel(sampler_SkyCloudPrevious, p - float2(inv.x, 0), 0)
            + _SkyCloudTrace.SampleLevel(sampler_SkyCloudPrevious, p + float2(0, inv.y), 0)
            + _SkyCloudTrace.SampleLevel(sampler_SkyCloudPrevious, p - float2(0, inv.y), 0);
        float4 detailed = clamp(cur + 0.32 * (cur - 0.25 * wide), lo, hi);
        // Keep the centroid paired with the corrected opacity.
        float4 filtered = lerp(cur, detailed, rapid);
        moment *= clamp((1 - filtered.a) / max(0.0001, 1 - cur.a), 0, 2);
        cur = filtered;
    }
    float opacity = 1 - cur.a;
    float range = moment / max(opacity, 0.0001);
    // A missing low-resolution sample is ambiguous. In particular, a thin wisp may
    // cover just one of the four sub-lattices. Recover its depth before reprojection.
    if (opacity < 0.001)
    {
        float oldA = _SkyCloudPrevious[id.xy].a;
        if (oldA >= 0.9999 && lo.a >= 0.9999)
        {
            _SkyOutput[id.xy] = float4(0, 0, 0, 1);
            _SkyCloudMomentOutput[id.xy] = 0;
            return;
        }
        range = _SkyCloudPreviousMoment[id.xy] / max(1 - oldA, 0.0001);
    }
    float3 q = ray * range + _SkyCloudMotion.xyz;
    // At thin overlaps the opacity moment moves continuously between the three
    // altitude bands. Interpolate only wind, never scale camera translation.
    if (_SkyTraceLayer == 0 && _SkyDeck.w > 0)
    {
        float h = _SkyView.x + ray.y * range;
        float mid = smoothstep(_SkyCloud.x + _SkyCloud.y, _SkyDeck.x, h);
        float ice = smoothstep(_SkyDeck.x + _SkyDeck.y, _SkyDeckStyle.y, h);
        q.xz += lerp(_SkyDriftMotion.xy * mid, _SkyDriftMotion.zw, ice);
    }
    float expected = max(length(q), 0.0001);
    float3 prevRay = q / expected;
    float2 previousUV = range > 0.01 ? (_SkyTraceLayer == 0 ? TsCloudUV(prevRay) : TsFlightUV(prevRay)) : uv;
    float4 history = _SkyCloudPrevious.SampleLevel(sampler_SkyCloudPrevious, previousUV, 0);
    float oldMoment = _SkyCloudPreviousMoment.SampleLevel(sampler_SkyCloudPreviousMoment, previousUV, 0);
    float oldOpacity = 1 - history.a;
    float oldRange = oldMoment / max(oldOpacity, 0.0001);
    history = TsHistoryRadiance(previousUV, size, history);
    float2 offset = abs(previousUV - uv);
    offset.x = min(offset.x, 1 - offset.x);
    float speed = length(offset * size);
    float travel = smoothstep(0.03, 1.25, speed);
    float reaction = 1 - _SkyCloudMotion.w;
    float risk = saturate(travel + reaction);
    // Sample the history on the same lattice as the four current taps. The difference
    // measures illumination or density change without mistaking subpixel detail for motion.
    float2 response = _SkyCloudEvolution.xy * (1 - travel);
    if (max(response.x, response.y) > 0.005)
    {
        float4 matched = 0;
        [unroll] for (int j = 0; j < 2; ++j)
        [unroll] for (int i = 0; i < 2; ++i)
        {
            float2 d = float2(i, j) - f;
            float w = (1 - abs(d.x)) * (1 - abs(d.y));
            matched += _SkyCloudPrevious.SampleLevel(sampler_SkyCloudPrevious, previousUV + (stride * d) / size, 0) * w;
        }
        float3 gain = (cur.rgb * (1 - matched.a) + 0.001) / (matched.rgb * opacity + 0.001);
        float3 lit = history.rgb * (1 + clamp(gain - 1, -0.045 * response.x, 0.045 * response.x));
        float4 predicted = history + clamp(cur - matched, -0.12, 0.12);
        history.rgb = lerp(history.rgb, lit, saturate(response.x * 1.45) * smoothstep(0.01, 0.2, 1 - max(cur.a, matched.a)));
        history = lerp(history, predicted, response.y);
        history.rgb = max(0, history.rgb);
        history.a = saturate(history.a);
    }
    float error = abs(oldRange - expected) / max(expected, 0.1);
    float depthReject = smoothstep(0.10, 0.36, error);
    float alphaReject = smoothstep(0.18, 0.72, abs(history.a - cur.a));
    float reject = max(alphaReject, depthReject);
    float4 room = (hi - lo) * 0.19 + float4(0.014, 0.014, 0.014, 0.05);
    float4 limited = clamp(history, lo - room, hi + room);
    history = lerp(history, limited, saturate(risk * 1.5));

    // In a slow-moving sky, off-lattice interpolation would erase high frequencies
    // and introduce a four-frame flicker. Accumulate exact rays much more strongly.
    bool fresh = all(f == 0);
    float change = (fresh ? 0.105 : 0.001) + risk * (fresh ? 0.33 : 0.09);
    change += reject * (0.68 * risk + (fresh ? 0.008 : 0));
    change = saturate(change + reaction);
    if ((_SkyTraceLayer == 0 && q.y <= 0) || range < 0.01) change = 1;
    if (_SkyTraceLayer > 0)
    {
        // Near dense cloud, even a short camera move can reveal completely new
        // density. Do not let the far side of that volume leak into a new ray.
        float travelKm = length(_SkyCloudMotion.xyz);
        float nearRisk = smoothstep(0.035, 0.26, travelKm / max(0.012, range));
        change = max(change, nearRisk);
        if (dot(q, ray) <= 0 || (speed > 1 && depthReject > 0.9)) change = 1;
        if (rapid > 0)
        {
            // Project the sampled historical centroid back to this frame.
            // A large residual means the old ray hit another part of the
            // volume, even if it has almost the same apparent opacity.
            float3 back = prevRay * oldRange - _SkyCloudMotion.xyz;
            float along = dot(back, ray);
            float residual = length(back - along * ray) * width / (TWO_PI * max(0.03, range));
            float inconsistent = max(smoothstep(0.4, 2.0, residual),
                smoothstep(0.04, 0.20, abs(along - range) / max(0.08, range)));
            float disocclusion = smoothstep(0.015, 0.16, abs(oldOpacity - opacity));
            if (along <= 0 || oldOpacity < 0.001 || opacity < 0.001) inconsistent = 1;
            float reset = max(max(inconsistent, disocclusion), _SkyCloudEvolution.w);
            // Clamp in radiance/transmittance space. Even a fully opaque
            // interior can change lighting rapidly as it passes a clearing.
            float4 margin = 0.055 * (hi - lo) + float4(0.004 + cur.rgb * 0.013, 0.008);
            history = lerp(history, clamp(history, lo - margin, hi + margin), rapid);
            float next = lerp(fresh ? 0.84 : 0.32 + 0.18 * travel, 1, reset);
            change = max(change, rapid * next);
        }
    }
    float4 result = lerp(history, cur, change);
    // Respond to illumination without dragging the interpolated opacity across a thin edge.
    float3 relit = cur.rgb * ((1 - result.a) / max(opacity, 0.08));
    result.rgb = lerp(result.rgb, relit, min(0.8, 2 * reaction) * smoothstep(0.08, 0.5, opacity));
    float previousDistance = clamp(oldRange + range - expected, 0, 64);
    float newMoment = previousDistance * (1 - history.a);
    float resultMoment = lerp(newMoment, moment, change);
    if (result.a > 0.9997) { result = float4(0, 0, 0, 1); resultMoment = 0; }
    _SkyOutput[id.xy] = min(result, 64000);
    _SkyCloudMomentOutput[id.xy] = min(resultMoment, 64 * (1 - result.a));
}
#endif
