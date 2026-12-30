#ifndef TSUKUYOMI_PER_OBJECT_SHADOW_INCLUDED
#define TSUKUYOMI_PER_OBJECT_SHADOW_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

// One atlas, shared by all receivers. R is scene visibility and G is character visibility.
#define TSUKUYOMI_MAX_PER_OBJECT_SHADOW_COUNT 16
TEXTURE2D_SHADOW(_PerObjSceneShadowMap);
SAMPLER_CMP(sampler_PerObjSceneShadowMap);
float _TsukuyomiEnablePerObjectShadow;
int _PerObjSceneShadowCount;
float4x4 _PerObjSceneShadowMatrices[TSUKUYOMI_MAX_PER_OBJECT_SHADOW_COUNT];
float4 _PerObjSceneShadowMapRects[TSUKUYOMI_MAX_PER_OBJECT_SHADOW_COUNT];
float4 _PerObjSceneShadowMapSize;

float _TsukuyomiShadowRG;
float _PerObjShadowFilterTexels;

// Input is normalized camera UV. Visibility is 1 for an unshadowed or unavailable input.
// URP continues to read .r for the main light (including baked shadow blending).
half2 TsukuyomiScreenShadowRG(float2 uv)
{
    if (_TsukuyomiShadowRG < 0.5) return half2(1, 1);
    uv = UnityStereoTransformScreenSpaceTex(uv);
    return SAMPLE_TEXTURE2D_X_LOD(_ScreenSpaceShadowmapTexture, sampler_PointClamp, uv, 0).rg;
}

bool TsukuyomiShadowCoordInRect(float4 shadowCoord, float4 rect)
{
    // Four pixels are scissored away on every side. Include the comparison footprint.
    float2 inset = 4.5 * _PerObjSceneShadowMapSize.xy;
    return all(shadowCoord.xy >= rect.xz + inset) && all(shadowCoord.xy <= rect.yw - inset);
}

// The four-tap comparison footprint stays within the same guard as the caster.
float TsukuyomiFilterShadowSlice(int index, float4 coord, float radius)
{
    float4 rect = _PerObjSceneShadowMapRects[index];
    float visibility = 1.0;
    if (TsukuyomiShadowCoordInRect(coord, rect) && !(BEYOND_SHADOW_FAR(coord)))
    {
        if (radius <= 0.0)
        {
            visibility = SAMPLE_TEXTURE2D_SHADOW(_PerObjSceneShadowMap, sampler_PerObjSceneShadowMap, coord.xyz);
        }
        else
        {
            float2 texel = _PerObjSceneShadowMapSize.xy;
            float sum = 0.0;
            [unroll] for (int k = 0; k < 4; k++)
            {
                float2 p = coord.xy + float2((k & 1) ? 1 : -1, (k & 2) ? 1 : -1) * (radius * texel);
                p = clamp(p, rect.xz + 4.5 * texel, rect.yw - 4.5 * texel);
                sum += SAMPLE_TEXTURE2D_SHADOW(_PerObjSceneShadowMap, sampler_PerObjSceneShadowMap, float3(p, coord.z));
            }
            visibility = sum * 0.25;
        }
    }
    return LerpWhiteTo(visibility, GetMainLightShadowParams().x);
}

// Transparent surfaces and direct receivers evaluate all visible slices at their actual depth.
float TsukuyomiSamplePerObjectShadow(float3 positionWS)
{
    if (_TsukuyomiEnablePerObjectShadow < 0.5) return 1.0;
    float visibility = 1.0;
    [loop] for (int i = 0; i < min(_PerObjSceneShadowCount, TSUKUYOMI_MAX_PER_OBJECT_SHADOW_COUNT); ++i)
    {
        float4 coord = mul(_PerObjSceneShadowMatrices[i], float4(positionWS, 1));
        visibility = min(visibility, TsukuyomiFilterShadowSlice(i, coord, _PerObjShadowFilterTexels));
    }
    return visibility;
}

#endif
