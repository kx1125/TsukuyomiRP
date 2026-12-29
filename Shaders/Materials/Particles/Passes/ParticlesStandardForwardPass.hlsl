#ifndef TSUKUYOMI_PARTICLES_STANDARD_FORWARD_PASS_INCLUDED
#define TSUKUYOMI_PARTICLES_STANDARD_FORWARD_PASS_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/ParticlesInput.hlsl"

struct AttributesParticle
{
    float4 positionOS : POSITION;
    half4 color : COLOR;
    float3 texcoords : TEXCOORD0;
#ifdef _USEFRESNEL
    float3 normal : NORMAL;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct VaryingsParticle
{
    float4 clipPos : SV_POSITION;
    float2 texcoord : TEXCOORD0;

#ifdef _USEFRESNEL
    float3 normal : TEXCOORD1;
#endif
    float3 positionWS : TEXCOORD2;

    half4 color : COLOR;

#ifdef _SOFTPARTICLES_ON
    float4 projectedPosition : TEXCOORD4;
#endif

#ifdef _USECUSTOMDATA
    half dissolveProgress : TEXCOORD3;
#endif

    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

#if defined(_SOFTPARTICLES_ON)
float SoftParticleFade(float4 projectedPosition)
{
    float2 uv = UnityStereoTransformScreenSpaceTex(projectedPosition.xy / projectedPosition.w);
#if defined(UNITY_PRETRANSFORM_TO_DISPLAY_ORIENTATION)
    uv = RemovePretransformRotation(uv);
#endif
    uv = FoveatedRemapLinearToNonUniform(uv);

    // Sample camera depth at normalized screen coordinates, including at lower resolutions.
    float rawDepth = SAMPLE_TEXTURE2D_X(_CameraDepthTexture, sampler_PointClamp, uv).r;
    float sceneDepth = (unity_OrthoParams.w == 0.0)
        ? LinearEyeDepth(rawDepth, _ZBufferParams)
        : LinearDepthToEyeDepth(rawDepth);
    float particleDepth = LinearEyeDepth(projectedPosition.z / projectedPosition.w, _ZBufferParams);
    return saturate(_SoftParticleFadeParams.y * ((sceneDepth - _SoftParticleFadeParams.x) - particleDepth));
}
#endif

VaryingsParticle vertParticle(AttributesParticle input)
{
    VaryingsParticle output = (VaryingsParticle)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
    output.clipPos = vertexInput.positionCS;
    output.texcoord = input.texcoords.xy;
    output.color = input.color;
#ifdef _SOFTPARTICLES_ON
    output.projectedPosition = vertexInput.positionNDC;
#endif
#ifdef _USEFRESNEL
    output.normal = input.normal;
#endif
    output.positionWS = vertexInput.positionWS;

#ifdef _USECUSTOMDATA
    output.dissolveProgress = input.texcoords.z;
#endif

    return output;
}

half4 fragParticle(VaryingsParticle input) : SV_TARGET
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    // Noise
    float2 noiseTexUV = input.texcoord * _NoiseTex_ST.xy + _NoiseTex_ST.zw;
    noiseTexUV = TsukuyomiParticleNoiseUV(noiseTexUV);
    half noiseTex_sample = TsukuyomiParticleChannel(
        SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseTexUV), _NoiseTex_Channel);
    noiseTex_sample = noiseTex_sample * 2 - 1;

    // Mask
    float2 maskTexUV = input.texcoord * _MaskTex_ST.xy + _MaskTex_ST.zw;
    maskTexUV = _NoiseMask > 0.5 ? maskTexUV + noiseTex_sample * _NoiseMaskInt : maskTexUV;
    maskTexUV = TsukuyomiParticleMaskUV(maskTexUV);
    half4 maskTex_sample = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, maskTexUV);
    half mask = TsukuyomiParticleChannel(maskTex_sample, _MaskTex_Channel);
    mask = pow(abs(mask), _MaskPower);

    // Distortion
    float2 distortionUV = input.texcoord * _DistortionTex_ST.xy + _DistortionTex_ST.zw;
    distortionUV = _NoiseDistortion > 0.5 ? distortionUV + noiseTex_sample * _NoiseDistortionInt : distortionUV;
    distortionUV = TsukuyomiParticleDistortionUV(distortionUV);
    half distortionTex_sample = TsukuyomiParticleChannel(
        SAMPLE_TEXTURE2D(_DistortionTex, sampler_DistortionTex, distortionUV), _DistortionTex_Channel);
    half distortion = (distortionTex_sample * 2 - 1) * _Distortion;

    // Dissolve
    half4 dissolveColor = half4(1,1,1,1);
    half d = 1;
#ifdef _USEDISSOLVE
#ifdef _USECUSTOMDATA
    half dissolveProgress = input.dissolveProgress;
#else
    half dissolveProgress = _DissolveProgress;
#endif
    float2 dissolveUV = input.texcoord.xy * _DissolveTex_ST.xy + _DissolveTex_ST.zw;
    dissolveUV = _NoiseDissolve > 0.5 ? dissolveUV + noiseTex_sample * _NoiseDissolveInt : dissolveUV;
    dissolveUV = TsukuyomiParticleDissolveUV(dissolveUV);
    half dissolveTex_sample = TsukuyomiParticleChannel(
        SAMPLE_TEXTURE2D(_DissolveTex, sampler_DissolveTex, dissolveUV), _DissolveTex_Channel);
    dissolveProgress = _DissolveFlip > 0.5 ? 1 - dissolveProgress : dissolveProgress;

    float centerDist = distance(input.texcoord, float2(0.5, 0.5));
    float centerFactor = (centerDist * 1 / 0.7071) * 0.5 + 0.5;

    dissolveTex_sample = _CenterDissolve > 0? (dissolveTex_sample + centerFactor * _DissolveControl) / (1 + _DissolveControl) : dissolveTex_sample;

    float dirFactor = dot(input.texcoord - 0.5, normalize(_DissolveAxisDir.xy));
    dirFactor *= 1 / 0.7071;
    dirFactor = dirFactor * 0.5 + 0.5;
    dissolveTex_sample = length(_DissolveAxisDir.xy) > 0? (dissolveTex_sample + dirFactor * _DissolveControl) / (1 + _DissolveControl) : dissolveTex_sample;
    half dissolveThreshold = dissolveProgress - 0.01;
    half edgeStart = dissolveThreshold - _DissolveRange;
    half edgeRange = max(_DissolveRange, 0.0001);
    half edgeFactor = saturate((dissolveTex_sample - edgeStart) / edgeRange);
    half edgeSmoothness = max(_DissolveMoveSmooth, 0.0001);
    d = smoothstep(edgeStart, edgeStart + edgeRange * edgeSmoothness, dissolveTex_sample);
    half edgeMask = 1 - smoothstep(1.0 - edgeSmoothness, 1.0, edgeFactor);
    dissolveColor = lerp(_MainColor,_DissolveColor, edgeMask);
    clip(dissolveTex_sample - edgeStart);
#endif

    // Main texture
    float2 mainTexUV = input.texcoord * _MainTex_ST.xy + _MainTex_ST.zw + distortion;
    mainTexUV = TsukuyomiParticleMainUV(mainTexUV);

    mainTexUV = _ClampMainUV > 0.5 ? clamp(float2(0,0), float2(1,1), mainTexUV) : mainTexUV;

    half4 mainTex_sample = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, mainTexUV);
    mainTex_sample.rgb *= _MainColor.rgb * dissolveColor.rgb;

    half4 finalColor = mainTex_sample * mask;
    finalColor.rgb += _GlowColor.rgb * _Glow;

    // Fresnel
#ifdef _USEFRESNEL
    float3 viewDir = normalize(_WorldSpaceCameraPos - input.positionWS);
    float3 normalWS = TransformObjectToWorldNormal(input.normal);
    half fresnel = 1 - dot(normalWS, viewDir);
    half fresnelRange = _NoiseFresnel > 0.5 ? _FresnelRange + noiseTex_sample * _NoiseFresnelInt : _FresnelRange;
    fresnel = smoothstep(fresnelRange - _FresnelSmooth, fresnelRange + _FresnelSmooth, fresnel);
    finalColor.rgb = lerp(finalColor.rgb, _FresnelColor.rgb, fresnel);
    finalColor.a = _FresnelAlphaControl > 0.5? finalColor.a * fresnel : finalColor.a;
#endif

    finalColor.a = _DissolveAlphaControl > 0.5 ? finalColor.a * d : finalColor.a;
    finalColor.a *= d;
#ifdef _SOFTPARTICLES_ON
    finalColor.a *= SoftParticleFade(input.projectedPosition);
#endif
    finalColor *= input.color;
    finalColor.rgb = TsukuyomiAerialTransparent(finalColor, input.positionWS, _SrcBlend, _DstBlend,
        GetPreExposureMultiplier());
    return finalColor;
}

#endif
