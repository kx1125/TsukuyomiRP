#ifndef TSUKUYOMI_WATER_FORWARD_PASS_INCLUDED
#define TSUKUYOMI_WATER_FORWARD_PASS_INCLUDED

// Transparent surfaces have no matching depth/normal entry in the opaque SSR buffer.
#ifndef _SCREENSPACEREFLECTIONS_OFF
    #define _SCREENSPACEREFLECTIONS_OFF 1
#endif

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiWaterInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/ProjectionUtils.hlsl"

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiEnvironmentReflection.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiUrpLighting.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/SkyAtmosphere/AerialPerspective.hlsl"

struct WaterAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 texcoord : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct WaterVaryings
{
    float2 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    half3 normalWS : TEXCOORD2;
    half4 tangentWS : TEXCOORD3;
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

void TsukuyomiAccumulateGerstnerWave(float2 restXZ, float4 wave, float speed, float steepness, float time,
    inout float3 positionWS, inout float3 dPdx, inout float3 dPdz)
{
    float wavelength = max(wave.w, 0.01);
    float amplitude = wave.z;
    float lengthSq = dot(wave.xy, wave.xy);
    if (amplitude == 0.0 || lengthSq < 1e-10) return;
    float2 direction = wave.xy * rsqrt(lengthSq);
    float k = TWO_PI / wavelength;
    float phase = k * dot(direction, restXZ) + speed * time;
    float sinPhase, cosPhase;
    sincos(phase, sinPhase, cosPhase);
    float qa = steepness * amplitude * 0.5;

    positionWS.xz += direction * qa * cosPhase;
    positionWS.y += amplitude * sinPhase;

    dPdx += float3(-qa * k * direction.x * direction.x * sinPhase, amplitude * k * direction.x * cosPhase, -qa * k * direction.x * direction.y * sinPhase);
    dPdz += float3(-qa * k * direction.x * direction.y * sinPhase, amplitude * k * direction.y * cosPhase, -qa * k * direction.y * direction.y * sinPhase);
}

WaterVaryings WaterForwardVertex(WaterAttributes input)
{
    WaterVaryings output = (WaterVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS, input.tangentOS);
    float3 positionWS = vertexInput.positionWS;
    half3 normalWS = normalInput.normalWS;

#if defined(_WATER_VERTEX_WAVES)
    float3 dPdx = float3(1, 0, 0);
    float3 dPdz = float3(0, 0, 1);
    TsukuyomiAccumulateGerstnerWave(vertexInput.positionWS.xz, _GerstnerWaveA, _GerstnerSpeed.x, _GerstnerSteepness, _TimeParameters.x, positionWS, dPdx, dPdz);
    TsukuyomiAccumulateGerstnerWave(vertexInput.positionWS.xz, _GerstnerWaveB, _GerstnerSpeed.y, _GerstnerSteepness, _TimeParameters.x, positionWS, dPdx, dPdz);
    float3 waveNormal = cross(dPdz, dPdx);
    if (dot(waveNormal, waveNormal) > 1e-10)
    {
        normalWS = normalize(waveNormal);
        float3 tangent = normalInput.tangentWS.x * dPdx + normalInput.tangentWS.z * dPdz;
        normalInput.tangentWS = SafeNormalize(dot(tangent, tangent) > 1e-10 ? tangent : dPdx);
    }
    output.positionCS = TransformWorldToHClip(positionWS);
#else
    output.positionCS = vertexInput.positionCS;
#endif

    output.uv = input.texcoord;
    output.positionWS = positionWS;
    output.normalWS = normalWS;
    output.tangentWS = half4(normalInput.tangentWS.xyz, input.tangentOS.w * GetOddNegativeScale());
    return output;
}

half3 WaterSampleReflection(float2 screenUv, half3 normalWS, half3 viewDirWS, float3 positionWS)
{
    // Distortion applies to the mirror only. URP needs the actual pixel UV for SSR and probe lookup.
    return TsukuyomiGlossyEnvironmentReflection(reflect(-viewDirWS, normalWS), positionWS,
        _ReflectionRoughness, 1.0h, screenUv, screenUv + normalWS.xz * _ReflectDistortion);
}

half4 WaterForwardFragment(WaterVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    float2 screenUv = GetNormalizedScreenSpaceUV(input.positionCS);
    float waterEyeDepth = -TransformWorldToView(input.positionWS).z;
#if defined(_WATER_COLOR_ONLY) || defined(_WATER_SURFACE_ONLY)
    const float rawSceneDepth = 0.0;
    const bool submerged = false;
    const float thickness = 0.0;
#else
    float rawSceneDepth = SampleSceneDepth(screenUv);
    float sceneEyeDepth = LinearEyeDepthConsiderProjection(rawSceneDepth);
    float thickness = max(sceneEyeDepth - waterEyeDepth, 0.0);
    bool submerged = TsukuyomiHasSceneDepth(rawSceneDepth) && thickness > 0.0;
#endif
    half depth01 = saturate(thickness / max(_DepthMaxDistance, 0.001h));

    float2 waveUvA = input.uv * _WaveScroll.xy + _TimeParameters.x * _WaveScroll.zw;
    float2 waveUvB = input.uv * (_WaveScroll.xy * 1.73h) - _TimeParameters.x * (_WaveScroll.zw * 0.63h);
    half3 normalTS = SafeNormalize(UnpackNormalScale(SAMPLE_TEXTURE2D(_WaterNormal, sampler_WaterNormal, waveUvA), _NormalScale)
        + UnpackNormalScale(SAMPLE_TEXTURE2D(_WaterNormal, sampler_WaterNormal, waveUvB), _NormalScale));
    float tangentSign = input.tangentWS.w;
    half3 bitangentWS = tangentSign * cross(input.normalWS, input.tangentWS.xyz);
    half3 normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, half3x3(input.tangentWS.xyz, bitangentWS, input.normalWS)));
    half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
    half NoV = saturate(dot(normalWS, viewDirWS));

    float2 refractedUv = screenUv;
    half3 waterTint = lerp(_WaterColor.rgb, _WaterColorDeep.rgb, depth01);
#if defined(_WATER_SURFACE_ONLY)
    half3 refractedScene = 0.0h;
    half3 transmittance = 0.0h;
#else
    UNITY_BRANCH if (submerged && _RefractionStrength > 0.0h)
    {
        float2 distortion = TransformWorldToViewDir(normalWS, true).xy * _RefractionStrength;
        float2 candidate = screenUv + distortion * saturate(thickness / max(_RefractionDepth, 0.001h));
        if (TsukuyomiInsideScreen(candidate))
        {
            float shifted = SampleSceneDepth(candidate);
            if (TsukuyomiHasSceneDepth(shifted) && LinearEyeDepthConsiderProjection(shifted) > waterEyeDepth)
                refractedUv = candidate;
        }
    }
    half3 refractedScene = SampleSceneColor(refractedUv) * GetInvPreExposureMultiplier();
    half3 transmittance = exp(-max(_Absorption.rgb, 0.0h) * thickness);
#endif
    half3 transmission = refractedScene * transmittance + waterTint * (1.0h - transmittance) * _ScatteringStrength;

    half3 reflection = WaterSampleReflection(screenUv, normalWS, viewDirWS, input.positionWS) * _ReflectIndensity;
    half fresnelBase = 1.0h - NoV;
    fresnelBase *= fresnelBase * fresnelBase * fresnelBase * fresnelBase;
    half fresnelFade = max(_FresnelFade, 0.001h);
    fresnelBase = smoothstep(_FresnelRange - fresnelFade, _FresnelRange + fresnelFade, fresnelBase);
    half fresnel = lerp(_FresnelF0, 1.0h, fresnelBase);
    half3 waterColor = lerp(transmission, reflection, saturate(fresnel));

    Light mainLight = TsukuyomiTransparentMainLight(input.positionWS, half4(1, 1, 1, 1));
#ifdef _LIGHT_LAYERS
    if (IsMatchingLightLayer(mainLight.layerMask, GetMeshRenderingLayer()))
#endif
    {
        half3 incident = mainLight.color * (mainLight.distanceAttenuation * mainLight.shadowAttenuation);
#if !defined(_SPECULARHIGHLIGHTS_OFF)
        half3 halfDir = SafeNormalize(mainLight.direction + viewDirWS);
        half specular = pow(saturate(dot(normalWS, halfDir)), _SunSpecularPower) * _SunSpecularIntensity;
        waterColor += specular * incident;
#endif
        half3 waveLight = incident;
#if defined(_WATER_SHADOW_TINT)
        waveLight += mainLight.color * mainLight.distanceAttenuation * (1.0h - mainLight.shadowAttenuation) * _ShadowCol.rgb;
#endif
        waterColor += waterTint * saturate(dot(normalWS, mainLight.direction)) * _WaveScale * waveLight;
    }

    float2 foamUv = input.uv * _FoamScroll.xy + _TimeParameters.x * _FoamScroll.zw;
    half foamNoise = SAMPLE_TEXTURE2D(_FoamNoise, sampler_FoamNoise, foamUv).r;
    half3 sceneNormal = 0.0h;
    half foamDistance = _FoamMaxDistance;
#if !defined(_WATER_COLOR_DEPTH) && !defined(_WATER_COLOR_ONLY) && !defined(_WATER_SURFACE_ONLY)
    // URP supplies world normals. A default one-pixel binding has no shoreline direction.
    if (submerged && all(_CameraNormalsTexture_TexelSize.zw > 1.0))
    {
        sceneNormal = SafeNormalize(SampleSceneNormals(screenUv));
        half agreement = saturate(dot(SafeNormalize(input.normalWS), sceneNormal));
        foamDistance = lerp(_FoamMaxDistance, _FoamMinDistance, agreement);
    }
#endif
    half shoreFoam = submerged ? saturate(1.0h - thickness / max(foamDistance, 0.001h)) : 0.0h;
    half crestWidth = max(_CrestFoamSmooth, 0.001h);
    half crestFoam = smoothstep(_CrestFoamThreshold - crestWidth, _CrestFoamThreshold + crestWidth, 1.0h - normalTS.z) * _CrestFoamIntensity;
    half foamMask = smoothstep(1.0h - max(_FoamNoiseSmooth, 0.001h), 1.0h, max(shoreFoam, crestFoam) * foamNoise * _FoamNoiseCutoff);
    waterColor = lerp(waterColor, _FoamColor.rgb, foamMask);

#if defined(_CAUSTICS_ON) && !defined(_WATER_COLOR_ONLY) && !defined(_WATER_SURFACE_ONLY)
    UNITY_BRANCH if (submerged && _CausticsIndensity > 0.0h && depth01 < 1.0h)
    {
        float deviceDepth = rawSceneDepth;
#if !UNITY_REVERSED_Z
        deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawSceneDepth);
#endif
        float3 scenePositionWS = ComputeWorldSpacePosition(screenUv, deviceDepth, UNITY_MATRIX_I_VP);
        float2 causticsUvA = scenePositionWS.xz * _CausticsScroll.xy + normalWS.xz * _CausticsDistortion;
        float2 causticsUvB = scenePositionWS.xz * (_CausticsScroll.xy * 1.37h) - _TimeParameters.x * _CausticsScroll.zw;
        half caustics = min(SAMPLE_TEXTURE2D(_CausticsTex, sampler_CausticsTex, causticsUvA).r,
            SAMPLE_TEXTURE2D(_CausticsTex, sampler_CausticsTex, causticsUvB).r);
        waterColor += caustics * (1.0h - depth01) * _CausticsIndensity * _CausticsCol.rgb;
    }
#endif

    half3 throughput = transmittance * ((1.0h - saturate(fresnel)) * (1.0h - foamMask));
    waterColor = TsukuyomiAerialTransmission(waterColor, refractedScene * throughput, throughput, input.positionWS);
    half3 result = TsukuyomiCompositeTransmission(waterColor, refractedScene * throughput, throughput, waterEyeDepth);
#if !defined(_WATER_SURFACE_ONLY)
    // The opaque copy is already fogged and pre-exposed.
    UNITY_BRANCH if (_Alpha < 1.0h)
        result = lerp(SampleSceneColor(screenUv), result, saturate(_Alpha));
#endif
    return half4(result, 1.0h);
}

#endif
