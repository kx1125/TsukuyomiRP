#ifndef TSUKUYOMI_SPECULAR_PBR_DEPTH_NORMALS_PASS_INCLUDED
#define TSUKUYOMI_SPECULAR_PBR_DEPTH_NORMALS_PASS_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSpecularPBRInput.hlsl"

#define TSUKUYOMI_DEPTH_VIEW_DIRECTION
#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Passes/DepthNormalsCommon.hlsl"
#undef TSUKUYOMI_DEPTH_VIEW_DIRECTION

typedef TsukuyomiDepthNormalsAttributes TsukuyomiSpecularPBRDepthNormalsAttributes;
typedef TsukuyomiDepthNormalsVaryings TsukuyomiSpecularPBRDepthNormalsVaryings;

TsukuyomiSpecularPBRDepthNormalsVaryings TsukuyomiSpecularPBRDepthNormalsVertex(TsukuyomiSpecularPBRDepthNormalsAttributes input)
{
    return TsukuyomiDepthNormalsVertex(input);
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

    TsukuyomiDepthCoverage(input);

#if defined(_NORMALMAP) || defined(ENABLE_DETAIL_NORMALMAP)
    half3x3 tangentToWorld = TsukuyomiTangentToWorld(input.normalWS, input.tangentWS);
    half3 normalTS = SampleSpecularPBRNormal(input.uv);
    float3 normalWS = TransformTangentToWorld(normalTS, tangentToWorld);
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
