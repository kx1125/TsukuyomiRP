#ifndef TSUKUYOMI_SPECULAR_PBR_PASS_INCLUDED
#define TSUKUYOMI_SPECULAR_PBR_PASS_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSpecularPBRInput.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiSpecularPBRLighting.hlsl"

// SpecularPBR keeps the vertex-light precision and screen UV convention used
// by the reduced-resolution skin passes. Detail normals can be used alone.
#define TSUKUYOMI_FORWARD_SCREEN_UV SpecularPBRScreenUV
#define TSUKUYOMI_FORWARD_VERTEX_LIGHTING SpecularPBRVertexLighting
#if defined(ENABLE_DETAIL_NORMALMAP)
    #define TSUKUYOMI_FORWARD_DETAIL_NORMAL
#endif
#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Passes/ForwardInputs.hlsl"
#undef TSUKUYOMI_FORWARD_DETAIL_NORMAL
#undef TSUKUYOMI_FORWARD_VERTEX_LIGHTING
#undef TSUKUYOMI_FORWARD_SCREEN_UV

typedef TsukuyomiPBRAttributes TsukuyomiSpecularPBRAttributes;
typedef TsukuyomiPBRVaryings TsukuyomiSpecularPBRVaryings;

TsukuyomiSpecularPBRVaryings TsukuyomiSpecularPBRForwardVertex(TsukuyomiSpecularPBRAttributes input)
{
    return TsukuyomiPBRForwardVertex(input);
}

void TsukuyomiSpecularPBRInitializeInputData(TsukuyomiSpecularPBRVaryings input, half3 normalTS, out InputData inputData)
{
    TsukuyomiPBRInitializeInputData(input, normalTS, inputData);
}

void TsukuyomiSpecularPBRInitializeBakedGIData(TsukuyomiSpecularPBRVaryings input, inout InputData inputData)
{
    TsukuyomiPBRInitializeBakedGIData(input, inputData);
}

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiSpecularPBRSSS.hlsl"

TsukuyomiOpenPBRPrepared PrepareSpecularPBR(SurfaceData surfaceData, InputData inputData, TsukuyomiSpecularPBRVaryings input)
{
    TsukuyomiOpenPBRMaterial m = TsukuyomiOpenPBRFromURPSurface(surfaceData);
    m.specularIOR = 1.5;
    TsukuyomiOpenPBRGeometry g;
    // input.normalWS is a smooth vertex normal, not the rasterized face normal.
    // It needs the same view-hemisphere correction as the shading normal.
    g.geometricNormalWS = SpecularPBRRasterNormal(NormalizeNormalPerPixel(input.normalWS), inputData.viewDirectionWS);
    g.normalWS = inputData.normalWS;
    g.coatNormalWS = g.normalWS;
    g.tangentWS = input.tangentWS.xyz;
    g.tangentSign = input.tangentWS.w;
    g.viewDirectionWS = inputData.viewDirectionWS;
    TsukuyomiOpenPBRPrepared prepared = TsukuyomiOpenPBRPrepare(m, g);
    // Layer weights are zero in this material. Keep the unused coat state finite
    // even if a backend evaluates a branch speculatively during optimization.
    prepared.coatSpecular = prepared.baseSpecular;
    return prepared;
}

void SetupSpecularPBR(TsukuyomiSpecularPBRVaryings input, out SurfaceData surfaceData, out InputData inputData)
{
#if defined(TSUKUYOMI_SPECULAR_PBR_SSS_LIGHTING_PASS)
    // SSS quality changes the lighting viewport, while URP screen-space inputs
    // (AO, clustered lights, APV, decals and SSGI) still use camera pixel coordinates.
    input.positionCS.xy *= _TsukuyomiSpecularPBRSSSLightingScale.xy;
#endif
    InitializeTsukuyomiSpecularPBRSurfaceData(input.uv, surfaceData);
#if defined(LOD_FADE_CROSSFADE)
    LODFadeCrossFade(input.positionCS);
#endif
    TsukuyomiSpecularPBRInitializeInputData(input, surfaceData.normalTS, inputData);
    SETUP_DEBUG_TEXTURE_DATA(inputData, UNDO_TRANSFORM_TEX(input.uv, _BaseMap));
#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
#endif
    inputData.normalWS = SpecularPBRRasterNormal(inputData.normalWS, inputData.viewDirectionWS);
    TsukuyomiSpecularPBRInitializeBakedGIData(input, inputData);
}

void TsukuyomiSpecularPBRForwardFragment(TsukuyomiSpecularPBRVaryings input,
    out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    SurfaceData surfaceData; InputData inputData;
    SetupSpecularPBR(input, surfaceData, inputData);
    TsukuyomiOpenPBRPrepared p = PrepareSpecularPBR(surfaceData, inputData, input);
    float strength = saturate(SampleSpecularPBRMask(input.uv).r);
    TsukuyomiOpenPBRResponse lit = SpecularPBRLightingHigh(inputData, p, strength, surfaceData.occlusion, 0.0);
    float3 baseTexture = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
    float3 color = SpecularPBRCompositeSkin(lit, baseTexture, saturate(SampleSpecularPBRMask(input.uv).a),
        inputData.positionWS, inputData.normalizedScreenSpaceUV, surfaceData.emission);
    outColor = half4(TsukuyomiFoggedColor(color, inputData.fogCoord), 1.0);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/PBR/Passes/SpecularPBRMaskPass.hlsl"

half4 TsukuyomiSpecularPBRSSSLightingFragment(TsukuyomiSpecularPBRVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#if !defined(_SSS_ON)
    clip(-1);
    return 0;
#else
    SurfaceData surfaceData; InputData inputData;
    SetupSpecularPBR(input, surfaceData, inputData);
    float4 mask = SampleSpecularPBRMask(input.uv);
    if (mask.a <= 0.0) return 0;
    SpecularPBRPrepareDiffusionSurface(surfaceData, lerp(_OcclusionColor.rgb, 1.0, surfaceData.occlusion));
    TsukuyomiOpenPBRPrepared p = PrepareSpecularPBR(surfaceData, inputData, input);
    float3 transmission = SpecularPBRSampleTransmission(input.uv, surfaceData.occlusion);
    TsukuyomiOpenPBRResponse lit = SpecularPBRLightingHigh(inputData, p, saturate(mask.r), surfaceData.occlusion, transmission);
    // Mask participates in blur rejection and final blending, never twice in radiance.
    return half4(lit.diffuse, 1.0);
#endif
}

#endif
