#ifndef TOON_ENVIRONMENT_COMMON_FORWARD_PASS_INCLUDED
#define TOON_ENVIRONMENT_COMMON_FORWARD_PASS_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/ToonEnvironmentCommonInput.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Toon/TsukuyomiToonURP.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Toon/ToonDBuffer.hlsl"

#define TSUKUYOMI_FORWARD_CURVATURE_UV
#define TSUKUYOMI_FORWARD_SURFACE_TYPE ToonSurfaceData
#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Passes/ForwardCommon.hlsl"
#undef TSUKUYOMI_FORWARD_SURFACE_TYPE
#undef TSUKUYOMI_FORWARD_CURVATURE_UV

TsukuyomiForwardOutput TsukuyomiPBRForwardFragment(TsukuyomiPBRVaryings input)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    ToonSurfaceData surfaceData;
    float2 baseUV = TRANSFORM_TEX(input.uv.xy, _BaseMap);
    InitializeToonEnvironmentCommonSurfaceData(baseUV, surfaceData);
    surfaceData.ToonData = SampleToonEnvironmentLightingMasks(input.uv.zw, baseUV);

    InputData inputData;
    TsukuyomiPrepareForward(input, surfaceData, inputData);

    URP_LIGHT_ACCUM4 color = TsukuyomiFragmentToon(inputData, surfaceData, NormalizeNormalPerPixel(input.normalWS));
    return TsukuyomiFinishForward(color, inputData, surfaceData.emission);
}

#endif
