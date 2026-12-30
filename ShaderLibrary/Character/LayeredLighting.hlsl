#ifndef TSUKUYOMI_LAYERED_LIGHTING
#define TSUKUYOMI_LAYERED_LIGHTING
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterPalette.hlsl"

#if !defined(_NPR_FACE)
float3 Palette(float3 base)
{
    float3 graded;
    if (!NPRReadPalette(sqrt(saturate(base)), graded)) return base;
    return graded*clamp(Luminance(base)/max(.001,Luminance(graded)),.5,2.8);
}
#endif

half4 LightSurface(NPRVaryings v,FRONT_FACE_TYPE side : FRONT_FACE_SEMANTIC) : SV_Target
{
    float3 objectTransmission;
    half4 lit = NPRFragment(v, side, false, objectTransmission);
    if (!NPRUsesCharacterLayers())
        return lit;

    bool transparent = _Surface >= NPR_ALPHA;
    float2 uv = GetNormalizedScreenSpaceUV(v.clip);
    float ao = GetScreenSpaceAmbientOcclusion(uv, transparent).indirectAmbientOcclusion;
    if (_LightingView > .5)
    {
        if (transparent) discard;
        if (_LightingView > 4.5)
        {
            const float3 colors[7] = {float3(1,.40,.23),float3(.04,1,1),float3(.48,.22,.95),
                float3(.94,.67,.42),float3(.05,.51,.37),float3(1,.73,.09),float3(.8,.1,.32)};
            return half4(colors[(int)clamp(_CharacterPart-1,0,6)],1);
        }
        float visibility;
        if (_LightingView < 1.5) visibility = TsukuyomiScreenShadowRG(uv).r;
        else if (_LightingView < 2.5) visibility = TsukuyomiScreenShadowRG(uv).g;
        else if (_LightingView < 3.5) visibility = ao;
        else visibility = TsukuyomiSamplePerObjectShadow(v.positionWS);
        return half4((1 - visibility).xxx, 1);
    }
    float3 transmission = objectTransmission *
        saturate(1 - (1 - ao) * _ScreenAOStrength);

    if (_Surface == NPR_MULTIPLY)
        return half4(lerp(1.0.xxx, lit.rgb * transmission, lit.a), 0);
    if (transparent) return half4(lit.rgb * transmission, lit.a);

    float3 c=lit.rgb*GetInvPreExposureMultiplier();
    float3 base=NPRBase(v.uv).rgb;
#if !defined(_NPR_FACE)
    if(_PaletteStrength>0) c=lerp(c,Palette(c),_PaletteStrength);
#endif
    if (_CharacterPart == TS_PART_EYE && _Parallax > 0)
        c = lerp(c, Chroma(c,1.14)*.95, _EyeContrast);
    float3 n = v.normalWS * IS_FRONT_VFACE(side, 1, -1);
    float rim = CharacterScreenRim(uv, v.positionWS, n);
    c *= transmission;
    c += rim * _LayerRimTint.rgb * (.14 + .79 * sqrt(saturate(base)));
    return half4(TsukuyomiCameraColor(max(c,0)),lit.a);
}

void NPRForward(NPRVaryings v, FRONT_FACE_TYPE side : FRONT_FACE_SEMANTIC, out half4 outColor : SV_Target0
#if defined(_WRITE_RENDERING_LAYERS)
    , out uint outLayers : SV_Target1
#endif
)
{
    NPRLodFade(v.clip);
    outColor = LightSurface(v, side);
#if defined(_WRITE_RENDERING_LAYERS)
    outLayers = EncodeMeshRenderingLayer();
#endif
}
#endif
