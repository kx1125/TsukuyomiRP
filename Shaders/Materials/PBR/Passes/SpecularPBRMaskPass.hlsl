#ifndef TSUKUYOMI_SPECULAR_PBR_MASK_PASS_INCLUDED
#define TSUKUYOMI_SPECULAR_PBR_MASK_PASS_INCLUDED

#if defined(TSUKUYOMI_SPECULAR_PBR_PASS_INCLUDED)
    // Existing custom shaders pair the mask fragment with the full forward vertex.
    typedef TsukuyomiSpecularPBRVaryings TsukuyomiSpecularPBRMaskVaryings;
#else
    #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSpecularPBRInput.hlsl"
    #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Passes/MaskVertex.hlsl"
    typedef TsukuyomiMaskVaryings TsukuyomiSpecularPBRMaskVaryings;
    #if defined(LOD_FADE_CROSSFADE)
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
        float4 _TsukuyomiSpecularPBRSSSLightingScale;
    #endif
#endif

half4 TsukuyomiSpecularPBRMaskFragment(TsukuyomiSpecularPBRMaskVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#if !defined(_SSS_ON)
    clip(-1);
    return 0;
#else
    TsukuyomiAlpha(SampleBaseMap(input.uv).a, _BaseColor, _Cutoff);
#if defined(LOD_FADE_CROSSFADE)
    input.positionCS.xy *= _TsukuyomiSpecularPBRSSSLightingScale.xy;
    LODFadeCrossFade(input.positionCS);
#endif
    return saturate(SampleSpecularPBRMask(input.uv).a);
#endif
}

#endif
