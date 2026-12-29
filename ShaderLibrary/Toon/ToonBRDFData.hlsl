#ifndef TOON_BRDF_DATA_INCLUDED
#define TOON_BRDF_DATA_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/BRDF.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Toon/ToonSurfaceData.hlsl"

struct ToonBRDFData
{
    half3 albedo;
    half3 diffuse;
    half3 specular;
    half reflectivity;
    half perceptualRoughness;
    half roughness;
    half roughness2;
    half grazingTerm;
    half normalizationTerm;
    half roughness2MinusOne;
    float4 ToonData;
};

// Preserve the public flat field names for existing Toon consumers. The
// base lobe and clear coat follow the same URP initialization as Lit/PBR.
ToonBRDFData TsukuyomiToonFromBRDF(BRDFData source, float4 toonData)
{
    ToonBRDFData result;
    result.albedo = source.albedo;
    result.diffuse = source.diffuse;
    result.specular = source.specular;
    result.reflectivity = source.reflectivity;
    result.perceptualRoughness = source.perceptualRoughness;
    result.roughness = source.roughness;
    result.roughness2 = source.roughness2;
    result.grazingTerm = source.grazingTerm;
    result.normalizationTerm = source.normalizationTerm;
    result.roughness2MinusOne = source.roughness2MinusOne;
    result.ToonData = toonData;
    return result;
}

BRDFData TsukuyomiToonBaseBRDF(ToonBRDFData source)
{
    BRDFData result = (BRDFData)0;
    result.albedo = source.albedo;
    result.diffuse = source.diffuse;
    result.specular = source.specular;
    result.reflectivity = source.reflectivity;
    result.perceptualRoughness = source.perceptualRoughness;
    result.roughness = source.roughness;
    result.roughness2 = source.roughness2;
    result.grazingTerm = source.grazingTerm;
    result.normalizationTerm = source.normalizationTerm;
    result.roughness2MinusOne = source.roughness2MinusOne;
    return result;
}

void InitializeToonBRDFData(inout ToonSurfaceData surfaceData, out ToonBRDFData brdfData)
{
#if defined(_SPECULAR_SETUP)
    const bool specularSetup = true;
#else
    const bool specularSetup = false;
#endif
#if defined(_ALPHAPREMULTIPLY_ON)
    const bool premultiply = true;
#else
    const bool premultiply = false;
#endif
    BRDFData baseBRDF = InitializeBRDFData(surfaceData.albedo, surfaceData.metallic, surfaceData.specular,
        surfaceData.smoothness, surfaceData.alpha, specularSetup, premultiply);
    brdfData = TsukuyomiToonFromBRDF(baseBRDF, surfaceData.ToonData);
}

ToonBRDFData CreateToonClearCoatBRDFData(ToonSurfaceData surfaceData, inout ToonBRDFData brdfData)
{
    BRDFData coat = (BRDFData)0;
#if defined(_CLEARCOAT) || defined(_CLEARCOATMAP)
    BRDFData baseBRDF = TsukuyomiToonBaseBRDF(brdfData);
    coat = InitializeBRDFDataClearCoat(surfaceData.clearCoatMask, surfaceData.clearCoatSmoothness, baseBRDF);
    brdfData = TsukuyomiToonFromBRDF(baseBRDF, brdfData.ToonData);
#endif
    return TsukuyomiToonFromBRDF(coat, surfaceData.ToonData);
}

#endif
