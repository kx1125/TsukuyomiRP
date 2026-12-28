#ifndef TSUKUYOMI_SKY_MEDIUM_INCLUDED
#define TSUKUYOMI_SKY_MEDIUM_INCLUDED
#include "SkyMapping.hlsl"

// Earth-like, distances in km and optical coefficients in km^-1. Camera altitude
// is relative to a local tangent plane. The planet blocks light at negative solar elevations.
static const float TsRadius = 6360.0;
static const float TsTop = 100.0;
static const float3 TsRayleigh = float3(0.005802, 0.013558, 0.033100);
static const float3 TsOzone = float3(0.000650, 0.001881, 0.000085);
static const float3 TsMoonColor = float3(0.47, 0.67, 1.0);

float4 _SkyAir;       // Rayleigh, Mie, ozone, ground albedo
float4 _SkyView;      // viewer altitude, Mie g, multiple scattering, sunset
float4 _SkySun, _SkyMoon, _SkyZenith, _SkyHorizon, _SkyNightTop, _SkyNightEdge;
float4 _SkyCloud, _SkyWind, _SkyCloudTint;
float4 _TsukuyomiAerialParams;
float4 _SkyFarAir; // layer weight, clear foreground km, lowland scale height km, extinction/km
float4 _SkyFarTint;
Texture2D<float3> _TsSkyTransmittance, _TsSkyMultiple, _TsSkyRadiance;
SamplerState sampler_TsSkyTransmittance, sampler_TsSkyMultiple, sampler_TsSkyRadiance;

struct TsMedium
{
    float3 rayleigh;
    float mie;
    float3 extinction;
};

TsMedium TsAirAt(float h)
{
    TsMedium air;
    float aerosol = exp(-max(h, 0) / 1.2) * _SkyAir.y;
    air.rayleigh = TsRayleigh * (_SkyAir.x * exp(-max(h, 0) / 8.0));
    air.mie = 0.003996 * aerosol;
    float ozone = saturate(1.0 - abs(h - 25.0) / 15.0) * _SkyAir.z;
    air.extinction = air.rayleigh + 0.00444 * aerosol + TsOzone * ozone;
    return air;
}

float TsHorizon(float h)
{
    return -sqrt(max(0, h * (2 * TsRadius + h))) / (TsRadius + h);
}

// Stable even for a camera a few metres above ground.
float TsAltitude(float h, float mu, float t)
{
    float a = h * (2 * TsRadius + h) + t * (2 * (TsRadius + h) * mu + t);
    return max(0.0, a / (sqrt(abs(TsRadius * TsRadius + a)) + TsRadius));
}

float TsToSpace(float h, float mu)
{
    float b = (TsRadius + h) * mu;
    return sqrt(max(0.0, b * b + (TsTop - h) * (2 * TsRadius + TsTop + h))) - b;
}

float TsRayLength(float h, float mu)
{
    if (mu >= TsHorizon(h)) return TsToSpace(h, mu);
    float b = -(TsRadius + h) * mu;
    float c = h * (2 * TsRadius + h);
    return c / max(0.0001, b + sqrt(max(b * b - c, 0.0)));
}

float2 TsTransUV(float h, float mu)
{
    float horizon = TsHorizon(h);
    float2 uv = sqrt(saturate(float2((mu - horizon) / (1.0 - horizon), h / TsTop)));
    return (0.5 + uv * float2(255, 63)) / float2(256, 64);
}

float3 TsSolarTransmission(float h, float mu)
{
    if (mu < TsHorizon(h)) return 0;
    return _TsSkyTransmittance.SampleLevel(sampler_TsSkyTransmittance, TsTransUV(h, mu), 0);
}

float3 TsMultiple(float h, float mu)
{
    float2 uv = float2(mu * 0.5 + 0.5, sqrt(saturate(h / TsTop)));
    return _TsSkyMultiple.SampleLevel(sampler_TsSkyMultiple, (0.5 + saturate(uv) * 31) / 32, 0) * _SkyView.z;
}

float3 TsSegment(float3 extinction, float distanceKm, out float3 transmission)
{
    float3 tau = extinction * distanceKm;
    transmission = exp(-tau);
    // For optically thin segments use the Taylor limit of (1-exp(-tau))/sigma.
    float3 exact = (1 - transmission) / max(extinction, 1e-9);
    return lerp(distanceKm * (1 - 0.5 * tau), exact, step(0.0005, tau));
}

float2 TsPhase(float nu)
{
    float common = 3.0 / (16.0 * PI) * (1.0 + nu * nu);
    float g = _SkyView.y;
    float u = max(1 + g * g - 2 * g * nu, 0.0001);
    return float2(common, common * 2 * (1 - g * g) / ((2 + g * g) * u * sqrt(u)));
}

float3 TsLocalLight(TsMedium air, float h, float mu, float2 phase, float visibility)
{
    float3 single = (air.rayleigh * phase.x + air.mie * phase.y) * TsSolarTransmission(h, mu);
    return visibility * single + (air.rayleigh + air.mie) * TsMultiple(h, mu);
}

float3 TsSource(TsMedium air, float h, float3 up, float2 sunPhase, float2 moonPhase, float visibility)
{
    float3 L = 0;
    if (_SkySun.y > -0.36)
        L += _SkySun.w * TsLocalLight(air, h, dot(up, _SkySun.xyz), sunPhase, visibility);
    if (_SkyMoon.y > -0.36)
        L += _SkyMoon.w * TsMoonColor * TsLocalLight(air, h, dot(up, _SkyMoon.xyz), moonPhase, 1);
    return L;
}

float3 TsTint(float y)
{
    return lerp(_SkyHorizon.rgb, _SkyZenith.rgb, smoothstep(0, 0.55, max(y, 0)));
}

float3 TsNight(float y)
{
    return lerp(_SkyNightEdge.rgb, _SkyNightTop.rgb, smoothstep(0, 0.6, max(y, 0))) *
        (1 - smoothstep(-0.22, 0.04, _SkySun.y));
}

float3 TsDuskGlow(float3 dir)
{
    float dusk = exp(-abs(_SkySun.y + 0.055) * 16) * exp(-abs(dir.y) * 6);
    return float3(0.67, 0.112, 0.043) * dusk * _SkyView.w *
        (0.14 + 0.86 * pow(saturate(dot(dir, _SkySun.xyz)), 3.0)) * (_SkySun.w / 20.0);
}

// A moist valley layer and a much thinner elevated shelf. Integrate with the
// existing medium so each ridge removes as well as contributes light.
void TsDistantAir(float t, float h, float3 dir, float3 up, float visibility,
    inout float3 extinction, inout float3 source)
{
    if (_SkyFarAir.x <= 0 || t <= _SkyFarAir.y) return;
    float height = h / _SkyFarAir.z;
    float valley = exp(-height) * smoothstep(_SkyFarAir.y, _SkyFarAir.y + 1.6, t);
    float shelf = 0.23 * exp(-0.24 * height) * smoothstep(_SkyFarAir.y + 1, _SkyFarAir.y + 7, t);
    float amount = _SkyFarAir.x * _SkyFarAir.w * lerp(0.58, 1.5, saturate(_SkyAir.y * 0.42));
    float3 sigma = amount * (valley + shelf * float3(0.76, 0.93, 1.2));
    float day = smoothstep(-0.17, 0.22, _SkySun.y);
    float3 fill = lerp(float3(0.009, 0.016, 0.034), float3(0.14, 0.235, 0.385) * (_SkySun.w / 20), day);
    float mu = saturate(dot(dir, _SkySun.xyz));
    float3 key = TsSolarTransmission(h, dot(up, _SkySun.xyz)) * _SkySun.w;
    float3 lit = fill * _SkyFarTint.rgb + key * (0.011 + 0.052 * pow(mu, 14)) * visibility;
    lit += TsMoonColor * _SkyMoon.w * smoothstep(0, 0.15, _SkyMoon.y) * 0.045;
    extinction += sigma;
    source += sigma * lit;
}

float3 TsSkyColor(float3 scatter, float3 dir)
{
    return (scatter + TsDuskGlow(dir)) * TsTint(dir.y) * lerp(0.52, 1.0, _SkyWind.w) + TsNight(dir.y);
}

#endif
