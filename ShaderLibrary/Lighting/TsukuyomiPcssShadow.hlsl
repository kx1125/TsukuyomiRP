#ifndef TSUKUYOMI_PCSS_SHADOW_INCLUDED
#define TSUKUYOMI_PCSS_SHADOW_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"

#if defined(_MAIN_LIGHT_SHADOWS_SCREEN) && defined(MAIN_LIGHT_CALCULATE_SHADOWS) && !defined(_SURFACE_TYPE_TRANSPARENT)
#define TSUKUYOMI_PCSS_SCREEN_SHADOWS 1

TEXTURE2D(_TsukuyomiPcssShadowRamp);
float _TsukuyomiPcssShadowRampIntensity;

struct TsukuyomiPcssShadow
{
    float realtime;
    half baked;
    half fade;
    float strength;
    float visibility;
};

Light TsukuyomiGetPcssMainLight(InputData inputData, half4 shadowMask, out TsukuyomiPcssShadow shadow)
{
    Light light = GetMainLight(inputData.shadowCoord);
    half4 shadowParams = GetMainLightShadowParams();
    shadow.realtime = light.shadowAttenuation;
    shadow.strength = shadowParams.x;
    shadow.visibility = saturate(1.0 - (1.0 - shadow.realtime) / max(shadow.strength, 1e-4));
    shadow.fade = GetMainLightShadowFade(inputData.positionWS);
#ifdef CALCULATE_BAKED_SHADOWS
    shadow.baked = BakedShadow(shadowMask, _MainLightOcclusionProbes, shadowParams);
#else
    shadow.baked = 1.0h;
#endif
    light.shadowAttenuation = MixRealtimeAndBakedShadows(shadow.realtime, shadow.baked, shadow.fade);
#ifdef _LIGHT_COOKIES
    light.color *= SampleMainLightCookie(inputData.positionWS);
#endif
    return light;
}

half3 TsukuyomiEvaluatePcssDiffuseShadow(TsukuyomiPcssShadow shadow, half3 unshadowedDiffuse, half3 bakedDiffuse)
{
    half3 ramp = SAMPLE_TEXTURE2D_LOD(_TsukuyomiPcssShadowRamp, sampler_LinearClamp, float2(shadow.visibility, 0.5), 0).rgb;
    // Keep contact attenuation below the minimum reachable by the main light's shadow strength.
    half3 realtimeDiffuse = unshadowedDiffuse * (shadow.realtime + shadow.strength * (ramp - shadow.visibility));
#if defined(LIGHTMAP_SHADOW_MIXING)
    return min(lerp(realtimeDiffuse, unshadowedDiffuse, shadow.fade), bakedDiffuse);
#else
    return lerp(realtimeDiffuse, bakedDiffuse, shadow.fade);
#endif
}

#else
#define TSUKUYOMI_PCSS_SCREEN_SHADOWS 0
#endif

#endif
