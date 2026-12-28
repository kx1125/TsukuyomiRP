#ifndef TSUKUYOMI_CELESTIAL_INCLUDED
#define TSUKUYOMI_CELESTIAL_INCLUDED
float4 _SkySunArt;   // style, apparent horizon scale, halo, unused
float4 _SkyMoonArt;  // apparent scale, halo, phase orientation cos/sin
float4 _SkySunTint, _SkyMoonTint;

float TsLunarBasin(float2 p, float2 center, float radius, float aa)
{
    float2 v = p - center;
    float d = length(v) / radius;
    float softness = max(0.10, aa / radius);
    float wall = 1 - smoothstep(0, softness, abs(d - 0.92));
    float floorMask = 1 - smoothstep(0.64, 0.99, d);
    float slope = dot(v, float2(-0.55, 0.83)) / radius;
    return (wall * (0.23 + 0.14 * slope) - floorMask * 0.19) * saturate(radius / max(aa, 0.001));
}

float3 TsLunarFace(float3 dir, float radius, float aa)
{
    float3 axis = abs(_SkyMoon.y) < 0.999 ? float3(0, 1, 0) : float3(0, 0, 1);
    float3 right = normalize(cross(axis, _SkyMoon.xyz));
    float3 up = cross(_SkyMoon.xyz, right);
    float2 p = float2(dot(dir, right), dot(dir, up)) / radius;
    float3 n = float3(p, sqrt(saturate(1 - dot(p, p))));
    float3 side = float3(_SkyMoonArt.zw * _SkyLunar.x, _SkyLunar.z);
    float incidence = dot(n, side);
    float phase = smoothstep(-aa, aa, incidence);
    float2 uv = p * (1.4 - 0.4 * n.z);
    float mare = 0.55 * LunarNoise(uv * 3.1 + 2.1) + 0.29 * LunarNoise(uv * 6.9) +
        0.16 * LunarNoise(uv * 15.1 + 7.9);
    float terrain = lerp(0.39, 1.0, smoothstep(0.36, 0.62, mare));
    terrain += TsLunarBasin(p, float2(-0.34, 0.25), 0.21, aa);
    terrain += TsLunarBasin(p, float2(0.27, -0.41), 0.16, aa);
    terrain += TsLunarBasin(p, float2(0.49, 0.37), 0.11, aa);
    terrain += TsLunarBasin(p, float2(-0.51, -0.32), 0.085, aa);
    float lit = saturate(terrain) * (2.6 + 3.7 * sqrt(saturate(incidence))) * (0.84 + 0.16 * n.z);
    float rim = pow(1 - n.z, 2) * 0.62;
    float3 earthshine = float3(0.037, 0.061, 0.105) * (0.45 + terrain) * smoothstep(-1, -0.94, _SkyLunar.z);
    return _SkyMoonTint.rgb * lerp(earthshine, lit + rim, phase) * _SkyLunar.w;
}

// The directional lights retain their power and direction. Expand the apparent
// solid angle only for sky/planar rays, before either is occluded by clouds.
float3 TsCelestial(float3 dir, float sunDistance, float moonDistance, float night, out float moonMask)
{
    float style = _SkySunArt.x;
    float low = 1 - smoothstep(0, 0.46, abs(_SkySun.y));
    float rs = max(0.0001, _SkyDiscs.x * lerp(1, lerp(1.16, _SkySunArt.y, low), style));
    float rm = max(0.0001, _SkyDiscs.y * lerp(1, _SkyMoonArt.x, style));
    float h = (dir.y - _SkySun.y) * low * style;
    float radial = sqrt(sunDistance * sunDistance + 0.32 * h * h);
    float sunMask = Disc(radial, rs);
    moonMask = Disc(moonDistance, rm);
    float aa = max(fwidth(moonDistance) * 0.72 / rm, 0.01);
    float3 solar = _SkySunlight.rgb * sunMask * _SkySun.w * 2.1;
    float3 face = 0;
    UNITY_BRANCH if (moonMask > 0 && _SkyMoon.w > 0)
    {
        if (style < 1) face = MoonDisc(dir) * _SkyLunar.w;
        if (style > 0) face = lerp(face, TsLunarFace(dir, rm, aa), style);
    }
    float3 lunar = _SkyMoonlight.rgb * (face * moonMask + 0.24 * exp(-moonDistance * 15) * night * _SkyMoon.w);
    if (style > 0)
    {
        float r = radial / rs;
        float limb = sqrt(saturate(1 - r * r));
        float elevation = saturate(0.5 + 0.5 * (dir.y - _SkySun.y) / rs);
        float3 tint = lerp(_SkySunTint.rgb, 1, saturate(0.24 + 0.5 * elevation + 0.22 * limb));
        float3 disc = sunMask * tint * (0.38 + 1.12 * limb) * (0.48 + 0.65 * elevation);
        float d = max(0, sunDistance - rs);
        float3 glow = lerp(_SkySunTint.rgb, 1, 0.34) * (0.12 * exp(-d * 75) + 0.018 * exp(-d * 13));
        float3 colored = _SkySunlight.rgb * _SkySun.w * (disc + glow * _SkySunArt.z * (0.54 + low));
        solar = lerp(solar, colored, style);
        float outer = max(0, moonDistance - rm);
        float corona = (0.36 * exp(-outer * 53) + 0.135 * exp(-outer * 9)) * night;
        float3 halo = _SkyMoonTint.rgb * _SkyMoon.w * corona * _SkyMoonArt.y * (1 - 0.8 * moonMask);
        lunar = lerp(lunar, _SkyMoonlight.rgb * (face * moonMask + halo), style);
    }
    return solar + lunar;
}
#endif
