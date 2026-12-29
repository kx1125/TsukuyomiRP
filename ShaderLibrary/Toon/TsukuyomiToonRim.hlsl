#ifndef TSUKUYOMI_TOON_RIM_INCLUDED
#define TSUKUYOMI_TOON_RIM_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Toon/TsukuyomiToonBRDF.hlsl"

// Fragment-local state shared by the main, clustered and additional light loops.
// A negative depth is pending, zero disables the rim, and a positive depth belongs to this surface.
struct TsukuyomiToonRim
{
    float centerDepth;
    float3 sphereNormal;
    float2 viewNormal;
    float distanceFade;
    float aspectCorrection;
    half noise;
};

TsukuyomiToonRim TsukuyomiPrepareToonRim(float3 positionWS, float3 normalWS, half noiseSample)
{
    TsukuyomiToonRim rim = (TsukuyomiToonRim)0;
    UNITY_BRANCH
    if (_RimWidth > 0 && any(_RimColor.rgb) && all(_CameraDepthTexture_TexelSize.zw > 1.0))
    {
        rim.centerDepth = -1.0;
        rim.sphereNormal = SafeNormalize(positionWS - TransformObjectToWorld(_RimOriginBias.xyz));
        rim.viewNormal = TransformWorldToViewDir(normalWS, true).xy;
        float referenceDistance = max(_RimReferenceDistance, 0.0001);
        float distanceScale = referenceDistance / max(distance(GetCameraPositionWS(), positionWS), referenceDistance);
        rim.distanceFade = lerp(1.0, distanceScale, _RimDistanceFade);
        float2 screenSize = GetScaledScreenParams().xy;
        rim.aspectCorrection = screenSize.y / screenSize.x;
        rim.noise = lerp(1.0h, noiseSample * noiseSample, _RimNoiseStrength);
    }
    return rim;
}

float TsukuyomiToonEyeDepth(float raw)
{
    return IsPerspectiveProjection() ? LinearEyeDepth(raw, _ZBufferParams) : LinearDepthToEyeDepth(raw);
}

half3 TsukuyomiToonDepthRim(inout TsukuyomiToonRim rim, float3 positionWS, float2 screenUV,
    float3 lightDirectionWS, half visibility)
{
    half3 color = 0.0h;
    UNITY_BRANCH
    if (rim.centerDepth != 0.0 && visibility > 0.0h)
    {
        // The offset depends on the light direction, so its depth cannot be shared.
        half NSdotL = saturate(dot(rim.sphereNormal, lightDirectionWS));
        float rimWidth = _RimWidth * NSdotL * rim.distanceFade;
        float2 offsetUV = rim.viewNormal * (rimWidth / 1080.0);
        offsetUV.x *= rim.aspectCorrection;
        float2 rimUV = screenUV + offsetUV;
        UNITY_BRANCH
        if (NSdotL > 0 && all(rimUV >= 0.0) && all(rimUV <= 1.0))
        {
            // Read only for the first contributing light. Cache failed prepass checks as well.
            UNITY_BRANCH
            if (rim.centerDepth < 0.0)
            {
                float raw = SampleSceneDepth(screenUV);
                float z = TsukuyomiToonEyeDepth(raw);
                float surfaceDepth = -TransformWorldToView(positionWS).z;
                rim.centerDepth = abs(z - surfaceDepth) <= max(0.002, surfaceDepth * 0.002) ? z : 0.0;
            }

            UNITY_BRANCH
            if (rim.centerDepth > 0.0)
            {
                float rimRaw = SampleSceneDepth(rimUV);
                float delta = TsukuyomiToonEyeDepth(rimRaw) - rim.centerDepth;
                float edge = ToonBand(_RimPosition, _RimPosition + _RimSmoothness, delta);
                color = edge * NSdotL * _RimColor.rgb * rim.noise;
            }
        }
    }
    return color;
}

#endif
