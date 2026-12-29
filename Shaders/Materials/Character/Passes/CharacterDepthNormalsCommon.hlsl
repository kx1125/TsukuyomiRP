#ifndef TSUKUYOMI_CHARACTER_DEPTH_NORMALS_COMMON_INCLUDED
#define TSUKUYOMI_CHARACTER_DEPTH_NORMALS_COMMON_INCLUDED

// Face and hair use a full-precision basis and distinct back-face rules.
struct TsukuyomiCharacterDepthAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct TsukuyomiCharacterDepthVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
    half4 tangentWS : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

TsukuyomiCharacterDepthVaryings TsukuyomiCharacterDepthVertex(TsukuyomiCharacterDepthAttributes input)
{
    TsukuyomiCharacterDepthVaryings output = (TsukuyomiCharacterDepthVaryings)0;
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

float3 TsukuyomiCharacterDepthNormal(TsukuyomiCharacterDepthVaryings input, float3 normalTS)
{
    float3 bitangent = input.tangentWS.w * cross(input.normalWS, input.tangentWS.xyz);
    return NormalizeNormalPerPixel(TransformTangentToWorld(normalTS,
        float3x3(input.tangentWS.xyz, bitangent, input.normalWS)));
}

#endif
