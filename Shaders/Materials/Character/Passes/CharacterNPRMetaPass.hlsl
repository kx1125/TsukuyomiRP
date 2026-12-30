#ifndef TSUKUYOMI_CHARACTER_NPR_META_INCLUDED
#define TSUKUYOMI_CHARACTER_NPR_META_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UniversalMetaPass.hlsl"

half4 NPRMetaFragment(Varyings input) : SV_Target
{
    if (_Surface >= NPR_ALPHA) discard;
    float4 tex = NPRClippedBase(input.uv);
    MetaInput baked = (MetaInput)0;
    baked.Albedo = NPRAlbedo(tex);
    if (_ShadingModel == NPR_MODEL_FACE)
        baked.Albedo = NPRFaceAlbedo(baked.Albedo, input.uv) * NPRFaceDiffuseWeight();
    baked.Emission = NPREmission(input.uv, NPRControl(input.uv));
    return UniversalFragmentMeta(input, baked);
}

#endif
