#ifndef TSUKUYOMI_DEPTH_NORMALS_COMMON_INCLUDED
#define TSUKUYOMI_DEPTH_NORMALS_COMMON_INCLUDED

// Material input is provided by the caller. SpecularPBR also needs the
// view vector for the same hemisphere correction as its forward pass.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

#if defined(LOD_FADE_CROSSFADE)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif

struct TsukuyomiDepthNormalsAttributes
{
    float4 positionOS : POSITION;
    float4 tangentOS : TANGENT;
    float2 texcoord : TEXCOORD0;
    float3 normalOS : NORMAL;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct TsukuyomiDepthNormalsVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
#if !defined(TSUKUYOMI_DEPTH_VIEW_DIRECTION) || defined(_NORMALMAP) || defined(ENABLE_DETAIL_NORMALMAP)
    half4 tangentWS : TEXCOORD2;
#endif
#if defined(TSUKUYOMI_DEPTH_VIEW_DIRECTION)
    float3 viewDirectionWS : TEXCOORD3;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

TsukuyomiDepthNormalsVaryings TsukuyomiDepthNormalsVertex(TsukuyomiDepthNormalsAttributes input)
{
    TsukuyomiDepthNormalsVaryings output = (TsukuyomiDepthNormalsVaryings)0;

    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS, input.tangentOS);
    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
#if defined(TSUKUYOMI_DEPTH_VIEW_DIRECTION)
    VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
    output.positionCS = position.positionCS;
    output.viewDirectionWS = GetWorldSpaceViewDir(position.positionWS);
#else
    output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
#endif
    output.normalWS = normalInput.normalWS;

#if !defined(TSUKUYOMI_DEPTH_VIEW_DIRECTION) || defined(_NORMALMAP) || defined(ENABLE_DETAIL_NORMALMAP)
    real sign = input.tangentOS.w * GetOddNegativeScale();
    output.tangentWS = half4(normalInput.tangentWS.xyz, sign);
#endif
    return output;
}

void TsukuyomiDepthCoverage(TsukuyomiDepthNormalsVaryings input)
{
#if defined(_ALPHATEST_ON)
    TsukuyomiAlpha(SampleBaseMap(input.uv).a, _BaseColor, _Cutoff);
#endif

#if defined(LOD_FADE_CROSSFADE)
    LODFadeCrossFade(input.positionCS);
#endif
}

#endif
