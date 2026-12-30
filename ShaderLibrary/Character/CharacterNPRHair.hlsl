#ifndef TSUKUYOMI_CHARACTER_NPR_HAIR_INCLUDED
#define TSUKUYOMI_CHARACTER_NPR_HAIR_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRHairModel.hlsl"

struct NPRLightingContext
{
    TsukuyomiHairSurface hair;
};

float3 NPRHairLighting(NPRSurface s, float4 tangentWS, float4 packed, Light key, out NPRLightingContext context)
{
    TsukuyomiHairSurface hair;
    hair.normalWS = s.normal;
    hair.specNormalWS = s.glossNormal;
    hair.viewWS = s.eye;
    hair.tangentWS = tangentWS;
    hair.uv = s.uv;
    hair.control = packed;
    hair.objectTransmission = s.objectTransmission;
    hair.albedo = Chroma(s.base, _StrandChroma);
    hair.shadowAlbedo = NPRShadowAlbedo(hair.albedo);
    hair.diffuseShape = _DiffuseShape;
    // Stroke perturbs the two axes. The independent line texture modulates diffuse light only.
    float stroke = NPRStroke(s.uv);
    hair.shifts = float2(_LobeShift, _SecondShift) + (stroke * 2 - 1) * _StrokeStrength;
    // The existing inspector specifies powers of sin^2. The shared kernel uses powers of sin.
    hair.powers = float2(2 * _LobePower, floor(2 * _SecondPower));
    hair.primary = _SpecColor.rgb * _Specular * _HairPeakScale;
    hair.secondary = _SecondColor.rgb * _SecondGain;
    float2 lineUV = TRANSFORM_TEX(s.uv, _LineMap);
    hair.lineMask = 1 - SAMPLE_TEXTURE2D(_LineMap, sampler_LinearRepeat, lineUV).r;
    context.hair = hair;
    float occlusion = lerp(1, packed.b, _Occlusion);
    float3 ambient = _Fill.rgb + NPRIndirect(s.normal) * _Ambient * occlusion;
    return hair.albedo * ambient + TsukuyomiHairDirect(hair, NPRModelLight(key, _SunGain), true);
}

float3 NPRAdditionalLight(NPRSurface s, NPRLightingContext context, Light light)
{
    return TsukuyomiHairDirect(context.hair, NPRModelLight(light, _Additional), false);
}

#endif
