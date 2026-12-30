#ifndef TSUKUYOMI_CHARACTER_NPR_STANDARD_INCLUDED
#define TSUKUYOMI_CHARACTER_NPR_STANDARD_INCLUDED

struct NPRLightingContext
{
    float3 fiber, shadowAlbedo;
    float3 faceForward, faceRight;
    float4 faceMask;
    float shine, reflection, ao;
};

// Keep the original material response, including the optional face and fiber controls.
float FaceTerm(NPRSurface s, NPRLightingContext context, float3 lightDir, float diffuse)
{
    if (_FaceWeight <= 0)
        return diffuse;
    float2 lightPlane = float2(dot(lightDir, context.faceRight), dot(lightDir, context.faceForward));
    lightPlane *= rsqrt(max(FLT_EPS, dot(lightPlane, lightPlane)));
    float2 uv = s.uv;
    if ((lightPlane.x < 0) != (_MirrorSDF > 0))
        uv.x = 1 - uv.x;
    float4 distanceMap = SAMPLE_TEXTURE2D_LOD(_FaceSDF, sampler_LinearClamp, uv, 0);
    float field = _SDFChannels == 2 ? dot(distanceMap.rg, .5.xx) : NPRChannel(distanceMap, _SDFChannels);
    if (_InvertSDF > 0)
        field = 1 - field;
    float threshold = saturate(.5 - .5 * lightPlane.y + _SDFBias);
    float mask = smoothstep(threshold - _SDFFeather, threshold + _SDFFeather, field);
    float blended = lerp(_FaceFill, 1, lerp(mask, diffuse, _FaceSculpt));
    return lerp(diffuse, blended, _FaceWeight * (1 - _FaceMaskWeight * context.faceMask.g));
}
float FiberSpec(float3 axis, float3 h, float power)
{
    float d = dot(axis, h);
    return pow(saturate(1 - d * d), power);
}
float3 NPRStandardDirect(NPRSurface s, NPRLightingContext context, Light light, float strength)
{
    if (!IsMatchingLightLayer(light, GetMeshRenderingLayer()))
        return 0;
    float3 l = light.direction;
    float3 h = SafeNormalize(s.eye + l);
    float nl = dot(s.normal, l);
    float diffuse = smoothstep(_BandCenter - _BandWidth, _BandCenter + _BandWidth, nl);
    float lit = FaceTerm(s, context, l, diffuse);
    float3 radiance = light.color * light.distanceAttenuation * lerp(1, light.shadowAttenuation, _Receive);
    float rampU = lerp(nl * .5 + .5, lit, _FaceWeight);
    float4 ramp = NPRDiffuseRamp(rampU);
    float3 rampTint = lerp(1.0.xxx, ramp.rgb * lerp(1, ramp.a, _RampAlpha), _RampWeight);
    float roundness = lerp(_DiffuseShape, 0, _FaceWeight);
    float3 base = lerp(context.shadowAlbedo, s.base, lit) * rampTint * lerp(1, saturate(nl), roundness);
    float nh = saturate(dot(s.glossNormal, h));
    float phong = pow(nh, lerp(_BroadPower, _NarrowPower, context.shine));
    float3 spec = phong * _SpecColor.rgb;
    if (_Anisotropy > 0)
    {
        float3 a = SafeNormalize(context.fiber + s.glossNormal * _LobeShift);
        float3 b = SafeNormalize(context.fiber + s.glossNormal * _SecondShift);
        float3 lobes = FiberSpec(a, h, _LobePower) * _SpecColor.rgb +
                       FiberSpec(b, h, _SecondPower) * _SecondGain * _SecondColor.rgb;
        spec = lerp(spec, lobes * lerp(1, 1 - s.edge, _FiberEdge), _Anisotropy);
    }
    if (_FabricLuster > 0)
    {
        // Project the half-vector onto the plane perpendicular to the thread direction.
        float3 planeH = SafeNormalize(h - context.fiber * dot(h, context.fiber));
        float sheen = pow(saturate(dot(s.glossNormal, planeH)), _FabricPower) * (1 + s.edge * _FabricFresnel);
        spec += sheen * _FabricLuster * _SpecColor.rgb;
    }
    spec *= context.reflection * NPRSpecRamp(float2(nh, context.shine)) * lerp(1.0.xxx, s.base, s.metal) * lit;
    return (base + spec) * radiance * strength * context.ao;
}

float3 NPRStandardLighting(inout NPRSurface s, NPRFrame f, float4 packed, Light key, out NPRLightingContext context)
{
    float2 uv = s.uv;
    s.metal = saturate(_Metallic * lerp(1, NPRChannel(packed, _MetalChannel), _MaskWeight));
    context.reflection = _Specular * lerp(1, NPRChannel(packed, _SpecChannel), _MaskWeight * _MaskReflectance);
    float gloss = NPRChannel(packed, _GlossChannel);
    if (_InvertGloss > 0)
        gloss = 1 - gloss;
    context.shine = saturate(_Smoothness * lerp(1, gloss, _MaskWeight));
    context.ao = lerp(1, NPRChannel(packed, _AOChannel), _Occlusion * _MaskWeight);
    FaceBasis(context.faceForward, context.faceRight);
    context.faceMask = SAMPLE_TEXTURE2D(_FaceMask, sampler_BaseMap, uv);
    float sn, cs;
    sincos(radians(_FiberAngle), sn, cs);
    float pattern = NPRStroke(uv);
    float variation = pattern * 2 - 1;
    context.fiber = SafeNormalize(f.b * cs + f.t * sn + s.glossNormal * variation * _StrokeStrength);
    s.base = Chroma(s.base * (1 - pattern * _StrandShade), _StrandChroma);
    context.shadowAlbedo = NPRShadowAlbedo(s.base);

    float3 color = s.base * (_Fill.rgb + NPRIndirect(s.normal) * _Ambient * context.ao);
    color += NPRStandardDirect(s, context, key, _SunGain);
    return color;
}

float3 NPRAdditionalLight(NPRSurface s, NPRLightingContext context, Light light)
{
    return NPRStandardDirect(s, context, light, _Additional);
}

#endif
