#ifndef TSUKUYOMI_CHARACTER_NPR_FACE_MODEL_INCLUDED
#define TSUKUYOMI_CHARACTER_NPR_FACE_MODEL_INCLUDED

// Equation references below are characternpr_skin/Sub0_Pass0_Fragment_b131.hlsl.
static const float TSUKUYOMI_FACE_EPSILON = 6.103515625e-05;

float3 TsukuyomiFaceNormalize(float3 value, float3 fallback)
{
    float lengthSquared = dot(value, value);
    return lengthSquared > 1e-8 && isfinite(lengthSquared) && all(isfinite(value))
        ? value * rsqrt(lengthSquared) : fallback;
}

float3 TsukuyomiFaceFlatten(float3 value)
{
    float3 flat = float3(value.x, TSUKUYOMI_FACE_EPSILON, value.z);
    return TsukuyomiFaceNormalize(flat, float3(0, 1, 0));
}

struct TsukuyomiFaceSurface
{
    float3 albedo;
    float3 shadowAlbedo;
    float3 objectTransmission;
    float4 mask;
    float alphaMask;
};

struct TsukuyomiFaceFrame
{
    float3x3 headToWorld;
    float3 giNormalWS;
    float3 cameraForwardWS;
    float viewAlignment;
};

TsukuyomiFaceFrame TsukuyomiFaceMakeFrame(float3x3 headToWorld, float3 origin, float3 positionWS, float3 normalWS,
    float4 mask, float3 cameraForwardWS)
{
    TsukuyomiFaceFrame frame;
    frame.headToWorld = headToWorld;
    float3 radialNormalWS = TsukuyomiFaceFlatten(positionWS - origin);
    // L435-L458: this flattened normal is for GI, not the specular NDF.
    frame.giNormalWS = TsukuyomiFaceNormalize(lerp(radialNormalWS,
        TsukuyomiFaceFlatten(normalWS), mask.g), normalWS);
    frame.cameraForwardWS = TsukuyomiFaceNormalize(cameraForwardWS, float3(0, 0, 1));
    float3 cameraLocal = mul(frame.cameraForwardWS, frame.headToWorld);
    frame.viewAlignment = TsukuyomiFaceNormalize(float3(cameraLocal.x, 0, cameraLocal.z),
        float3(0, 0, 1)).z;
    return frame;
}

float3 TsukuyomiFaceSkinTint(TsukuyomiFaceSurface surface, TsukuyomiFaceFrame frame,
    float3 normalWS, float3 viewDirectionWS)
{
    // L611-L614: G controls front-view gating; B selects the two rim scales.
    float rimMask = surface.mask.r * lerp(saturate(frame.viewAlignment + 0.5), 1.0, surface.mask.g);
    float strength = lerp(_FaceRimOffScale, _SkinRimOffScale, surface.mask.b);
    float weight = saturate((1.0 - saturate(saturate(dot(normalWS, viewDirectionWS)) * 0.85 + 0.15))
        * rimMask * strength);
    return surface.albedo * lerp(1.0.xxx, _SDFRimColor.rgb, weight);
}

float TsukuyomiFaceSdfCurve(float value, float center)
{
    // L747-L751. Preserve abs/ceil and the bounded threshold interval.
    float range = clamp(0.5 - center, 0.001, 0.999);
    float t = smoothstep(max(2.0 * range - 1.0, 0.0), min(2.0 * range, 1.0), value);
    return lerp(-1.0, 1.0, abs(-t - center * ceil(center)));
}

struct TsukuyomiFaceSdf
{
    float4 lightmap;
    float3 normalWS;
    float coordinate;
};

TsukuyomiFaceSdf TsukuyomiFaceEvaluateSdf(float2 uv, float3 lightDirectionWS,
    float3 normalWS, TsukuyomiFaceSurface surface, TsukuyomiFaceFrame frame)
{
    TsukuyomiFaceSdf sdf;
    sdf.lightmap = 0.0.xxxx;
    sdf.normalWS = normalWS;
    sdf.coordinate = clamp(dot(normalWS, lightDirectionWS) + _DiffuseOffset, -1.0, 1.0);
    if (_FaceWeight <= 0) return sdf;
    // L732-L751: head-local light selects the UV mirror and the B-channel normal.
    float3 lightLocal = TsukuyomiFaceFlatten(mul(lightDirectionWS, frame.headToWorld));
    float right = float(lightLocal.x > 0.0);
    float2 sdfUV = float2(lerp(1.0 - uv.x, uv.x, right), uv.y);
    sdf.lightmap = TsukuyomiFaceReadSdf(sdfUV);
    float x = lerp(1.0 - sdf.lightmap.b * 2.0, sdf.lightmap.b * 2.0 - 1.0, right);
    float3 sdfNormalWS = mul(frame.headToWorld,
        normalize(float3(x, TSUKUYOMI_FACE_EPSILON, 1.0 - abs(x))));
    sdf.normalWS = TsukuyomiFaceNormalize(lerp(sdfNormalWS, normalWS, surface.mask.g), normalWS);
    float viewCorrection = saturate(-dot(TsukuyomiFaceFlatten(lightDirectionWS).xz,
        TsukuyomiFaceNormalize(float3(frame.cameraForwardWS.x, 0, frame.cameraForwardWS.z), float3(0, 0, 1)).xz));
    // Reference captures use no global light override.
    float center = lerp(lightLocal.z, -lightLocal.z * (lightLocal.z * 0.5 - 1.0) + 0.5,
        viewCorrection * saturate(-lightLocal.z)) * 0.5;
    sdf.coordinate = lerp(TsukuyomiFaceSdfCurve(dot(sdf.lightmap.rg, 0.5.xx), center),
        sdf.coordinate, surface.mask.g);
    return sdf;
}

float3 TsukuyomiFaceSpecularF0(TsukuyomiFaceSurface surface, float3 skinTint)
{
    // L614, L710-L715: the G mask gates dielectric specular, not metallic F0.
    return lerp((0.04 * _Specular * surface.mask.g).xxx, skinTint, _Metallic);
}

float TsukuyomiFaceSpecularShape(float3 normalWS, float3 viewDirectionWS, float3 halfDirectionWS)
{
    // L713-L715, L774-L790: perceptual roughness^2 floor, GGX-like NDF,
    // visibility, epsilon subtraction, and the source's upper bound of 20.
    float roughness = max((1.0 - _Smoothness) * (1.0 - _Smoothness), 0.0078125);
    float roughness2 = roughness * roughness;
    float nh = dot(normalWS, halfDirectionWS);
    float nv = saturate(dot(normalWS, viewDirectionWS));
    float d = (nh * roughness2 - nh) * nh + 1.0;
    float denominator = d * d;
    float ndf = roughness2 != denominator ? roughness2 / max(denominator, 1e-12) : 1.0;
    return clamp(ndf * (0.5 / (2.0 * nv + roughness + 0.0001)) - TSUKUYOMI_FACE_EPSILON, 0.0, 20.0);
}

struct TsukuyomiFaceMainResponse
{
    float3 color;
    float3 diffuseAlbedo;
    float3 specularF0;
    float3 highlight;
    float3 highlightWeight;
    TsukuyomiFaceSdf sdf;
};

TsukuyomiFaceMainResponse TsukuyomiFaceMainLight(TsukuyomiFaceSurface surface,
    TsukuyomiFaceFrame frame, float2 uv, float3 normalWS, float3 viewDirectionWS, Light light)
{
    TsukuyomiFaceMainResponse result;
    result.sdf = TsukuyomiFaceEvaluateSdf(uv, light.direction, normalWS, surface, frame);
    float3 skinTint = TsukuyomiFaceSkinTint(surface, frame, normalWS, viewDirectionWS);
    float diffuseWeight = NPRFaceDiffuseWeight();
    result.diffuseAlbedo = skinTint * diffuseWeight;
    float3 shadowAlbedo = surface.shadowAlbedo * diffuseWeight;
    float4 ramp = TsukuyomiFaceSampleRamp(result.sdf.coordinate);
    float shadow = saturate(light.shadowAttenuation);
    // L758-L769. The head mask gates the character shadow before ramp composition.
    // The standalone adapter supplies white when there is no separate object shadow.
    float receive = max(surface.mask.g, surface.mask.b * smoothstep(0.75, 0.25, frame.viewAlignment));
    float3 characterShadow = lerp(1.0.xxx, shadow * surface.objectTransmission, receive);
    float3 lit = min(surface.alphaMask, min(characterShadow, ramp.a));
    float3 alphaShadow = surface.alphaMask * characterShadow;
    float3 darkAlbedo = NPRLinearSaturation(shadowAlbedo * 0.65, 1.2);
    float3 albedo = lerp(lerp(darkAlbedo, shadowAlbedo,
        saturate(surface.alphaMask * (1.0 - surface.mask.g + characterShadow * surface.mask.g) + ramp.a)),
        result.diffuseAlbedo, lit);
    float chroma = max(max(ramp.r, ramp.g), ramp.b) - min(min(ramp.r, ramp.g), ramp.b);
    float3 rampAlbedo = albedo * lerp(1.0.xxx, ramp.rgb, chroma);
    rampAlbedo *= clamp(NPRLinearLuminance(albedo) / max(NPRLinearLuminance(rampAlbedo), 0.001), 0.0, 1.5);
    albedo = lerp(lerp(shadowAlbedo, NPRLinearSaturation(result.diffuseAlbedo, 1.2), alphaShadow),
        rampAlbedo, shadow);

    // URP adapter: Light.color includes intensity, distance attenuation is separate.
    float3 radiance = light.color * light.distanceAttenuation;
    result.highlightWeight = lerp(alphaShadow, lit, shadow) * 0.5 + 0.5;
    float3 fakeSun = float3(frame.cameraForwardWS.x, lerp(0.5, light.direction.y, shadow), frame.cameraForwardWS.z);
    float3 halfDirection = TsukuyomiFaceNormalize(
        light.direction * shadow + TsukuyomiFaceNormalize(fakeSun, frame.cameraForwardWS) * 2.0
        + viewDirectionWS * (2.0 + shadow), viewDirectionWS);
    result.specularF0 = TsukuyomiFaceSpecularF0(surface, skinTint);
    float3 specular = result.specularF0
        * TsukuyomiFaceSpecularShape(normalWS, viewDirectionWS, halfDirection) * result.highlightWeight;
    result.color = (albedo + specular) * radiance;
    result.highlight = TsukuyomiFaceSampleHighlight(uv, mul(viewDirectionWS, frame.headToWorld).xy);
    return result;
}

float3 TsukuyomiFaceAdditionalLight(TsukuyomiFaceSurface surface, TsukuyomiFaceMainResponse main,
    float3 normalWS, float3 viewDirectionWS, Light light)
{
    // b131 L1100-L1153: ordinary HGRP punctual type 1. Custom bias, shadow-color
    // scale and specular scale map to neutral 0/1/1; special light types omitted.
    float noL = dot(main.sdf.normalWS, light.direction);
    float diffuse = max(smoothstep(0.0, -0.2, main.sdf.lightmap.a),
        smoothstep(0.0, lerp(0.1, 1.0, surface.mask.g), clamp(noL, -1.0, 1.0)));
    float3 shadowAlbedo = surface.shadowAlbedo * NPRFaceDiffuseWeight();
    float3 albedo = lerp(shadowAlbedo, main.diffuseAlbedo, diffuse);
    float3 halfDirection = TsukuyomiFaceNormalize(light.direction + viewDirectionWS, normalWS);
    float3 specular = main.specularF0 * TsukuyomiFaceSpecularShape(normalWS, viewDirectionWS, halfDirection) * diffuse;
    return (albedo + specular) * light.color * light.distanceAttenuation * light.shadowAttenuation;
}

float3 TsukuyomiFaceCompose(TsukuyomiFaceSurface surface, TsukuyomiFaceMainResponse main,
    float3 bakedGI, float3 mainRadiance)
{
    // NPRFragment handles additional lights and emission for every model.
    float3 gi = max(bakedGI, 0.0.xxx);
    return main.color + main.diffuseAlbedo * gi * surface.alphaMask
        + main.highlight * (mainRadiance + gi) * main.highlightWeight;
}

#endif
