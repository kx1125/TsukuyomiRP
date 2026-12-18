#ifndef TSUKUYOMI_SPECULAR_PBR_DEPTH_NORMALS_PASS_INCLUDED
#define TSUKUYOMI_SPECULAR_PBR_DEPTH_NORMALS_PASS_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSpecularPBRInput.hlsl"

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

#if defined(LOD_FADE_CROSSFADE)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif

struct TsukuyomiSpecularPBRDepthNormalsAttributes
{
    float4 positionOS : POSITION;
    float4 tangentOS : TANGENT;
    float2 texcoord : TEXCOORD0;
    float3 normalOS : NORMAL;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct TsukuyomiSpecularPBRDepthNormalsVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
#if defined(_NORMALMAP) || defined(ENABLE_DETAIL_NORMALMAP)
    half4 tangentWS : TEXCOORD2;
#endif
    float3 viewDirectionWS : TEXCOORD3;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

TsukuyomiSpecularPBRDepthNormalsVaryings TsukuyomiSpecularPBRDepthNormalsVertex(TsukuyomiSpecularPBRDepthNormalsAttributes input)
{
    TsukuyomiSpecularPBRDepthNormalsVaryings output = (TsukuyomiSpecularPBRDepthNormalsVaryings)0;

    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS, input.tangentOS);
    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
    VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
    output.positionCS = position.positionCS;
    output.viewDirectionWS = GetWorldSpaceViewDir(position.positionWS);
    output.normalWS = normalInput.normalWS;

#if defined(_NORMALMAP) || defined(ENABLE_DETAIL_NORMALMAP)
    real sign = input.tangentOS.w * GetOddNegativeScale();
    output.tangentWS = half4(normalInput.tangentWS.xyz, sign);
#endif
    return output;
}

void TsukuyomiSpecularPBRDepthNormalsFragment(
    TsukuyomiSpecularPBRDepthNormalsVaryings input,
    out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

#if defined(_ALPHATEST_ON)
    TsukuyomiAlpha(SampleBaseMap(input.uv).a, _BaseColor, _Cutoff);
#endif

#if defined(LOD_FADE_CROSSFADE)
    LODFadeCrossFade(input.positionCS);
#endif

#if defined(_NORMALMAP) || defined(ENABLE_DETAIL_NORMALMAP)
    float tangentSign = input.tangentWS.w;
    float3 bitangent = tangentSign * cross(input.normalWS.xyz, input.tangentWS.xyz);
    half3 normalTS = SampleSpecularPBRNormal(input.uv);
    float3 normalWS = TransformTangentToWorld(normalTS, half3x3(input.tangentWS.xyz, bitangent.xyz, input.normalWS.xyz));
#else
    float3 normalWS = input.normalWS;
#endif

    // Match the Forward view hemisphere before any screen-space decal correction.
    normalWS = SpecularPBRRasterNormal(NormalizeNormalPerPixel(normalWS), SafeNormalize(input.viewDirectionWS));

    outNormalWS = half4(PackNormalWSToTexture(normalWS), 0.0h);
#if defined(TSUKUYOMI_DEPTH_NORMALS_SMOOTHNESS) && defined(_WRITE_SMOOTHNESS) && !defined(_SCREENSPACEREFLECTIONS_OFF)
    outNormalWS.a = 1.0h - SpecularPBRRoughness(SampleSpecularPBRMask(input.uv).g, _Roughness);
#endif

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
