#ifndef CHARACTER_HAIR_INPUT_INCLUDED
#define CHARACTER_HAIR_INPUT_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSurfaceInput.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
float4 _StrokeMap_ST;
float4 _LineMap_ST;
half4 _BaseColor;
half4 _HairBaseTintColor;
half4 _HairAddTintColor;
half4 _EmissionColor;
half _EmissionBrightness;
half _BumpScale;
half _SpecBumpScale;
half _OcclusionStrength;

half _DiffuseOffset;
half _ShadowColorBrightness;
half _ShadowColorSaturation;
half _SpecularScale;
half _AnisotropyValue;
half _AnisotropyDirX;
half _AnisotropyIntensity;
half _AnisotropyEdgeFade;
half _AnisotropyValue2;
half _AnisotropyRange2;
half4 _AnisotropyColor2;
half _StrokeScale;
half _LineAmount;
half _LineValue;
half _LineRange;
half _LineIntensity;
half _LineSaturation;
half _UseLineMap;
half _Cutoff;
half _Fsr3ReactiveScale;
half _Fsr3CompositionScale;

UNITY_TEXTURE_STREAMING_DEBUG_VARS;
CBUFFER_END

TEXTURE2D(_StrokeMap);
SAMPLER(sampler_StrokeMap);
TEXTURE2D(_LineMap);
SAMPLER(sampler_LineMap);
TEXTURE2D(_SplitNormalMap);
SAMPLER(sampler_SplitNormalMap);
TEXTURE2D(_MetallicGlossMap);
SAMPLER(sampler_MetallicGlossMap);
TEXTURE2D(_DiffuseRampMap);
SAMPLER(sampler_DiffuseRampMap);
TEXTURE2D(_SpecRampMap);
SAMPLER(sampler_SpecRampMap);

half3 CharacterHairAlbedo(half4 baseSample)
{
    half4 tinted = baseSample * _BaseColor;
    return tinted.rgb * lerp(_HairAddTintColor.rgb, _HairBaseTintColor.rgb, tinted.a);
}

half3 CharacterHairEmission(float2 uv)
{
    return SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb * _EmissionColor.rgb * _EmissionBrightness;
}

float3 CharacterHairNormal(float2 packed, float strength)
{
    float2 xy = packed * 2.0 - 1.0;
    float3 normal = float3(xy * strength, sqrt(saturate(1.0 - dot(xy, xy))));
    return dot(normal, normal) > 1e-8 ? normal : float3(0, 0, 1);
}

struct CharacterHairSurfaceData
{
    SurfaceData surface;
    half4 metallicGloss;
    float3 specNormalTS;
    half strokeOffset;
    half lineMapMask;
};

struct CharacterHairInputData
{
    InputData inputData;
    float3 specNormalWS;
};

void InitializeCharacterHairSurfaceData(float2 uv, out CharacterHairSurfaceData outData)
{
    half4 albedoAlpha = SampleBaseMap(uv);
    half4 metallicGloss = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uv);
    half stroke = SAMPLE_TEXTURE2D(
        _StrokeMap,
        sampler_StrokeMap,
        uv * _StrokeMap_ST.xy + _StrokeMap_ST.zw).r;
    half lineSample = 0.0h;
    UNITY_BRANCH
    if (_UseLineMap > 0.0h && _LineIntensity > 0.0h)
        lineSample = SAMPLE_TEXTURE2D(_LineMap, sampler_LineMap, uv * _LineMap_ST.xy + _LineMap_ST.zw).r;

    float4 splitNormal = SAMPLE_TEXTURE2D(_SplitNormalMap, sampler_SplitNormalMap, uv);
    outData.specNormalTS = CharacterHairNormal(splitNormal.zw, _SpecBumpScale);
    outData.metallicGloss = metallicGloss;
    outData.strokeOffset = (stroke * 2.0h - 1.0h) * _StrokeScale;
    outData.lineMapMask = 1.0h - lineSample;
    outData.surface = (SurfaceData)0;
    outData.surface.alpha = albedoAlpha.a * _BaseColor.a;
    outData.surface.albedo = CharacterHairAlbedo(albedoAlpha);
    outData.surface.metallic = saturate(metallicGloss.r);
    outData.surface.specular = half3(0.0h, 0.0h, 0.0h);
    outData.surface.smoothness = saturate(metallicGloss.a);
    outData.surface.normalTS = CharacterHairNormal(splitNormal.xy, _BumpScale);
    outData.surface.occlusion = lerp(1.0h, metallicGloss.b, _OcclusionStrength);
    outData.surface.emission = CharacterHairEmission(uv);
    outData.surface.clearCoatMask = 0.0h;
    outData.surface.clearCoatSmoothness = 0.0h;
}

#endif
