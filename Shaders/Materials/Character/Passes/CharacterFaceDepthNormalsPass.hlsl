#ifndef TSUKUYOMI_CHARACTER_FACE_DEPTH_NORMALS_INCLUDED
#define TSUKUYOMI_CHARACTER_FACE_DEPTH_NORMALS_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/CharacterFaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
#if defined(LOD_FADE_CROSSFADE)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif

#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Character/Passes/CharacterDepthNormalsCommon.hlsl"

typedef TsukuyomiCharacterDepthAttributes TsukuyomiFaceDepthAttributes;
typedef TsukuyomiCharacterDepthVaryings TsukuyomiFaceDepthVaryings;

TsukuyomiFaceDepthVaryings TsukuyomiFaceDepthNormalsVertex(TsukuyomiFaceDepthAttributes input)
{
    return TsukuyomiCharacterDepthVertex(input);
}

void TsukuyomiFaceDepthNormalsFragment(TsukuyomiFaceDepthVaryings input,
    FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC, out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#if defined(_ALPHATEST_ON)
    TsukuyomiAlpha(SampleBaseMap(input.uv).a, _BaseColor, _AlphaClipThreshold);
#endif
#if defined(LOD_FADE_CROSSFADE)
    LODFadeCrossFade(input.positionCS);
#endif
    float3 normalWS = TsukuyomiCharacterDepthNormal(input, TsukuyomiFaceSampleNormalTS(input.uv))
        * TsukuyomiFaceBackFaceSign(IS_FRONT_VFACE(facing, true, false));
#if defined(_GBUFFER_NORMALS_OCT)
    float2 oct = PackNormalOctQuadEncode(normalWS);
    outNormalWS = half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0);
#else
    outNormalWS = half4(normalWS, 0);
#endif
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
