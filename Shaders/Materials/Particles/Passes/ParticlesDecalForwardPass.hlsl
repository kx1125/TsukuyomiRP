#ifndef TSUKUYOMI_PARTICLES_DECAL_FORWARD_PASS_INCLUDED
#define TSUKUYOMI_PARTICLES_DECAL_FORWARD_PASS_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareExposureTexture.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/SkyAtmosphere/AerialPerspective.hlsl"

// The field order must match the Particle System renderer's INSTANCED streams:
// Position (transform), Color, AnimFrame, then Custom1.x.
struct ParticleDecalInstanceData
{
    float3x4 transform;
    uint color;
    float animFrame;
    float customData;
};

#define UNITY_PARTICLE_INSTANCE_DATA ParticleDecalInstanceData
#include "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesInstancing.hlsl"

#define TSUKUYOMI_PARTICLES_DECAL 1
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/ParticlesInput.hlsl"

struct AttributesParticleDecal
{
    float4 positionOS : POSITION;
    half4 color : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct VaryingsParticleDecal
{
    float4 positionCS : SV_POSITION;
    half4 color : COLOR;
    nointerpolation half customData : TEXCOORD0;
    #if defined(UNITY_PARTICLE_INSTANCING_ENABLED)
    nointerpolation float4 inverseX : TEXCOORD1;
    nointerpolation float4 inverseY : TEXCOORD2;
    nointerpolation float4 inverseZ : TEXCOORD3;
    nointerpolation float3 forwardWS : TEXCOORD4;
    #endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

float2 GetParticleSheetUV(float2 uv)
{
    #if defined(UNITY_PARTICLE_INSTANCING_ENABLED)
    if (unity_ParticleUVShiftData.x != 0.0)
    {
        ParticleDecalInstanceData data = unity_ParticleInstanceData[unity_InstanceID];
        float index = floor(data.animFrame);
        float tilesX = unity_ParticleUVShiftData.y;
        float2 tileScale = unity_ParticleUVShiftData.zw;
        float row = floor(index / tilesX);
        float column = index - row * tilesX;
        float2 offset = float2(
            column * tileScale.x,
            (1.0 - tileScale.y) - row * tileScale.y);
        return uv * tileScale + offset;
    }
    #endif
    return uv;
}

VaryingsParticleDecal vertParticleDecal(AttributesParticleDecal input)
{
    VaryingsParticleDecal output = (VaryingsParticleDecal)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    #if defined(UNITY_PARTICLE_INSTANCING_ENABLED)
    ParticleDecalInstanceData data = unity_ParticleInstanceData[unity_InstanceID];
    // 17.7's procedural setup no longer writes UNITY_MATRIX_M / UNITY_MATRIX_I_M.
    // Build the inverse once per vertex from the exact same affine transform as the box.
    float3 x = data.transform._11_21_31;
    float3 y = data.transform._12_22_32;
    float3 z = data.transform._13_23_33;
    float3 origin = data.transform._14_24_34;
    float3 yz = cross(y, z);
    float det = dot(x, yz);
    float axisProduct = dot(x,x) * dot(y,y) * dot(z,z);
    if (!(det * det > max(1e-30, axisProduct * 1e-12)))
    {
        // Particles may shrink to zero as they expire. Collapse outside the clip volume.
        output.positionCS = float4(2, 2, 2, 1);
        output.color = 0;
        output.customData = 0;
        output.inverseX = output.inverseY = output.inverseZ = 0;
        output.forwardWS = 0;
        return output;
    }
    float invDet = rcp(det);
    float3 ix = yz * invDet;
    float3 iy = cross(z, x) * invDet;
    float3 iz = cross(x, y) * invDet;
    output.inverseX = float4(ix, -dot(ix, origin));
    output.inverseY = float4(iy, -dot(iy, origin));
    output.inverseZ = float4(iz, -dot(iz, origin));
    output.forwardWS = SafeNormalize(z);

    // A mirrored centered cube occupies the same volume but reverses triangle winding.
    float3 corner = input.positionOS.xyz;
    if (det < 0) corner.x = -corner.x;
    output.positionCS = TransformWorldToHClip(ParticleInstancingTransformPosition(data.transform, corner));
    output.color = lerp(half4(1, 1, 1, 1), input.color, unity_ParticleUseMeshColors);
    output.color *= half4(UnpackFromR8G8B8A8(data.color));
    output.customData = saturate(data.customData);
    #else
    output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
    output.color = half4(1, 1, 1, 1);
    output.customData = 1;
    #endif

    return output;
}

half4 fragParticleDecal(VaryingsParticleDecal input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
    float rawDepth = SampleSceneDepth(screenUV);

    #if UNITY_REVERSED_Z
    float deviceDepth = rawDepth;
    float depthCoverage = rawDepth - 0.00001;
    #else
    float deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
    float depthCoverage = 0.99999 - rawDepth;
    #endif

    float3 positionWS = ComputeWorldSpacePosition(screenUV, deviceDepth, UNITY_MATRIX_I_VP);
    // Calculate quad derivatives before discarding sky or pixels outside the volume.
    float3 surface = cross(ddy(positionWS), ddx(positionWS));
    clip(depthCoverage);
    #if defined(UNITY_PARTICLE_INSTANCING_ENABLED)
    float4 receiver = float4(positionWS, 1.0);
    float3 positionOS = float3(dot(input.inverseX, receiver), dot(input.inverseY, receiver), dot(input.inverseZ, receiver));
    float3 decalForwardWS = input.forwardWS;
    #else
    float3 positionOS = TransformWorldToObject(positionWS);
    float3 decalForwardWS = SafeNormalize(TransformObjectToWorldDir(float3(0, 0, 1)));
    #endif
    float maxBoxDistance = max(abs(positionOS.x), max(abs(positionOS.y), abs(positionOS.z)));
    clip(0.5001 - maxBoxDistance);

    float3 normalWS = SafeNormalize(surface);
    // Local +Z is the decal normal/forward; projection travels along local -Z.
    half surfaceFacing = saturate(dot(normalWS, decalForwardWS));
    half startCos = cos(radians(_AngleFadeStart));
    half endCos = cos(radians(_AngleFadeEnd));
    half angleFade = saturate((surfaceFacing - endCos) / max(startCos - endCos, 0.0001h));
    clip(angleFade - 0.0001h);

    float2 decalUV = positionOS.xy + 0.5;

    half noise = 0;
    bool useNoise = _NoiseMask > 0.5h || _NoiseDistortion > 0.5h;
    #if defined(_USEDISSOLVE)
    useNoise = useNoise || _NoiseDissolve > 0.5h;
    #endif
    UNITY_BRANCH if (useNoise)
    {
        float2 noiseUV = decalUV * _NoiseTex_ST.xy + _NoiseTex_ST.zw;
        noiseUV = TsukuyomiParticleNoiseUV(noiseUV);
        noise = TsukuyomiParticleChannel(
            SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV), _NoiseTex_Channel) * 2.0h - 1.0h;
    }

    float2 maskUV = decalUV * _MaskTex_ST.xy + _MaskTex_ST.zw;
    if (_NoiseMask > 0.5h)
        maskUV += noise * _NoiseMaskInt;
    maskUV = TsukuyomiParticleMaskUV(maskUV);
    half mask = TsukuyomiParticleChannel(
        SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, maskUV), _MaskTex_Channel);
    mask = pow(abs(mask), max(_MaskPower, 0.0001h));

    half distortion = 0;
    UNITY_BRANCH if (_Distortion != 0)
    {
        float2 distortionUV = decalUV * _DistortionTex_ST.xy + _DistortionTex_ST.zw;
        if (_NoiseDistortion > 0.5h)
            distortionUV += noise * _NoiseDistortionInt;
        distortionUV = TsukuyomiParticleDistortionUV(distortionUV);
        half distortionSample = TsukuyomiParticleChannel(
            SAMPLE_TEXTURE2D(_DistortionTex, sampler_DistortionTex, distortionUV), _DistortionTex_Channel);
        distortion = (distortionSample * 2.0h - 1.0h) * _Distortion;
    }

    half dissolveVisibility = 1.0h;
    half3 dissolveTint = _MainColor.rgb;
    #if defined(_USEDISSOLVE)
    half dissolveProgress = _DissolveProgress;
    #if defined(_USECUSTOMDATA)
    dissolveProgress = input.customData;
    #endif
    if (_DissolveFlip > 0.5h)
        dissolveProgress = 1.0h - dissolveProgress;

    float2 dissolveUV = decalUV * _DissolveTex_ST.xy + _DissolveTex_ST.zw;
    if (_NoiseDissolve > 0.5h)
        dissolveUV += noise * _NoiseDissolveInt;
    dissolveUV = TsukuyomiParticleDissolveUV(dissolveUV);

    half dissolveSample = TsukuyomiParticleChannel(
        SAMPLE_TEXTURE2D(_DissolveTex, sampler_DissolveTex, dissolveUV), _DissolveTex_Channel);

    float centerDistance = distance(decalUV, float2(0.5, 0.5));
    float centerFactor = centerDistance * (0.5 / 0.7071) + 0.5;
    if (_CenterDissolve > 0.5h)
        dissolveSample = (dissolveSample + centerFactor * _DissolveControl) / (1.0h + _DissolveControl);

    float axisLength = length(_DissolveAxisDir.xy);
    if (axisLength > 0.0001)
    {
        float directionFactor = dot(decalUV - 0.5, _DissolveAxisDir.xy / axisLength);
        directionFactor = directionFactor * (0.5 / 0.7071) + 0.5;
        dissolveSample = (dissolveSample + directionFactor * _DissolveControl) / (1.0h + _DissolveControl);
    }

    half threshold = dissolveProgress - 0.01h;
    half edgeStart = threshold - _DissolveRange;
    half edgeRange = max(_DissolveRange, 0.0001h);
    half edgeSmoothness = max(_DissolveMoveSmooth, 0.0001h);
    half edgeFactor = saturate((dissolveSample - edgeStart) / edgeRange);
    dissolveVisibility = smoothstep(edgeStart, edgeStart + edgeRange * edgeSmoothness, dissolveSample);
    half edgeMask = 1.0h - smoothstep(1.0h - edgeSmoothness, 1.0h, edgeFactor);
    dissolveTint = lerp(_MainColor.rgb, _DissolveColor.rgb, edgeMask);
    clip(dissolveSample - edgeStart);
    #endif

    float2 mainUV = GetParticleSheetUV(decalUV);
    mainUV = mainUV * _MainTex_ST.xy + _MainTex_ST.zw + distortion;
    mainUV = TsukuyomiParticleMainUV(mainUV);
    if (_ClampMainUV > 0.5h)
        mainUV = saturate(mainUV);

    half4 mainSample = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, mainUV);
    half customDataOpacity = 1.0h;
    #if defined(_USECUSTOMDATA)
    customDataOpacity = input.customData;
    #endif

    half alpha = mainSample.a * _MainColor.a * mask * input.color.a * angleFade * customDataOpacity;
    #if defined(_USEDISSOLVE)
    alpha *= lerp(1.0h, dissolveVisibility, _DissolveAlphaControl);
    #endif
    clip(alpha - 0.0001h);

    half3 color = mainSample.rgb * dissolveTint;
    color += _GlowColor.rgb * _Glow;
    color *= mask * dissolveVisibility * input.color.rgb;

    color = TsukuyomiAerialTransparent(half4(color, alpha), positionWS, 5, 10, GetPreExposureMultiplier());
    return half4(color, alpha);
}

#endif
