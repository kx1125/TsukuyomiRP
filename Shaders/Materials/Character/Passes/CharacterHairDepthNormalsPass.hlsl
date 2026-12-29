#ifndef TSUKUYOMI_CHARACTER_HAIR_DEPTH_NORMALS_INCLUDED
#define TSUKUYOMI_CHARACTER_HAIR_DEPTH_NORMALS_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/CharacterHairInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Character/Passes/CharacterDepthNormalsCommon.hlsl"

typedef TsukuyomiCharacterDepthAttributes HairDepthAttributes;
typedef TsukuyomiCharacterDepthVaryings HairDepthVaryings;

HairDepthVaryings HairDepthVertex(HairDepthAttributes input)
{
    return TsukuyomiCharacterDepthVertex(input);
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
    float3 normalWS = TsukuyomiCharacterDepthNormal(input, CharacterHairNormal(packedNormal, _BumpScale))
        * IS_FRONT_VFACE(facing, 1.0, -1.0);
    outNormalWS = half4(PackNormalWSToTexture(normalWS), 0);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
