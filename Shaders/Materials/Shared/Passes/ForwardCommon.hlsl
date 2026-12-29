#ifndef TSUKUYOMI_FORWARD_COMMON_INCLUDED
#define TSUKUYOMI_FORWARD_COMMON_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Passes/ForwardInputs.hlsl"

#if defined(_SURFACE_TYPE_TRANSPARENT) && !defined(_ALPHAMODULATE_ON)
    #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/SkyAtmosphere/AerialPerspective.hlsl"
#endif

// The material supplies its sampled surface and the corresponding decal overload.
// Decals must precede GI so the probe lookup sees the final world-space normal.
void TsukuyomiPrepareForward(TsukuyomiPBRVaryings input,
#if defined(TSUKUYOMI_FORWARD_SURFACE_TYPE)
    inout TSUKUYOMI_FORWARD_SURFACE_TYPE surfaceData,
#else
    inout SurfaceData surfaceData,
#endif
    out InputData inputData)
{
#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif

    TsukuyomiPBRInitializeInputData(input, surfaceData.normalTS, inputData);
#if defined(TSUKUYOMI_FORWARD_CURVATURE_UV)
    SETUP_DEBUG_TEXTURE_DATA(inputData, input.uv.xy);
#else
    SETUP_DEBUG_TEXTURE_DATA(inputData, UNDO_TRANSFORM_TEX(input.uv, _BaseMap));
#endif

#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
#endif
    TsukuyomiPBRInitializeBakedGIData(input, inputData);
}

struct TsukuyomiForwardOutput
{
    half4 color : SV_Target0;
#if TSUKUYOMI_CAPTURE_DIFFUSE
    float4 diffuse : SV_Target1;
#elif defined(_WRITE_RENDERING_LAYERS)
    uint renderingLayers : SV_Target1;
#endif
};

TsukuyomiForwardOutput TsukuyomiFinishForward(URP_LIGHT_ACCUM4 color, InputData inputData, half3 emission)
{
#if defined(_SURFACE_TYPE_TRANSPARENT) && !defined(_ALPHAMODULATE_ON)
    // The opaque composite has already fogged the background. Integrate to this surface in scene-linear space.
    color.rgb = TsukuyomiAerialTransparent(color, inputData.positionWS, _SrcBlend, _DstBlend, 1);
#endif
    color.rgb = TsukuyomiFoggedColor(color.rgb, inputData.fogCoord);
    color.a = OutputAlpha(color.a, IsSurfaceTypeTransparent());
#if defined(_ALPHAMODULATE_ON) && defined(TSUKUYOMI_FORWARD_MODULATE_OUTPUT)
    // Lit multiplies the complete fogged factor, including emission. At zero
    // coverage the destination must be unchanged. OpenPBR and Toon tint albedo instead.
    color.rgb = lerp(1.0h.xxx, color.rgb, saturate(color.a));
#endif

    TsukuyomiForwardOutput output;
    output.color = color;
#if TSUKUYOMI_CAPTURE_DIFFUSE
    output.diffuse = TsukuyomiDiffuseHistory(emission, inputData.positionWS, inputData.preExposureMultiplier);
#elif defined(_WRITE_RENDERING_LAYERS)
    output.renderingLayers = EncodeMeshRenderingLayer();
#endif
    return output;
}

#endif
