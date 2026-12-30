#ifndef CHARACTER_NPR_SURFACE_INCLUDED
#define CHARACTER_NPR_SURFACE_INCLUDED

// Serialized CharacterShadingModel values, also used by keyword-free passes.
#define NPR_MODEL_FACE 1
#define NPR_MODEL_HAIR 2

float NPRChannel(float4 value, float channel)
{
    return value[clamp((int)round(channel), 0, 3)];
}

float4 NPRBase(float2 uv)
{
    return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
}

float NPRAlpha(float4 value)
{
    return saturate(NPRChannel(value, _OpacityChannel) * _BaseColor.a * _Opacity);
}

// Both forward and auxiliary passes clip the original UV, before eye parallax.
float4 NPRClippedBase(float2 uv)
{
    float4 tex = NPRBase(uv);
    if (_Surface == NPR_CUTOUT) clip(NPRAlpha(tex) - _Cutoff);
    return tex;
}

void NPRSolidCoverage(float2 uv)
{
    if (_Surface >= NPR_ALPHA) discard;
    NPRClippedBase(uv);
}

float3 NPRAlbedo(float4 tex)
{
    float3 albedo = _BaseColor.rgb * lerp(tex.rgb, 1.0.xxx, _TintOnly);
    if (_ShadingModel == NPR_MODEL_HAIR)
        albedo *= lerp(_HairAddTintColor.rgb, _HairBaseTintColor.rgb, tex.a * _BaseColor.a);
    return albedo;
}

float NPRFaceDiffuseWeight()
{
    return 0.96 * (1.0 - _Metallic);
}

// Shared by the face model and the Meta pass.
float3 NPRFaceAlbedo(float3 albedo, float2 uv)
{
    if (_EmotionBlend <= 0) return albedo;
    float index = clamp(round(_EmotionIndex), 0.0, 3.0);
    float2 tile = float2(fmod(index, 2.0), floor(index * 0.5)) * 0.5;
    // Keep bilinear taps inside the selected expression, including the outer
    // edge of the face UV island. The atlas can be non-square.
    float2 inset = min(0.25.xx, 0.5 * abs(_EmotionMap_TexelSize.xy));
    float2 tileUV = clamp(uv * 0.5, inset, 0.5 - inset);
    float4 emotion = SAMPLE_TEXTURE2D_LOD(_EmotionMap, sampler_LinearRepeat, tile + tileUV, 0);
    return lerp(albedo, emotion.rgb, emotion.a * _EmotionBlend);
}

float4 NPRControl(float2 uv)
{
    return SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, uv);
}

float3 NPREmission(float2 uv, float4 packed)
{
    float3 emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_BaseMap, uv).rgb;
    return _EmissionColor.rgb * _EmissionPower *
        lerp(emission, NPRChannel(packed, _EmissionChannel).xxx, _UsePackedEmission);
}

#endif
