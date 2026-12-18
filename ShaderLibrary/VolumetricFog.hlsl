#ifndef VOLUMETRIC_FOG_INCLUDED
#define VOLUMETRIC_FOG_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Macros.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/VolumeRendering.hlsl"

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/DeclareDownsampledDepthTexture.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/ProjectionUtils.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/VolumetricShadows.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/ShaderVariablesVolumetricFog.hlsl"

// Reconstruct both endpoints so off-axis and orthographic projections use the same UV convention.
void CalculateRaymarchingParams(float2 uv, uint2 positionSS, out float3 ro, out float3 rd,
    out float iniOffsetToNearPlane, out float offsetLength, out float3 rdPhase)
{
    float depth = LoadDownsampledSceneDepth(positionSS);
#if !UNITY_REVERSED_Z
    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
#endif
    float3 nearWS = ComputeWorldSpacePosition(uv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
    float3 endWS = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
    if (unity_OrthoParams.w > 0.0)
    {
        rd = -UNITY_MATRIX_V[2].xyz;
        iniOffsetToNearPlane = _ProjectionParams.y;
        ro = nearWS - rd * iniOffsetToNearPlane;
    }
    else
    {
        ro = GetCameraPositionWS();
        float3 toNear = nearWS - ro;
        iniOffsetToNearPlane = length(toNear);
        rd = toNear / max(iniOffsetToNearPlane, 1e-6);
    }
    offsetLength = dot(endWS - ro, rd);
    rdPhase = rd;
}

float GetMainLightPhase(float3 rd)
{
#if _MAIN_LIGHT_CONTRIBUTION_DISABLED
    return 0.0;
#else
    return CornetteShanksPhaseFunction(_MainFogLight.x, clamp(dot(rd, GetMainLight().direction), -1.0, 1.0));
#endif
}

// Gets the fog density at the given world height.
half GetFogDensity(float posWSy)
{
    float height = _MaximumHeight - _BaseHeight;
    float t = height > 0.0 ? saturate((_MaximumHeight - posWSy) / max(height, 1e-6))
                           : (posWSy < _BaseHeight ? 1.0 : 0.0);
    return posWSy < _GroundHeight ? 0.0 : _Density * t;
}

// Gets the GI evaluation from the probe volume at one raymarch step.
half3 GetProbeVolumeEvaluation(float2 uv, float3 posWS, half density)
{
    half3 diffuseGI = half3(0.0, 0.0, 0.0);

#if _PROBE_VOLUME_CONTRIBUTION_ENABLED
    // From Unity APV
    #if (UNITY_VERSION >= 202310) && (defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2))
        // A fullscreen ray has no Renderer and hence no per-object unity_LightProbeUsage.
        if (_EnableProbeVolumes)
        {
            float3 diffuseLighting;
            EvaluateAdaptiveProbeVolume(GetAbsolutePositionWS(posWS), uv * _ScaledScreenParams.xy, diffuseLighting);
            diffuseGI = half3(diffuseLighting) * half(_ProbeVolumeContributionWeight) * density;
        }
    #endif
#endif
 
    return diffuseGI;
}

// Gets the main light color at one raymarch step.
float3 GetStepMainLightColor(float3 currPosWS, float phaseMainLight, half density)
{
#if _MAIN_LIGHT_CONTRIBUTION_DISABLED
    return float3(0.0, 0.0, 0.0);
#endif
    Light mainLight = GetMainLight();
    mainLight.shadowAttenuation = VolumetricMainLightRealtimeShadow(currPosWS);
#if _LIGHT_COOKIES
    mainLight.color *= SampleMainLightCookie(currPosWS);
#endif
    float lightTerm = mainLight.shadowAttenuation * phaseMainLight * density * _MainFogLight.y;
    return mainLight.color * _Tint * lightTerm;
}

// Gets the accumulated color from additional lights at one raymarch step.
float3 FogLight(uint index, float3 positionWS, float3 ray, float density, uint count)
{
    if (index >= count)
        return 0.0;
    float3 fog = _FogLights[index].xyz;
    if (fog.y <= 0.0)
        return 0.0;

    Light light = GetAdditionalPerObjectLight(index, positionWS);
    if (light.distanceAttenuation <= 0.0)
        return 0.0;

    float4 source = _AdditionalLightsPosition[index];
    float3 delta = source.xyz - positionWS * source.w;
    float falloff = fog.z > 0.0 && source.w > 0.0 ? smoothstep(0.0, max(1e-8, fog.z), dot(delta, delta)) : 1.0;
    float phase = CornetteShanksPhaseFunction(fog.x, clamp(dot(ray, light.direction), -1.0, 1.0));
    float visibility = VolumetricAdditionalLightRealtimeShadow(index, positionWS, light.direction);
#if _LIGHT_COOKIES
    light.color *= SampleAdditionalLightCookie(index, positionWS);
#endif
    return light.color * (visibility * light.distanceAttenuation * phase * density * fog.y * falloff * falloff);
}

float3 GetStepAdditionalLightsColor(float2 uv, float3 currPosWS, float3 rd, half density)
{
    float3 result = 0.0;
#if !defined(_ADDITIONAL_LIGHTS_CONTRIBUTION_DISABLED)
    uint count = min(_CustomAdditionalLightsCount, (uint)MAX_VISIBLE_LIGHTS);
#if USE_CLUSTER_LIGHT_LOOP
    InputData inputData = (InputData)0;
    inputData.normalizedScreenSpaceUV = uv;
    inputData.positionWS = currPosWS;
    // ClusterNext skips the prefix occupied by additional directional lights.
    UNITY_LOOP for (uint i = 0; i < min(count, (uint)URP_FP_DIRECTIONAL_LIGHTS_COUNT); ++i)
        result += FogLight(i, currPosWS, rd, density, count);
#endif
    LIGHT_LOOP_BEGIN(count)
        result += FogLight(lightIndex, currPosWS, rd, density, count);
    LIGHT_LOOP_END
#endif
    return result;
}

half4 VolumetricFog(float2 uv, float2 positionCS) // positionCS is actually positionSS when using ComputeShader.
{
    float3 ro;
    float3 rd;
    float iniOffsetToNearPlane;
    float offsetLength;
    float3 rdPhase;

    // The last half-resolution texel can cover a single full-resolution pixel.
    uv = min(floor(positionCS) * 2.0 + 1.0, _ScaledScreenParams.xy - 0.5) / _ScaledScreenParams.xy;
    CalculateRaymarchingParams(uv, (uint2)positionCS, ro, rd, iniOffsetToNearPlane, offsetLength, rdPhase);

    float lengthToMarch = min(offsetLength, _Distance) - iniOffsetToNearPlane;
    if (!(lengthToMarch > 0.0))
        return half4(0, 0, 0, 1);

    float3 roNearPlane = ro + rd * iniOffsetToNearPlane;
    float stepLength = (_Distance - iniOffsetToNearPlane) / max(1, _MaxSteps);
    float jitter = InterleavedGradientNoise(positionCS, _FrameCount);
    float phaseMainLight = GetMainLightPhase(rdPhase);
    float3 volumetricFogColor = 0.0;
    float transmittance = 1.0;
    UNITY_LOOP
    for (int i = 0; i < _MaxSteps; ++i)
    {
        float start = i * stepLength;
        float segment = min(stepLength, lengthToMarch - start);
        if (segment <= 0.0)
            break;

        float3 currPosWS = roNearPlane + rd * (start + jitter * segment);
        half density = GetFogDensity(currPosWS.y);
                    
        UNITY_BRANCH
        if (density <= 0.0)
            continue;

        transmittance *= exp(-segment * _Absortion * density);

        float3 stepColor = GetStepMainLightColor(currPosWS, phaseMainLight, density);
        stepColor += GetStepAdditionalLightsColor(uv, currPosWS, rd, density);
        stepColor += GetProbeVolumeEvaluation(uv, currPosWS, density);
        volumetricFogColor += (stepColor * (transmittance * segment));
        
        // Early exit: break out when transmittance reaches low threshold
        UNITY_BRANCH
        if (transmittance < _TransmittanceThreshold)
            break;
    }

    return half4(min(volumetricFogColor, 65504.0), transmittance);
}

#endif
