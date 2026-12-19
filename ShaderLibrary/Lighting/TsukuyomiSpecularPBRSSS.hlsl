#ifndef TSUKUYOMI_SPECULAR_PBR_SSS_INCLUDED
#define TSUKUYOMI_SPECULAR_PBR_SSS_INCLUDED

// Shared by SpecularPBR and material adapters. Mask controls participation and
// final blending; it never scales the source radiance a second time.
TEXTURE2D_X(_LightingTexBlurred);
TEXTURE2D_X(_SSSSkinLightingTexture);
TEXTURE2D_X(_SSSSkinMaskTexture);
TEXTURE2D_X_FLOAT(_TsukuyomiSpecularPBRSSSDepth);
TEXTURE2D_X_FLOAT(_TsukuyomiSpecularPBRSSSLightingDepth);
float _TsukuyomiSpecularPBRSSSReady;
float4 _TsukuyomiSpecularPBRSSSLightingScale;

bool SpecularPBRHasSkinLighting(float3 positionWS, float2 screenUV)
{
    if (_TsukuyomiSpecularPBRSSSReady < 0.5) return false;
    float coverage = SAMPLE_TEXTURE2D_X_LOD(_SSSSkinMaskTexture, sampler_PointClamp, screenUV, 0).r;
    if (coverage <= 0.0) return false;
    float rawDepth = SAMPLE_TEXTURE2D_X_LOD(_TsukuyomiSpecularPBRSSSDepth, sampler_PointClamp, screenUV, 0).r;
    float skinDepth = IsPerspectiveProjection() ? LinearEyeDepth(rawDepth, _ZBufferParams) : LinearDepthToEyeDepth(rawDepth);
    float surfaceDepth = -TransformWorldToView(positionWS).z;
    return abs(skinDepth - surfaceDepth) <= max(0.002, surfaceDepth * 0.002);
}

// Bilinear reconstruction across a silhouette mixes skin with a clear texel
// or a second, occluded layer. Test the actual four source pixels instead.
float3 SpecularPBRReconstructSkin(float2 uv, float eyeDepth, float3 baseTexture, float3 fallback)
{
    float2 size = max(_TsukuyomiSpecularPBRSSSLightingScale.zw, 1.0);
    float2 p = uv * size - 0.5;
    float2 f = frac(p);
    float3 sum = 0;
    float total = 0;
    [unroll] for (int i = 0; i < 4; ++i)
    {
        float2 tap = float2(i & 1, i >> 1);
        float2 q = (clamp(floor(p) + tap, 0, size - 1) + 0.5) / size;
        float raw = SAMPLE_TEXTURE2D_X_LOD(_TsukuyomiSpecularPBRSSSLightingDepth, sampler_PointClamp, q, 0).r;
        float z = IsPerspectiveProjection() ? LinearEyeDepth(raw, _ZBufferParams) : LinearDepthToEyeDepth(raw);
        float mask = SAMPLE_TEXTURE2D_X_LOD(_SSSSkinMaskTexture, sampler_PointClamp, q, 0).r;
        float2 w = lerp(1.0 - f, f, tap);
        float weight = w.x * w.y * (mask > 0 && abs(z - eyeDepth) <= max(0.002, eyeDepth * 0.002));
        sum += SAMPLE_TEXTURE2D_X_LOD(_LightingTexBlurred, sampler_PointClamp, q, 0).rgb * weight;
        total += weight;
    }
    return total > 1e-5 ? (sum / max(total, 1e-5)) * baseTexture : fallback;
}

void SpecularPBRPrepareDiffusionSurface(inout SurfaceData surface, float3 diffusionTint)
{
    surface.albedo = _BaseColor.rgb * diffusionTint;
    surface.emission = 0;
}

float3 SpecularPBRSampleTransmission(float2 uv, float occlusion)
{
#if defined(TRANSMISSION)
    return SAMPLE_TEXTURE2D(_TransmissionMap, sampler_TransmissionMap, uv).rgb
        * _TransmissionColor.rgb * lerp(1.0, occlusion, TransmissionOcc);
#else
    return 0;
#endif
}

float3 SpecularPBRCompositeSkin(TsukuyomiOpenPBRResponse lighting, float3 baseTexture,
    float skinMask, float3 positionWS, float2 screenUV, float3 emission)
{
    float3 color = lighting.diffuse + lighting.specular + emission;
#if defined(_SSS_ON)
    // Keep the Common result initialized on every path, including zero coverage.
    UNITY_BRANCH if (skinMask > 0.0 && _TsukuyomiSpecularPBRSSSReady >= 0.5)
    {
        if (SpecularPBRHasSkinLighting(positionWS, screenUV))
        {
            float3 scattered = lighting.diffuse;
            UNITY_BRANCH
            if (any(_TsukuyomiSpecularPBRSSSLightingScale.xy > 1.0))
                scattered = SpecularPBRReconstructSkin(screenUV, -TransformWorldToView(positionWS).z,
                    baseTexture, lighting.diffuse);
            else
                scattered = SAMPLE_TEXTURE2D_X_LOD(_LightingTexBlurred, sampler_LinearClamp, screenUV, 0).rgb * baseTexture;
            color = SpecularPBRComposite(lighting.diffuse, lighting.specular, scattered, skinMask, emission);
        }
    }
#endif
    return color;
}

#endif
