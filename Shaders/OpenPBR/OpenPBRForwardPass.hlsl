#ifndef TSUKUYOMI_OPENPBR_FORWARD_PASS_INCLUDED
#define TSUKUYOMI_OPENPBR_FORWARD_PASS_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/OpenPBR/OpenPBRInput.hlsl"

// A custom material variant can undefine SSAO after declaring its keyword.
// URP 17.7 still expects a boolean. Keep the fallback local to the URP include
// so material code testing defined(_SCREEN_SPACE_OCCLUSION) still sees it off.
#if defined(_SCREEN_SPACE_OCCLUSION_KEYWORD_DECLARED) && !defined(_SCREEN_SPACE_OCCLUSION)
    #define _SCREEN_SPACE_OCCLUSION 0
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"
    #undef _SCREEN_SPACE_OCCLUSION
#endif

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiLightingPBR.hlsl"
#define TSUKUYOMI_OPENPBR_SAMPLE_ENVIRONMENT TsukuyomiGlossyEnvironmentReflection
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/OpenPBR/TsukuyomiOpenPBRURP.hlsl"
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
    float2 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    half3 normalWS : TEXCOORD2;
    half4 tangentWS : TEXCOORD3;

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

#if defined(_NORMALMAP)
    float tangentSign = input.tangentWS.w;
    float3 bitangent = tangentSign * cross(input.normalWS.xyz, input.tangentWS.xyz);
    half3x3 tangentToWorld = half3x3(input.tangentWS.xyz, bitangent.xyz, input.normalWS.xyz);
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

#if defined(UNITY_PRETRANSFORM_TO_DISPLAY_ORIENTATION)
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

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiUrpLighting.hlsl"
#if defined(_SURFACE_TYPE_TRANSPARENT) && !defined(_ALPHAMODULATE_ON)
    #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/SkyAtmosphere/AerialPerspective.hlsl"
#endif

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

    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
    output.positionWS = vertexInput.positionWS;
    output.normalWS = normalInput.normalWS;

    real sign = input.tangentOS.w * GetOddNegativeScale();
    output.tangentWS = half4(normalInput.tangentWS.xyz, sign);

#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    output.shadowCoord = GetShadowCoord(vertexInput);
#endif

    TSUKUYOMI_OUTPUT_LIGHTMAP_UV(input.staticLightmapUV, unity_LightmapST, output.staticLightmapUV);

#ifdef DYNAMICLIGHTMAP_ON
    output.dynamicLightmapUV = input.dynamicLightmapUV.xy * unity_DynamicLightmapST.xy + unity_DynamicLightmapST.zw;
#endif

    TSUKUYOMI_OUTPUT_SH4(vertexInput.positionWS, output.normalWS.xyz, GetWorldSpaceNormalizeViewDir(vertexInput.positionWS), output.vertexSH, output.probeOcclusion);

#ifdef _ADDITIONAL_LIGHTS_VERTEX
    output.fogFactorAndVertexLight = half4(fogFactor, TsukuyomiVertexLighting(vertexInput.positionWS, normalInput.normalWS));
#else
    output.fogFactor = fogFactor;
#endif

    output.positionCS = vertexInput.positionCS;
    return output;
}

void TsukuyomiPBRForwardFragment(
    TsukuyomiPBRVaryings input,
    out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    SurfaceData surfaceData;
    InitializeTsukuyomiPBRSurfaceData(input.uv, surfaceData);

#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif

    InputData inputData;
    TsukuyomiPBRInitializeInputData(input, surfaceData.normalTS, inputData);
    SETUP_DEBUG_TEXTURE_DATA(inputData, UNDO_TRANSFORM_TEX(input.uv, _BaseMap));

#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
#endif

    TsukuyomiPBRInitializeBakedGIData(input, inputData);

    TsukuyomiOpenPBRMaterial m = TsukuyomiOpenPBRFromURPSurface(surfaceData);
    m.diffuseRoughness = _OpenPBRDiffuseRoughness;
    m.specularIOR = _OpenPBRIOR;
    m.anisotropy = _OpenPBRAnisotropy;
    m.coatWeight = _OpenPBRCoatWeight;
    m.coatRoughness = _OpenPBRCoatRoughness;
    m.coatIOR = _OpenPBRCoatIOR;
    m.coatColor = _OpenPBRCoatColor.rgb;
    m.coatDarkening = _OpenPBRCoatDarkening;
    m.fuzzWeight = _OpenPBRFuzzWeight;
    m.fuzzColor = _OpenPBRFuzzColor.rgb;
    m.fuzzRoughness = _OpenPBRFuzzRoughness;
    TsukuyomiOpenPBRGeometry g;
    g.geometricNormalWS = NormalizeNormalPerPixel(input.normalWS);
    g.normalWS = inputData.normalWS;
    g.tangentWS = input.tangentWS.xyz;
    g.tangentSign = input.tangentWS.w;
    g.viewDirectionWS = inputData.viewDirectionWS;
    float3 tangent, bitangent;
    TsuOPBRBasis(g.geometricNormalWS, g.tangentWS, g.tangentSign, tangent, bitangent);
    // The base normal keyword belongs to the base layer only.
    g.coatNormalWS = g.geometricNormalWS;
    half3 coatTS = half3(0, 0, 1);
    UNITY_BRANCH if (m.coatWeight > 0.0)
    {
        coatTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_OpenPBRCoatNormalMap,
            sampler_OpenPBRCoatNormalMap, input.uv), _OpenPBRCoatNormalScale);
        g.coatNormalWS = NormalizeNormalPerPixel(tangent * coatTS.x + bitangent * coatTS.y + g.geometricNormalWS * coatTS.z);
    }
    TsukuyomiOpenPBRPrepared p = TsukuyomiOpenPBRPrepare(m, g);
    TsukuyomiOpenPBRLightingOptions options = TsukuyomiOpenPBRDefaultLightingOptions();
    options.occlusion = surfaceData.occlusion;
    options.microShadowOpacity = _MicroShadowOpacity;
    options.indirectDiffuseIntensity = _IndirectDiffuseIntensity;
    options.indirectSpecularIntensity = _IndirectSpecularIntensity;
    options.horizonOcclusionPower = _HorizonOcclusionPower;
#if TSUKUYOMI_OPENPBR_SAMPLE_HIGH
    URP_LIGHT_ACCUM4 color = half4(TsukuyomiOpenPBRFragmentHigh(inputData, p, options), surfaceData.alpha);
#else
    URP_LIGHT_ACCUM4 color = half4(TsukuyomiOpenPBRFragmentBalanced(inputData, p, options), surfaceData.alpha);
#endif
    color.rgb += surfaceData.emission;
#if defined(_SURFACE_TYPE_TRANSPARENT) && !defined(_ALPHAMODULATE_ON)
    color.rgb = TsukuyomiAerialTransparent(color, inputData.positionWS, _SrcBlend, _DstBlend, 1);
#endif
    color.rgb = TsukuyomiFoggedColor(color.rgb, inputData.fogCoord);
    color.a = OutputAlpha(color.a, IsSurfaceTypeTransparent());

    outColor = color;

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
