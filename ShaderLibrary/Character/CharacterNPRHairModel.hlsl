#ifndef TSUKUYOMI_CHARACTER_NPR_HAIR_MODEL_INCLUDED
#define TSUKUYOMI_CHARACTER_NPR_HAIR_MODEL_INCLUDED

float NPRStrandSine(float3 tangent, float3 halfVector)
{
    float d = dot(tangent, halfVector);
    return max(sqrt(saturate(1.0 - d * d)), 1.0e-4);
}

// R chooses the strand axis, G weights the primary lobe and lines,
// B carries occlusion and A masks the secondary lobe.
struct TsukuyomiHairSurface
{
    float3 normalWS, specNormalWS, viewWS;
    float4 tangentWS;
    float2 uv;
    half4 control;
    half3 albedo, shadowAlbedo, objectTransmission;
    float2 shifts, powers;
    float diffuseShape;
    half3 primary, secondary;
    half lineMask;
};

float3 TsukuyomiHairAxis(float3 specNormalWS, float4 tangentWS, float tangentWeight)
{
    float3 reference = TransformObjectToWorldDir(float3(_AnisotropyDirX, 1.0, 0.0), true);
    float3 strandReference = lerp(cross(specNormalWS, reference), SafeNormalize(tangentWS.xyz), tangentWeight);
    float3 axis = cross(specNormalWS, strandReference) * lerp(1.0, tangentWS.w, tangentWeight);
    if (dot(axis, axis) < 1.0e-8)
    {
        float3 fallback = abs(specNormalWS.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0);
        axis = cross(specNormalWS, fallback);
    }
    return SafeNormalize(axis);
}

half3 TsukuyomiHairDirect(TsukuyomiHairSurface s, Light light, bool mainLight)
{
    float3 strandAxisWS = TsukuyomiHairAxis(s.specNormalWS, s.tangentWS, s.control.r);
    float3 viewDirWS = SafeNormalize(s.viewWS);
    float3 halfVector = SafeNormalize(light.direction + viewDirWS);
    half3 radiance = light.color * light.distanceAttenuation;
    half3 shadowFactor = saturate(light.shadowAttenuation * s.control.b);
    if (mainLight) shadowFactor *= s.objectTransmission;
    float nl = dot(s.normalWS, light.direction);
    half4 ramp = NPRModelRamp(saturate(nl * 0.5 + 0.5 + _DiffuseOffset));
    half3 diffuse = lerp(s.shadowAlbedo, s.albedo * ramp.rgb, saturate(shadowFactor * ramp.a));
    diffuse *= radiance * lerp(1.0h, saturate(nl), s.diffuseShape);

    float3 specNormalOS = TransformWorldToObjectDir(s.specNormalWS, true);
    float3 viewDirOS = TransformWorldToObjectDir(s.viewWS, true);
    float anisotropyEdgeFade = pow(
        saturate(dot(specNormalOS.xz, viewDirOS.xz) * rsqrt(max(1e-10, dot(specNormalOS.xz, specNormalOS.xz) * dot(viewDirOS.xz, viewDirOS.xz)))),
        _AnisotropyEdgeFade);

    float3 shiftedT1 = SafeNormalize(strandAxisWS + s.specNormalWS * s.shifts.x);
    float3 shiftedT2 = SafeNormalize(strandAxisWS + s.specNormalWS * s.shifts.y);
    float lobe1 = pow(NPRStrandSine(shiftedT1, halfVector), max(s.powers.x, 1.0));
    float lobe2 = pow(NPRStrandSine(shiftedT2, halfVector), max(s.powers.y, 1.0));
    float2 specUV = float2(saturate(lobe1 * s.control.g),
        step(0.0, dot(shiftedT1, halfVector)) * anisotropyEdgeFade * anisotropyEdgeFade);
    half3 primary = lobe1 * (half3)NPRSpecRamp(specUV) * anisotropyEdgeFade;
    // Weight the primary peak before it suppresses secondary highlights and lines.
    half3 coverage = primary * s.control.g;
    half primaryMask = saturate(max(max(coverage.r, coverage.g), coverage.b));
    half3 secondary = lobe2 * anisotropyEdgeFade * s.secondary * s.control.a;
    half3 specular = primary * s.primary * s.control.g + lerp(secondary, 0.0h.xxx, primaryMask);
    specular *= shadowFactor * radiance;

    if (mainLight && _LineIntensity > 0.0h)
    {
        float3 lineTangent = SafeNormalize(strandAxisWS + s.specNormalWS * (2.0 * _LineValue - 1.0));
        float lineSine = NPRStrandSine(lineTangent, halfVector);
        float lineExponent = floor(200.0 * max(1.0 - _LineRange, 0.0));
        float lineLobe = saturate(pow(lineSine, lineExponent));
        float stripes = ceil(saturate(frac(s.uv.x * _LineAmount) - 0.5));
        float lineMask = lerp(stripes, s.lineMask, _UseLineMap);
        float lineFactor = lerp(1.0 - _LineIntensity, 1.0, lineMask);
        lineFactor = lerp(lineFactor, 1.0, primaryMask);
        lineFactor = lerp(1.0, lineFactor, lineLobe);
        lineFactor = lerp(1.0, lineFactor, s.control.g);
        diffuse *= lineFactor;
        half luminance = dot(diffuse, half3(0.2126729h, 0.7151522h, 0.0721750h));
        diffuse = lerp(luminance.xxx, diffuse, lerp(_LineSaturation, 1.0h, lineFactor));
    }
    return diffuse + specular;
}

#endif
