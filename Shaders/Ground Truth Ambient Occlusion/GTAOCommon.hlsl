#ifndef GTAO_COMMON_INCLUDED
#define GTAO_COMMON_INCLUDED

// Includes
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/DynamicScalingClamping.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Ground Truth Ambient Occlusion/ShaderVariablesAmbientOcclusion.hlsl"
#ifdef _SOURCE_DEPTH_NORMALS
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
#endif

#ifndef COORD_TEXTURE2D_X
    #define COORD_TEXTURE2D_X(pixelCoord) pixelCoord
#endif

#ifndef RW_TEXTURE2D_X
    #define RW_TEXTURE2D_X(type, textureName) RWTexture2D<type> textureName
#endif

// Textures & Samplers
TEXTURE2D_X(_DepthPyramid);

#define _AOThickness                        _AOParams0.x
#define _AOFOVCorrection                    _AOParams0.y
#define _AORadius                           _AOParams0.z
#define _AOStepCount                        (uint)_AOParams0.w

#define _AOIntensity                        _AOParams1.x
#define _AOInvRadiusSq                      _AOParams1.y
#define _AODirectionCount                   _AOParams2.x
#define DOWNSAMPLE                          _AOParams2.y
#define _AOInvStepCountPlusOne              _AOParams2.z
#define _AOMaxRadiusInPixels                (int)_AOParams2.w

#define _BlurTolerance                      _AOParams3.x
#define _UpsampleTolerance                  _AOParams3.y
#define _NoiseFilterStrength                _AOParams3.z
#define _AOSpatialBilateralAggressiveness   _AOParams4.w
#define _FirstDepthMipOffset                _FirstTwoDepthMipOffsets.xy
#define _SecondDepthMipOffset               _FirstTwoDepthMipOffsets.zw

float PackAOOutput(float AO, float depth)
{
    uint packedDepth = PackFloatToUInt(depth, 0, 23);
    uint packedAO = PackFloatToUInt(AO, 24, 8);
    uint packedVal = packedAO | packedDepth;
    // If it is a NaN we have no guarantee the sampler will keep the bit pattern, hence we invalidate the depth, meaning that the various bilateral passes will skip the sample.
    if ((packedVal & 0x7FFFFFFF) > 0x7F800000)
    {
        packedVal = packedAO;
    }

    // We need to output as float as gather4 on an integer texture is not always supported.
    return asfloat(packedVal);
}

void UnpackData(float data, out float AO, out float depth)
{
    depth = UnpackUIntToFloat(asuint(data), 0, 23);
    AO = UnpackUIntToFloat(asuint(data), 24, 8);
}

void UnpackGatheredData(float4 data, out float4 AOs, out float4 depths)
{
    UnpackData(data.x, AOs.x, depths.x);
    UnpackData(data.y, AOs.y, depths.y);
    UnpackData(data.z, AOs.z, depths.z);
    UnpackData(data.w, AOs.w, depths.w);
}

void GatherAOData(TEXTURE2D_X_FLOAT(_AODataSource), float2 UV, out float4 AOs, out float4 depths)
{
    float4 data = GATHER_TEXTURE2D_X(_AODataSource, sampler_PointClamp, UV);
    UnpackGatheredData(data, AOs, depths);
}

float OutputFinalAO(float AO)
{
    return PositivePow(AO, _AOIntensity);
}

#ifdef _SOURCE_DEPTH_NORMALS
float IntegrateArcCosWeighted(float horizon1, float horizon2, float n, float cosN)
{
    float h1 = horizon1 * 2.0;
    float h2 = horizon2 * 2.0;
    float sinN = sin(n);
    return 0.25 * ((-cos(h1 - n) + cosN + h1 * sinN) + (-cos(h2 - n) + cosN + h2 * sinN));
}

float GTAOFastAcos(float x)
{
    float outVal = -0.156583 * abs(x) + HALF_PI;
    outVal *= sqrt(1.0 - abs(x));
    return x >= 0 ? outVal : PI - outVal;
}

float GetDepthForCentral(float2 positionSS)
{
#ifdef FULL_RES
    return LOAD_TEXTURE2D_X(_DepthPyramid, positionSS).r;
#else
    return LOAD_TEXTURE2D_X(_DepthPyramid, _FirstDepthMipOffset + (uint2)positionSS.xy).r;
#endif
}

float GetDepthSample(float2 positionSS, bool lowerRes)
{
#ifdef FULL_RES
    return LOAD_TEXTURE2D_X(_DepthPyramid, _FirstDepthMipOffset + positionSS / 2).r;
#else
    if (lowerRes)
        return LOAD_TEXTURE2D_X(_DepthPyramid, _SecondDepthMipOffset + (uint2)positionSS.xy / 2).r;
    return LOAD_TEXTURE2D_X(_DepthPyramid, _FirstDepthMipOffset + (uint2)positionSS.xy).r;
#endif
}

float GetOffset(uint2 positionSS)
{
    return 0.25 * ((positionSS.y - positionSS.x) & 0x3);
}

float2 GetDirection(uint2 positionSS, int offset)
{
    float noise = InterleavedGradientNoise(positionSS.xy, 0);
    float rotations[] = { 60.0, 300.0, 180.0, 240.0, 120.0, 0.0 };
    float rotation = (rotations[offset] / 360.0);

    noise += rotation;
    noise *= PI;

    return float2(cos(noise), sin(noise));
}

float3 GetPositionVS(float2 positionSS, float depth)
{
    float linearDepth = LinearEyeDepth(depth, _ZBufferParams);
    return float3((positionSS * _AODepthToViewParams.xy - _AODepthToViewParams.zw) * linearDepth, linearDepth);
}

float3 GetNormalVS(float3 normalWS)
{
    float3 normalVS = normalize(mul((float3x3)UNITY_MATRIX_V, normalWS));
    return float3(normalVS.xy, -normalVS.z);
}

float UpdateHorizon(float maxH, float candidateH, float distSq)
{
    float falloff = saturate(1.0 - distSq * _AOInvRadiusSq);

    return candidateH > maxH ? lerp(maxH, candidateH, falloff) : lerp(maxH, candidateH, _AOThickness);
}

float HorizonLoop(float3 positionVS, float3 V, float2 rayStart, float2 rayDir, float rayOffset,
    float rayStep)
{
    float maxHorizon = -1.0f;  // cos(pi)
    float t = rayOffset * rayStep + rayStep;

    const uint startWithLowerRes = min(max(0, _AOStepCount / 2 - 2), 3);
    for (uint i = 0; i < _AOStepCount; i++)
    {
        float2 samplePos = max(2, min(rayStart + t * rayDir, _AOBufferSize.xy - 2));

        // Find horizons at these steps:
        float sampleDepth = GetDepthSample(samplePos, i > startWithLowerRes);
        float3 samplePosVS = GetPositionVS(samplePos.xy, sampleDepth);

        float3 deltaPos = samplePosVS - positionVS;
        float deltaLenSq = dot(deltaPos, deltaPos);

        float currHorizon = dot(deltaPos, V) * rsqrt(deltaLenSq + 0.0001f);
        maxHorizon = UpdateHorizon(maxHorizon, currHorizon, deltaLenSq);

        t += rayStep;
    }

    return maxHorizon;
}

// Reference: HDRP.GTAO.compute
float GTAO(uint2 positionSS)
{
    // Read buffers as early as possible.
    float currDepth = GetDepthForCentral(positionSS);
    float3 positionVS = GetPositionVS(positionSS, currDepth);
    uint2 nonScaledPositionSS = positionSS * rcp(DOWNSAMPLE);
    half3 norm_o = LoadSceneNormals(nonScaledPositionSS);
    float offset = GetOffset(positionSS);
    float2 rayStart = positionSS;
    float integral = 0;

    const int dirCount = _AODirectionCount;

    float3 V = normalize(-positionVS);
    float fovCorrectedradiusSS = clamp(_AORadius * _AOFOVCorrection * rcp(positionVS.z), _AOStepCount, _AOMaxRadiusInPixels);
    float step = max(1, fovCorrectedradiusSS * _AOInvStepCountPlusOne);

    float3 normalVS = GetNormalVS(norm_o);

// Note: We unroll here for Metal to work around a Metal shader compiler crash
#if defined(SHADER_API_METAL)
    [unroll]
#endif
    for (int i = 0; i < dirCount; ++i)
    {
        float2 dir = GetDirection(positionSS, i);

        // NOTE: Work around a shader compilation bug, where removing the tiny epsilon causes
        // incorrect output on some drivers. The epsilon should be small enough to not affect
        // the output.
        float2 negDir = -dir + 1e-30;

        // Find horizons
        float2 maxHorizons;
        maxHorizons.x = HorizonLoop(positionVS, V, rayStart, dir, offset, step);
        maxHorizons.y = HorizonLoop(positionVS, V, rayStart, negDir, offset, step);

        // Integrate horizons
        float3 sliceN = normalize(cross(float3(dir.xy, 0.0f), V.xyz));
        float3 projN = normalVS - sliceN * dot(normalVS, sliceN);
        float projNLen = length(projN);
        float cosN = dot(projN / projNLen, V);

        float3 T = cross(V, sliceN);
        float N = -sign(dot(projN, T)) * GTAOFastAcos(cosN);

        // Now we find the actual horizon angles
        maxHorizons.x = -GTAOFastAcos(maxHorizons.x);
        maxHorizons.y = GTAOFastAcos(maxHorizons.y);
        maxHorizons.x = N + max(maxHorizons.x - N, -HALF_PI);
        maxHorizons.y = N + min(maxHorizons.y - N, HALF_PI);
        integral += AnyIsNaN(maxHorizons) ? 1 : IntegrateArcCosWeighted(maxHorizons.x, maxHorizons.y, N, cosN);
    }

    integral /= dirCount;

    if (currDepth == UNITY_RAW_FAR_CLIP_VALUE || integral < -1e-2f)
    {
        integral = 1;
    }

    return PackAOOutput(saturate(integral), currDepth);
}
#endif // _SOURCE_DEPTH_NORMALS

#endif // GTAO_COMMON_INCLUDED
