#ifndef TSUKUYOMI_OPENPBR_FORWARD_PASS_INCLUDED
#define TSUKUYOMI_OPENPBR_FORWARD_PASS_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiOpenPBRInput.hlsl"

// A custom material variant can undefine SSAO after declaring its keyword.
// URP 17.7 still expects a boolean. Keep the fallback local to the URP include
// so material code testing defined(_SCREEN_SPACE_OCCLUSION) still sees it off.
#if defined(_SCREEN_SPACE_OCCLUSION_KEYWORD_DECLARED) && !defined(_SCREEN_SPACE_OCCLUSION)
    #define _SCREEN_SPACE_OCCLUSION 0
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"
    #undef _SCREEN_SPACE_OCCLUSION
#endif

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiLightingData.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiEvaluateMaterial.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Lighting/TsukuyomiEnvironmentReflection.hlsl"
#define TSUKUYOMI_OPENPBR_SAMPLE_ENVIRONMENT TsukuyomiGlossyEnvironmentReflection
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/OpenPBR/TsukuyomiOpenPBRURP.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Passes/ForwardCommon.hlsl"

TsukuyomiForwardOutput TsukuyomiPBRForwardFragment(TsukuyomiPBRVaryings input)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    SurfaceData surfaceData;
    InitializeTsukuyomiPBRSurfaceData(input.uv, surfaceData);

    InputData inputData;
    TsukuyomiPrepareForward(input, surfaceData, inputData);

    TsukuyomiOpenPBRMaterial m = TsukuyomiOpenPBRFromURPSurface(surfaceData);
    m.diffuseRoughness = _OpenPBRDiffuseRoughness;
    m.specularIOR = _OpenPBRIOR;
    m.anisotropy = _OpenPBRAnisotropy;
    m.coatWeight = _OpenPBRCoatWeight;
    m.coatRoughness = _OpenPBRCoatRoughness;
    m.coatIOR = _OpenPBRCoatIOR;
    m.coatColor = _OpenPBRCoatColor.rgb;
    m.coatDarkening = _OpenPBRCoatDarkening;
    m.fuzzWeight = _OpenPBRFuzzWeight;
    m.fuzzColor = _OpenPBRFuzzColor.rgb;
    m.fuzzRoughness = _OpenPBRFuzzRoughness;
    TsukuyomiOpenPBRGeometry g;
    g.geometricNormalWS = NormalizeNormalPerPixel(input.normalWS);
    g.normalWS = inputData.normalWS;
    g.tangentWS = input.tangentWS.xyz;
    g.tangentSign = input.tangentWS.w;
    g.viewDirectionWS = inputData.viewDirectionWS;
    float3 tangent, bitangent;
    TsuOPBRBasis(g.geometricNormalWS, g.tangentWS, g.tangentSign, tangent, bitangent);
    // The base normal keyword belongs to the base layer only.
    g.coatNormalWS = g.geometricNormalWS;
    half3 coatTS = half3(0, 0, 1);
    UNITY_BRANCH if (m.coatWeight > 0.0)
    {
        coatTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_OpenPBRCoatNormalMap,
            sampler_OpenPBRCoatNormalMap, input.uv), _OpenPBRCoatNormalScale);
        g.coatNormalWS = NormalizeNormalPerPixel(tangent * coatTS.x + bitangent * coatTS.y + g.geometricNormalWS * coatTS.z);
    }
    TsukuyomiOpenPBRPrepared p = TsukuyomiOpenPBRPrepare(m, g);
    TsukuyomiOpenPBRLightingOptions options = TsukuyomiOpenPBRDefaultLightingOptions();
    options.occlusion = surfaceData.occlusion;
    options.microShadowOpacity = _MicroShadowOpacity;
    options.indirectDiffuseIntensity = _IndirectDiffuseIntensity;
    options.indirectSpecularIntensity = _IndirectSpecularIntensity;
    options.horizonOcclusionPower = _HorizonOcclusionPower;
#if TSUKUYOMI_OPENPBR_SAMPLE_HIGH
    URP_LIGHT_ACCUM4 color = half4(TsukuyomiOpenPBRFragmentHigh(inputData, p, options), surfaceData.alpha);
#else
    URP_LIGHT_ACCUM4 color = half4(TsukuyomiOpenPBRFragmentBalanced(inputData, p, options), surfaceData.alpha);
#endif
    color.rgb += surfaceData.emission;
    return TsukuyomiFinishForward(color, inputData, surfaceData.emission);
}

#endif
