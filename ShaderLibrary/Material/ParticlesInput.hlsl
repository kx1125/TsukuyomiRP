#ifndef TSUKUYOMI_PARTICLES_INPUT_INCLUDED
#define TSUKUYOMI_PARTICLES_INPUT_INCLUDED

// The shader entry fixes the layout. No material keyword can change these offsets.
CBUFFER_START(UnityPerMaterial)
#if !defined(TSUKUYOMI_PARTICLES_DECAL)
float _SrcBlend;
float _DstBlend;
#endif
float4 _MainTex_ST;
float4 _NoiseTex_ST;
float4 _MaskTex_ST;
float4 _DistortionTex_ST;
float4 _DissolveTex_ST;
float4 _MainTex_MoveCenter;
float4 _NoiseTex_MoveCenter;
float4 _MaskTex_MoveCenter;
float4 _DistortionTex_MoveCenter;
float4 _DissolveTex_MoveCenter;
float4 _DissolveAxisDir;
float _MainTex_Rota;
float _NoiseTex_Rota;
float _MaskTex_Rota;
float _DistortionTex_Rota;
float _DissolveTex_Rota;
half4 _MainColor;
half4 _DissolveColor;
half4 _GlowColor;
#if !defined(TSUKUYOMI_PARTICLES_DECAL)
half4 _FresnelColor;
#endif
half _Distortion;
half _DissolveFlip;
half _CenterDissolve;
half _DissolveMoveSmooth;
half _DissolveControl;
half _DissolveProgress;
half _DissolveRange;
half _DissolveAlphaControl;
half _Glow;
half _NoiseTex_Channel;
half _MaskTex_Channel;
half _DistortionTex_Channel;
half _DissolveTex_Channel;
half _MaskPower;
#if !defined(TSUKUYOMI_PARTICLES_DECAL)
half _FresnelRange;
half _FresnelSmooth;
half _FresnelAlphaControl;
#endif
half _ClampMainUV;
half _NoiseMask;
half _NoiseDistortion;
half _NoiseDissolve;
#if !defined(TSUKUYOMI_PARTICLES_DECAL)
half _NoiseFresnel;
#endif
half _NoiseMaskInt;
half _NoiseDistortionInt;
half _NoiseDissolveInt;
#if !defined(TSUKUYOMI_PARTICLES_DECAL)
half _NoiseFresnelInt;
float4 _SoftParticleFadeParams;
#else
half _AngleFadeStart;
half _AngleFadeEnd;
#endif
CBUFFER_END

TEXTURE2D(_MainTex);
SAMPLER(sampler_MainTex);
TEXTURE2D(_NoiseTex);
SAMPLER(sampler_NoiseTex);
TEXTURE2D(_MaskTex);
SAMPLER(sampler_MaskTex);
TEXTURE2D(_DistortionTex);
SAMPLER(sampler_DistortionTex);
TEXTURE2D(_DissolveTex);
SAMPLER(sampler_DissolveTex);

float2 TsukuyomiRotateParticleUV(float2 uv, float2 center, float angle)
{
    // Keep each entry's rotation evaluation order, including the 2.0 target.
#if defined(TSUKUYOMI_PARTICLES_DECAL)
    float sine;
    float cosine;
    sincos(angle, sine, cosine);
    float2 centeredUV = uv - center;
    return mul(float2x2(cosine, -sine, sine, cosine), centeredUV) + center;
#else
    float2x2 rotation = float2x2(cos(angle), -sin(angle), sin(angle), cos(angle));
    uv -= center;
    return mul(rotation, uv) + center;
#endif
}

half TsukuyomiParticleChannel(half4 value, half channel)
{
    if (channel < 0.5h) return value.r;
    if (channel < 1.5h) return value.g;
    if (channel < 2.5h) return value.b;
    return value.a;
}

float2 TsukuyomiParticleMainUV(float2 uv)
{
#if defined(_MAINTEX_ROTATOR_ROTATE_MAINTEX)
    return TsukuyomiRotateParticleUV(uv, _MainTex_MoveCenter.zw, _MainTex_Rota * _Time.y);
#elif defined(_MAINTEX_ROTATOR_MOVE_MAINTEX)
    return uv + _MainTex_MoveCenter.xy * _Time.y;
#else
    return uv;
#endif
}

float2 TsukuyomiParticleNoiseUV(float2 uv)
{
#if defined(_NOISETEX_ROTATOR_ROTATE_NOISETEX)
    return TsukuyomiRotateParticleUV(uv, _NoiseTex_MoveCenter.zw, _NoiseTex_Rota * _Time.y);
#elif defined(_NOISETEX_ROTATOR_MOVE_NOISETEX)
    return uv + _NoiseTex_MoveCenter.xy * _Time.y;
#else
    return uv;
#endif
}

float2 TsukuyomiParticleMaskUV(float2 uv)
{
#if defined(_MASKTEX_ROTATOR_ROTATE_MASKTEX)
    return TsukuyomiRotateParticleUV(uv, _MaskTex_MoveCenter.zw, _MaskTex_Rota * _Time.y);
#elif defined(_MASKTEX_ROTATOR_MOVE_MASKTEX)
    return uv + _MaskTex_MoveCenter.xy * _Time.y;
#else
    return uv;
#endif
}

float2 TsukuyomiParticleDissolveUV(float2 uv)
{
#if defined(_DISSOLVETEX_ROTATOR_ROTATE_DISSOLVETEX)
    return TsukuyomiRotateParticleUV(uv, _DissolveTex_MoveCenter.zw, _DissolveTex_Rota * _Time.y);
#elif defined(_DISSOLVETEX_ROTATOR_MOVE_DISSOLVETEX)
    return uv + _DissolveTex_MoveCenter.xy * _Time.y;
#else
    return uv;
#endif
}

float2 TsukuyomiParticleDistortionUV(float2 uv)
{
#if defined(_DISTORTIONTEX_ROTATOR_ROTATE_DISTORTIONTEX)
    return TsukuyomiRotateParticleUV(uv, _DistortionTex_MoveCenter.zw, _DistortionTex_Rota * _Time.y);
#elif defined(_DISTORTIONTEX_ROTATOR_MOVE_DISTORTIONTEX)
    return uv + _DistortionTex_MoveCenter.xy * _Time.y;
#else
    return uv;
#endif
}

#endif
