#ifndef TSUKUYOMI_PBR_DEPTH_NORMALS_PASS_INCLUDED
#define TSUKUYOMI_PBR_DEPTH_NORMALS_PASS_INCLUDED

// A bare pass include still defaults to Lit/PBR. A material that has
// already supplied the RMOE contract keeps its own constants and samplers.
#ifndef TSUKUYOMI_RMOE_INCLUDED
    #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiPBRInput.hlsl"
#endif

#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Passes/DepthNormalsCommon.hlsl"

typedef TsukuyomiDepthNormalsAttributes TsukuyomiPBRDepthNormalsAttributes;
typedef TsukuyomiDepthNormalsVaryings TsukuyomiPBRDepthNormalsVaryings;

TsukuyomiPBRDepthNormalsVaryings TsukuyomiPBRDepthNormalsVertex(TsukuyomiPBRDepthNormalsAttributes input)
{
    return TsukuyomiDepthNormalsVertex(input);
}

void TsukuyomiPBRDepthNormalsFragment(
    TsukuyomiPBRDepthNormalsVaryings input,
    out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    TsukuyomiDepthCoverage(input);

#if defined(_NORMALMAP)
    half3x3 tangentToWorld = TsukuyomiTangentToWorld(input.normalWS, input.tangentWS);
    float2 normalUV = input.uv;
#if defined(TSUKUYOMI_NORMAL_MAP_UV)
    normalUV = TSUKUYOMI_NORMAL_MAP_UV(input.uv);
#endif
    half3 normalTS = TsukuyomiSampleNormal(normalUV, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), _BumpScale);
    float3 normalWS = TransformTangentToWorld(normalTS, tangentToWorld);
#else
    float3 normalWS = input.normalWS;
#endif

    normalWS = NormalizeNormalPerPixel(normalWS);

    outNormalWS = half4(PackNormalWSToTexture(normalWS), 0.0h);
#if defined(TSUKUYOMI_DEPTH_NORMALS_SMOOTHNESS) && defined(_WRITE_SMOOTHNESS) && !defined(_SCREENSPACEREFLECTIONS_OFF)
    outNormalWS.a = saturate(1.0h - SampleTsukuyomiPBRMask(input.uv).roughness);
#endif

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
