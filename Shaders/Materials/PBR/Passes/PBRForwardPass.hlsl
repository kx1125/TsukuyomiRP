#ifndef TSUKUYOMI_PBR_FORWARD_PASS_INCLUDED
#define TSUKUYOMI_PBR_FORWARD_PASS_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiPBRInput.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/PBR/TsukuyomiPBRURP.hlsl"

// Standard PBR only needs an interpolated tangent for its normal map.
#define TSUKUYOMI_FORWARD_OPTIONAL_TANGENT
#define TSUKUYOMI_FORWARD_MODULATE_OUTPUT
#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Passes/ForwardCommon.hlsl"
#undef TSUKUYOMI_FORWARD_MODULATE_OUTPUT
#undef TSUKUYOMI_FORWARD_OPTIONAL_TANGENT

TsukuyomiForwardOutput TsukuyomiPBRForwardFragment(TsukuyomiPBRVaryings input)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    SurfaceData surfaceData;
    InitializeTsukuyomiPBRSurfaceData(input.uv, surfaceData);
    InputData inputData;
    TsukuyomiPrepareForward(input, surfaceData, inputData);

    URP_LIGHT_ACCUM4 color = TsukuyomiFragmentPBR(inputData, surfaceData, NormalizeNormalPerPixel(input.normalWS));
    return TsukuyomiFinishForward(color, inputData, surfaceData.emission);
}

#endif
