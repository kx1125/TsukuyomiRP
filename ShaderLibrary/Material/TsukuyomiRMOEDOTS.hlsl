#ifndef TSUKUYOMI_RMOE_DOTS_INCLUDED
#define TSUKUYOMI_RMOE_DOTS_INCLUDED

// Each material declares its own metadata layout first. Only cache the
// shared fields here, before defining their material-property aliases.
static float4 unity_DOTS_Sampled_BaseColor;
static float4 unity_DOTS_Sampled_EmissionColor;
static float unity_DOTS_Sampled_Cutoff;
static float unity_DOTS_Sampled_Roughness;
static float unity_DOTS_Sampled_Metallic;
static float unity_DOTS_Sampled_BumpScale;
static float unity_DOTS_Sampled_OcclusionStrength;
static float unity_DOTS_Sampled_ClearCoatMask;
static float unity_DOTS_Sampled_ClearCoatSmoothness;
static float unity_DOTS_Sampled_IndirectSpecularFGDStrength;
static float unity_DOTS_Sampled_IndirectDiffuseIntensity;
static float unity_DOTS_Sampled_IndirectSpecularIntensity;
static float unity_DOTS_Sampled_HorizonOcclusionPower;
static float unity_DOTS_Sampled_Fsr3ReactiveScale;
static float unity_DOTS_Sampled_Fsr3CompositionScale;

void TsukuyomiCacheRMOESurface()
{
    unity_DOTS_Sampled_BaseColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor);
    unity_DOTS_Sampled_EmissionColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _EmissionColor);
    unity_DOTS_Sampled_Cutoff = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Cutoff);
    unity_DOTS_Sampled_Roughness = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Roughness);
    unity_DOTS_Sampled_Metallic = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Metallic);
    unity_DOTS_Sampled_BumpScale = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _BumpScale);
    unity_DOTS_Sampled_OcclusionStrength = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _OcclusionStrength);
    unity_DOTS_Sampled_ClearCoatMask = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _ClearCoatMask);
    unity_DOTS_Sampled_ClearCoatSmoothness = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _ClearCoatSmoothness);
}

void TsukuyomiCacheRMOELighting()
{
    unity_DOTS_Sampled_IndirectSpecularFGDStrength = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _IndirectSpecularFGDStrength);
    unity_DOTS_Sampled_IndirectDiffuseIntensity = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _IndirectDiffuseIntensity);
    unity_DOTS_Sampled_IndirectSpecularIntensity = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _IndirectSpecularIntensity);
    unity_DOTS_Sampled_HorizonOcclusionPower = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _HorizonOcclusionPower);
    unity_DOTS_Sampled_Fsr3ReactiveScale = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Fsr3ReactiveScale);
    unity_DOTS_Sampled_Fsr3CompositionScale = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Fsr3CompositionScale);
}

#define _BaseColor unity_DOTS_Sampled_BaseColor
#define _EmissionColor unity_DOTS_Sampled_EmissionColor
#define _Cutoff unity_DOTS_Sampled_Cutoff
#define _Roughness unity_DOTS_Sampled_Roughness
#define _Metallic unity_DOTS_Sampled_Metallic
#define _BumpScale unity_DOTS_Sampled_BumpScale
#define _OcclusionStrength unity_DOTS_Sampled_OcclusionStrength
#define _ClearCoatMask unity_DOTS_Sampled_ClearCoatMask
#define _ClearCoatSmoothness unity_DOTS_Sampled_ClearCoatSmoothness
#define _IndirectSpecularFGDStrength unity_DOTS_Sampled_IndirectSpecularFGDStrength
#define _IndirectDiffuseIntensity unity_DOTS_Sampled_IndirectDiffuseIntensity
#define _IndirectSpecularIntensity unity_DOTS_Sampled_IndirectSpecularIntensity
#define _HorizonOcclusionPower unity_DOTS_Sampled_HorizonOcclusionPower
#define _Fsr3ReactiveScale unity_DOTS_Sampled_Fsr3ReactiveScale
#define _Fsr3CompositionScale unity_DOTS_Sampled_Fsr3CompositionScale

#endif
