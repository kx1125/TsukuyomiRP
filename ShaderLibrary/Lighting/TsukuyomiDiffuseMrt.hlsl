#ifndef TSUKUYOMI_DIFFUSE_MRT_INCLUDED
#define TSUKUYOMI_DIFFUSE_MRT_INCLUDED

// Only the opaque forward variant binds the second render target. Contributions
// are collected during the existing light loops, before GI, specular and fog.
#if defined(_TSUKUYOMI_DIFFUSE_MRT) && !defined(_WRITE_RENDERING_LAYERS) && !defined(_SURFACE_TYPE_TRANSPARENT)
    #define TSUKUYOMI_CAPTURE_DIFFUSE 1
    static float3 tsukuyomiDirectDiffuse = 0.0;
    float _TsukuyomiDiffuseEmission;

    float4 TsukuyomiDiffuseHistory(float3 emission, float3 positionWS, float preExposure)
    {
        float3 rgb = (tsukuyomiDirectDiffuse + emission * _TsukuyomiDiffuseEmission) * preExposure;
        float eyeDepth = -TransformWorldToView(positionWS).z;
        // A black surface is valid. Zero depth means no participating surface.
        if (!(eyeDepth > 0 && eyeDepth <= 65504.0) || !all(isfinite(rgb)) || any(rgb > 65504.0))
            return 0;
        return float4(max(0.0, rgb), eyeDepth);
    }
#else
    #define TSUKUYOMI_CAPTURE_DIFFUSE 0
#endif
#endif
