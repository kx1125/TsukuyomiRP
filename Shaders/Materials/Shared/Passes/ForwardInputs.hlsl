#ifndef TSUKUYOMI_FORWARD_INPUTS_INCLUDED
#define TSUKUYOMI_FORWARD_INPUTS_INCLUDED

// Included after the material input and lighting adapters. Keep the extra UV pair
// exclusive to materials that need independent curvature coordinates.
#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/SSGI/TsukuyomiScreenSpaceGlobalIllumination.hlsl"

#if defined(LOD_FADE_CROSSFADE)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif

struct TsukuyomiPBRAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 texcoord : TEXCOORD0;
    float2 staticLightmapUV : TEXCOORD1;
    float2 dynamicLightmapUV : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct TsukuyomiPBRVaryings
{
#if defined(TSUKUYOMI_FORWARD_CURVATURE_UV)
    float4 uv : TEXCOORD0;
#else
    float2 uv : TEXCOORD0;
#endif
    float3 positionWS : TEXCOORD1;
    half3 normalWS : TEXCOORD2;
#if !defined(TSUKUYOMI_FORWARD_OPTIONAL_TANGENT) || defined(_NORMALMAP)
    half4 tangentWS : TEXCOORD3;
#endif

#ifdef _ADDITIONAL_LIGHTS_VERTEX
    half4 fogFactorAndVertexLight : TEXCOORD5;
#else
    half fogFactor : TEXCOORD5;
#endif

#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    float4 shadowCoord : TEXCOORD6;
#endif

    TSUKUYOMI_DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 8);

#ifdef DYNAMICLIGHTMAP_ON
    float2 dynamicLightmapUV : TEXCOORD9;
#endif

#ifdef USE_APV_PROBE_OCCLUSION
    float4 probeOcclusion : TEXCOORD10;
#endif

    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

void TsukuyomiPBRInitializeInputData(TsukuyomiPBRVaryings input, half3 normalTS, out InputData inputData)
{
    inputData = (InputData)0;
    inputData.positionWS = input.positionWS;
    inputData.positionCS = input.positionCS;

    half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

#if defined(_NORMALMAP) || defined(TSUKUYOMI_FORWARD_DETAIL_NORMAL)
    half3x3 tangentToWorld = TsukuyomiTangentToWorld(input.normalWS, input.tangentWS);
    inputData.tangentToWorld = tangentToWorld;
    inputData.normalWS = TransformTangentToWorld(normalTS, tangentToWorld);
#else
    inputData.normalWS = input.normalWS;
#endif

    inputData.normalWS = NormalizeNormalPerPixel(inputData.normalWS);
    inputData.viewDirectionWS = viewDirWS;
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    inputData.shadowCoord = input.shadowCoord;
#elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    inputData.shadowCoord = TransformWorldToShadowCoord(inputData.positionWS);
#else
    inputData.shadowCoord = float4(0, 0, 0, 0);
#endif

#ifdef _ADDITIONAL_LIGHTS_VERTEX
    inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactorAndVertexLight.x);
    inputData.vertexLighting = input.fogFactorAndVertexLight.yzw;
#else
    inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
#endif

#if defined(TSUKUYOMI_FORWARD_SCREEN_UV)
    inputData.normalizedScreenSpaceUV = TSUKUYOMI_FORWARD_SCREEN_UV(input.positionCS.xy);
#elif defined(UNITY_PRETRANSFORM_TO_DISPLAY_ORIENTATION)
    float2 preRotatedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
    switch (UNITY_DISPLAY_ORIENTATION_PRETRANSFORM)
    {
        default:
        case UNITY_DISPLAY_ORIENTATION_PRETRANSFORM_0:
            inputData.normalizedScreenSpaceUV = preRotatedScreenSpaceUV;
            break;
        case UNITY_DISPLAY_ORIENTATION_PRETRANSFORM_90:
            inputData.normalizedScreenSpaceUV = float2(1 - preRotatedScreenSpaceUV.y, preRotatedScreenSpaceUV.x);
            break;
        case UNITY_DISPLAY_ORIENTATION_PRETRANSFORM_180:
            inputData.normalizedScreenSpaceUV = float2(1 - preRotatedScreenSpaceUV.x, 1 - preRotatedScreenSpaceUV.y);
            break;
        case UNITY_DISPLAY_ORIENTATION_PRETRANSFORM_270:
            inputData.normalizedScreenSpaceUV = float2(preRotatedScreenSpaceUV.y, 1 - preRotatedScreenSpaceUV.x);
            break;
    }
#else
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
#endif

#if defined(DEBUG_DISPLAY)
    #if defined(DYNAMICLIGHTMAP_ON)
    inputData.dynamicLightmapUV = input.dynamicLightmapUV;
    #endif
    #if defined(LIGHTMAP_ON)
    inputData.staticLightmapUV = input.staticLightmapUV;
    #else
    inputData.vertexSH = input.vertexSH;
    #endif
    #if defined(USE_APV_PROBE_OCCLUSION)
    inputData.probeOcclusion = input.probeOcclusion;
    #endif
#endif
}

void TsukuyomiPBRInitializeBakedGIData(TsukuyomiPBRVaryings input, inout InputData inputData)
{
    TsukuyomiInitializeGI(inputData, input.positionCS.xy, inputData.normalWS,
        TSUKUYOMI_GI_STATIC(input), TSUKUYOMI_GI_DYNAMIC(input), TSUKUYOMI_GI_SH(input),
        TSUKUYOMI_GI_OCCLUSION(input), IsSurfaceTypeTransparent());
#if defined(_TSUKUYOMI_SCREEN_SPACE_GLOBAL_ILLUMINATION) && !defined(LIGHTMAP_ON) && !defined(DYNAMICLIGHTMAP_ON)
    if (!IsSurfaceTypeTransparent()) inputData.bakedGI = SampleTsukuyomiScreenSpaceGlobalIllumination(inputData.normalizedScreenSpaceUV);
#endif
}

TsukuyomiPBRVaryings TsukuyomiPBRForwardVertex(TsukuyomiPBRAttributes input)
{
    TsukuyomiPBRVaryings output = (TsukuyomiPBRVaryings)0;

    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS, input.tangentOS);

    half fogFactor = 0.0h;

#if !defined(_FOG_FRAGMENT)
    fogFactor = ComputeFogFactor(vertexInput.positionCS.z);
#endif

#if defined(TSUKUYOMI_FORWARD_CURVATURE_UV)
    // Select the raw mesh UVs before applying lightmap scale and offset.
    output.uv.xy = input.texcoord;
    output.uv.zw = _CurveUVChannel < 0.5 ? input.texcoord
        : (_CurveUVChannel < 1.5 ? input.staticLightmapUV : input.dynamicLightmapUV);
#else
    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
#endif
    output.positionWS = vertexInput.positionWS;
    output.normalWS = normalInput.normalWS;

#if !defined(TSUKUYOMI_FORWARD_OPTIONAL_TANGENT) || defined(_NORMALMAP)
    real sign = input.tangentOS.w * GetOddNegativeScale();
    output.tangentWS = half4(normalInput.tangentWS.xyz, sign);
#endif

#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    output.shadowCoord = GetShadowCoord(vertexInput);
#endif

    TSUKUYOMI_OUTPUT_LIGHTMAP_UV(input.staticLightmapUV, unity_LightmapST, output.staticLightmapUV);

#ifdef DYNAMICLIGHTMAP_ON
    output.dynamicLightmapUV = input.dynamicLightmapUV.xy * unity_DynamicLightmapST.xy + unity_DynamicLightmapST.zw;
#endif

    TSUKUYOMI_OUTPUT_SH4(vertexInput.positionWS, output.normalWS.xyz, GetWorldSpaceNormalizeViewDir(vertexInput.positionWS), output.vertexSH, output.probeOcclusion);

#ifdef _ADDITIONAL_LIGHTS_VERTEX
    #if defined(TSUKUYOMI_FORWARD_VERTEX_LIGHTING)
        half3 light = TSUKUYOMI_FORWARD_VERTEX_LIGHTING(vertexInput.positionWS, normalInput.normalWS);
    #else
        half3 light = TsukuyomiVertexLighting(vertexInput.positionWS, normalInput.normalWS);
    #endif
    output.fogFactorAndVertexLight = half4(fogFactor, light);
#else
    output.fogFactor = fogFactor;
#endif

    output.positionCS = vertexInput.positionCS;
    return output;
}

#endif
