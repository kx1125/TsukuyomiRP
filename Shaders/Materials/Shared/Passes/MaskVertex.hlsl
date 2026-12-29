#ifndef TSUKUYOMI_MASK_VERTEX_INCLUDED
#define TSUKUYOMI_MASK_VERTEX_INCLUDED

// Coverage passes only need the base UV and clip position, even on lit materials.
struct TsukuyomiMaskAttributes
{
    float4 positionOS : POSITION;
    float2 texcoord : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct TsukuyomiMaskVaryings
{
    float2 uv : TEXCOORD0;
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

TsukuyomiMaskVaryings TsukuyomiMaskVertex(TsukuyomiMaskAttributes input)
{
    TsukuyomiMaskVaryings output = (TsukuyomiMaskVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
    output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
    return output;
}

#endif
