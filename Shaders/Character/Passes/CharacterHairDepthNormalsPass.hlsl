#ifndef TSUKUYOMI_CHARACTER_HAIR_DEPTH_NORMALS_INCLUDED
#define TSUKUYOMI_CHARACTER_HAIR_DEPTH_NORMALS_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/CharacterHairInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

struct HairDepthAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct HairDepthVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
    half4 tangentWS : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

HairDepthVaryings HairDepthVertex(HairDepthAttributes input)
{
    HairDepthVaryings output = (HairDepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
    output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
    output.normalWS = normal.normalWS;
    output.tangentWS = half4(normal.tangentWS, input.tangentOS.w * GetOddNegativeScale());
    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
    return output;
}

void HairDepthFragment(HairDepthVaryings input,
    FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC, out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    float2 packedNormal = SAMPLE_TEXTURE2D(_SplitNormalMap, sampler_SplitNormalMap, input.uv).xy;
    float3 bitangent = input.tangentWS.w * cross(input.normalWS, input.tangentWS.xyz);
    float3 normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(CharacterHairNormal(packedNormal, _BumpScale),
        float3x3(input.tangentWS.xyz, bitangent, input.normalWS)))
        * IS_FRONT_VFACE(facing, 1.0, -1.0);
    outNormalWS = half4(PackNormalWSToTexture(normalWS), 0);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
