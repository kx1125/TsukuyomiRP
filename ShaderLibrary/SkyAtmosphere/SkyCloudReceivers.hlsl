#ifndef TSUKUYOMI_CLOUD_RECEIVERS_INCLUDED
#define TSUKUYOMI_CLOUD_RECEIVERS_INCLUDED

// Cloud coordinates are physical km relative to sea level. The URP atlases
// and fade functions require scene units, with no displacement from wind.
float4 _SkyShadowReceiver; // units per km, sea level, strength, active inputs
float4 _SkyLampSlots;
float3 TsReceiverPosition(float3 worldKm)
{
    return worldKm * _SkyShadowReceiver.x + float3(0, _SkyShadowReceiver.y, 0);
}

#ifdef SKY_SUN_MAP
TEXTURE2D_SHADOW(_SkyFarDepth);
float4x4 _SkyFarMatrix;
float4 _SkyFarParams;

float TsCloudSunVisibility(float3 worldKm)
{
    float3 ws = TsReceiverPosition(worldKm);
    float fade = GetMainLightShadowFade(ws);
    if (_SkyFarParams.x > 0)
        fade = max(fade, smoothstep(0.72, 0.96, length(ws - _WorldSpaceCameraPos) * _SkyFarParams.y));
    float nearShadow = fade < 1 ? VolumetricMainLightRealtimeShadow(ws) : 1;
    float farShadow = 1;
    if (fade > 0 && _SkyFarParams.x > 0)
    {
        float3 q = mul(_SkyFarMatrix, float4(ws, 1)).xyz;
        if (all(q > 0) && all(q < 1))
        {
            float2 edge = min(q.xy, 1 - q.xy);
            float weight = saturate(min(edge.x, edge.y) * _SkyFarParams.w * 0.25);
            float3 d = float3(0.67, 0.31, 0) * _SkyFarParams.z;
            float a = SAMPLE_TEXTURE2D_SHADOW(_SkyFarDepth, sampler_LinearClampCompare, q + d);
            float b = SAMPLE_TEXTURE2D_SHADOW(_SkyFarDepth, sampler_LinearClampCompare, q - d);
            farShadow = lerp(1, (a + b) * 0.5, weight * _SkyFarParams.x);
        }
    }
    return lerp(1, lerp(nearShadow, farShadow, fade), _SkyShadowReceiver.z);
}
#endif

float TsCloudLampVisibility(int emitter, float3 worldKm, float3 toLight)
{
    float visibility = 1;
#ifdef SKY_LAMP_MAP
    int slot = (int)_SkyLampSlots[clamp(emitter, 0, 3)];
    if (slot >= 0)
    {
        float3 ws = TsReceiverPosition(worldKm);
        float keep = (1 - GetAdditionalLightShadowFade(ws)) * _SkyShadowReceiver.z;
        if (keep > 0) visibility = lerp(1, VolumetricAdditionalLightRealtimeShadow(slot, ws, toLight), keep);
    }
#endif
    return visibility;
}
#endif
