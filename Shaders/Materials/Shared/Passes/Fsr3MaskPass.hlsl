#ifndef TSUKUYOMI_FSR3_MASK_PASS_INCLUDED
#define TSUKUYOMI_FSR3_MASK_PASS_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Passes/MaskVertex.hlsl"

typedef TsukuyomiMaskAttributes TsukuyomiFsr3MaskAttributes;
typedef TsukuyomiMaskVaryings TsukuyomiFsr3MaskVaryings;

struct TsukuyomiFsr3MaskOutput
{
    half reactive : SV_Target0;
    half composition : SV_Target1;
};

TsukuyomiFsr3MaskVaryings TsukuyomiFsr3MaskVertex(TsukuyomiFsr3MaskAttributes input)
{
    return TsukuyomiMaskVertex(input);
}

TsukuyomiFsr3MaskOutput TsukuyomiFsr3MaskFragment(TsukuyomiFsr3MaskVaryings input)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#if defined(TSUKUYOMI_FSR3_COVERAGE)
    half alpha = TSUKUYOMI_FSR3_COVERAGE(input.uv);
#else
    half alpha = saturate(SampleBaseMap(input.uv).a * _BaseColor.a);
#if defined(_ALPHATEST_ON)
    clip(alpha - _Cutoff);
#endif
#endif

    TsukuyomiFsr3MaskOutput output;
    output.reactive = min(alpha * max(_Fsr3ReactiveScale, 0.0h), 0.9h);
    output.composition = saturate(alpha * max(_Fsr3CompositionScale, 0.0h));
    return output;
}

#endif
