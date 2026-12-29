#ifndef TSUKUYOMI_RMOE_INCLUDED
#define TSUKUYOMI_RMOE_INCLUDED

// Include after UnityPerMaterial and DOTS. The input UV includes the base
// transform. A material may additionally transform the normal map UV.
TEXTURE2D(_RMOE);
SAMPLER(sampler_RMOE);

struct TsukuyomiPBRMaskData
{
    half roughness;
    half metallic;
    half occlusion;
    half emissionMask;
};

TsukuyomiPBRMaskData SampleTsukuyomiPBRMask(float2 uv)
{
    half4 rmoe = SAMPLE_TEXTURE2D(_RMOE, sampler_RMOE, uv);

    TsukuyomiPBRMaskData maskData;
    maskData.roughness = saturate(_Roughness * rmoe.r);
    maskData.metallic = saturate(_Metallic * rmoe.g);
    maskData.occlusion = LerpWhiteTo(rmoe.b, _OcclusionStrength);
    maskData.emissionMask = rmoe.a;
    return maskData;
}

inline void TsukuyomiSampleRMOESurface(float2 uv, bool modulateAlbedo, out SurfaceData outSurfaceData)
{
    half4 albedoAlpha = SampleBaseMap(uv);
    TsukuyomiPBRMaskData maskData = SampleTsukuyomiPBRMask(uv);

    outSurfaceData.alpha = TsukuyomiAlpha(albedoAlpha.a, _BaseColor, _Cutoff);
    outSurfaceData.albedo = albedoAlpha.rgb * _BaseColor.rgb;
    if (modulateAlbedo)
        outSurfaceData.albedo = AlphaModulate(outSurfaceData.albedo, outSurfaceData.alpha);
    outSurfaceData.metallic = maskData.metallic;
    outSurfaceData.specular = half3(0.0h, 0.0h, 0.0h);
    outSurfaceData.smoothness = saturate(1.0h - maskData.roughness);
    float2 normalUV = uv;
#if defined(TSUKUYOMI_NORMAL_MAP_UV)
    normalUV = TSUKUYOMI_NORMAL_MAP_UV(uv);
#endif
    outSurfaceData.normalTS = TsukuyomiSampleNormal(normalUV, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), _BumpScale);
    outSurfaceData.occlusion = maskData.occlusion;

    outSurfaceData.emission = _EmissionColor.rgb * maskData.emissionMask;
    outSurfaceData.clearCoatMask = _ClearCoatMask;
    outSurfaceData.clearCoatSmoothness = _ClearCoatSmoothness;
}

#endif
