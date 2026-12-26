#ifndef TSUKUYOMI_AMBIENT_OCCLUSION_VARIABLES_INCLUDED
#define TSUKUYOMI_AMBIENT_OCCLUSION_VARIABLES_INCLUDED

CBUFFER_START(ShaderVariablesAmbientOcclusion)
    float4 _AOBufferSize;
    float4 _AOParams0;
    float4 _AOParams1;
    float4 _AOParams2;
    float4 _AOParams3;
    float4 _AOParams4;
    float4 _FirstTwoDepthMipOffsets;
    float4 _AODepthToViewParams;
CBUFFER_END

#endif
