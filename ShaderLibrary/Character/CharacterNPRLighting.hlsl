#ifndef CHARACTER_NPR_LIGHTING
#define CHARACTER_NPR_LIGHTING

struct NPRSurface
{
    float2 uv;
    float3 base, normal, glossNormal, eye, fiber, shadowAlbedo;
    float3 faceForward, faceRight;
    float4 faceMask;
    float metal, shine, reflection, ao, edge;
};

float3 Chroma(float3 rgb, float s)
{
    return max(0, lerp(Luminance(rgb).xxx, rgb, s));
}
float3 NPRFacingNormal(float3 fallback, float3 preferred)
{
    return dot(preferred, preferred) > FLT_EPS ? normalize(preferred) : fallback;
}
void FaceBasis(out float3 forward, out float3 right)
{
    float3 f = TransformObjectToWorldDir(_FaceForward.xyz, false);
    float3 r = TransformObjectToWorldDir(_FaceRight.xyz, false);
    forward = NPRFacingNormal(float3(0, 0, 1), _NprHeadForward.w > 0 ? _NprHeadForward.xyz : f);
    right = _NprHeadRight.w > 0 ? _NprHeadRight.xyz : r;
    float3 fallback = cross(abs(forward.y) < 1 - FLT_EPS ? float3(0, 1, 0) : float3(0, 0, 1), forward);
    right = NPRFacingNormal(normalize(fallback), right - forward * dot(right, forward));
}
float FaceTerm(NPRSurface s, float3 lightDir, float diffuse)
{
    if (_FaceWeight <= 0)
        return diffuse;
    float2 lightPlane = float2(dot(lightDir, s.faceRight), dot(lightDir, s.faceForward));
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
    return lerp(diffuse, blended, _FaceWeight * (1 - _FaceMaskWeight * s.faceMask.g));
}
float FiberSpec(float3 axis, float3 h, float power)
{
    float d = dot(axis, h);
    return pow(saturate(1 - d * d), power);
}
float3 Direct(NPRSurface s, Light light, float strength)
{
    if (!IsMatchingLightLayer(light, GetMeshRenderingLayer()))
        return 0;
    float3 l = light.direction;
    float3 h = SafeNormalize(s.eye + l);
    float nl = dot(s.normal, l);
    float diffuse = smoothstep(_BandCenter - _BandWidth, _BandCenter + _BandWidth, nl);
    float lit = FaceTerm(s, l, diffuse);
    float3 radiance = light.color * light.distanceAttenuation * lerp(1, light.shadowAttenuation, _Receive);
    float rampU = lerp(nl * .5 + .5, lit, _FaceWeight);
    float4 ramp = SAMPLE_TEXTURE2D_LOD(_DiffuseRamp, sampler_LinearClamp, float2(saturate(rampU), _RampRow), 0);
    float3 rampTint = lerp(1.0.xxx, ramp.rgb * lerp(1, ramp.a, _RampAlpha), _RampWeight);
    float roundness = lerp(_DiffuseShape, 0, _FaceWeight);
    float3 base = lerp(s.shadowAlbedo, s.base, lit) * rampTint * lerp(1, saturate(nl), roundness);
    float nh = saturate(dot(s.glossNormal, h));
    float phong = pow(nh, lerp(_BroadPower, _NarrowPower, s.shine));
    float3 spec = phong * _SpecColor.rgb;
    if (_Anisotropy > 0)
    {
        float3 a = SafeNormalize(s.fiber + s.glossNormal * _LobeShift);
        float3 b = SafeNormalize(s.fiber + s.glossNormal * _SecondShift);
        float3 lobes = FiberSpec(a, h, _LobePower) * _SpecColor.rgb +
                       FiberSpec(b, h, _SecondPower) * _SecondGain * _SecondColor.rgb;
        spec = lerp(spec, lobes * lerp(1, 1 - s.edge, _FiberEdge), _Anisotropy);
    }
    if (_FabricLuster > 0)
    {
        // Project the half-vector onto the plane perpendicular to the thread direction.
        float3 planeH = SafeNormalize(h - s.fiber * dot(h, s.fiber));
        float sheen = pow(saturate(dot(s.glossNormal, planeH)), _FabricPower) * (1 + s.edge * _FabricFresnel);
        spec += sheen * _FabricLuster * _SpecColor.rgb;
    }
    float3 rs = SAMPLE_TEXTURE2D_LOD(_SpecRamp, sampler_LinearClamp, float2(nh, s.shine), 0).rgb;
    spec *= s.reflection * lerp(1.0.xxx, rs, _SpecRampWeight) * lerp(1.0.xxx, s.base, s.metal) * lit;
    return (base + spec) * radiance * strength * s.ao;
}
half4 NPRCameraOutput(float3 color, float opacity, float fog)
{
    // Additive light only attenuates with distance. The destination already contains the fog.
    float3 fogColor = _Surface == NPR_ADDITIVE ? 0.0.xxx : unity_FogColor.rgb;
    float3 radiance = MixFogColor(color * _Gain, fogColor, fog);
    return half4(TsukuyomiCameraColor(radiance), _Surface >= NPR_ALPHA ? opacity : 1);
}
half4 NPRFragment(NPRVaryings v, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
    NPRFrame f = NPRBasis(v, IS_FRONT_VFACE(facing, 1, -1));
    NPRSurface s = (NPRSurface)0;
    s.eye = GetWorldSpaceNormalizeViewDir(v.positionWS);
    float2 uv = v.uv;
    // Coverage must use the same UV as DepthOnly, DepthNormalsOnly, ShadowCaster and Contour.
    float4 tex = NPRBase(uv);
    NPRClip(tex);
    if (_Parallax != 0)
    {
        float radial = 1 - smoothstep(0, _EyeRadius, length(uv - _EyeCenter.xy));
        uv -= float2(dot(s.eye, f.t), dot(s.eye, f.b)) * _EyeRatio.xy * (_Parallax * radial);
        tex = NPRBase(uv);
    }
    s.uv = uv;
    float opacity = NPRAlpha(tex);
    s.base = _BaseColor.rgb * lerp(tex.rgb, 1.0.xxx, _TintOnly);
    if (_Surface == NPR_MULTIPLY)
        return half4(lerp(1.0.xxx, s.base, opacity), 0);
    if (_Unlit >= 1 && _EmissionPower <= 0 && _RimGain <= 0 && _EyeReflection <= 0 && !any(_EyeGlow.rgb))
        return NPRCameraOutput(s.base, opacity, v.vertexLightFog.w);

    float4 packed = SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, uv);
    float4 slopes = SAMPLE_TEXTURE2D(_NormalMap, sampler_BaseMap, uv);
    s.normal = NPRDecode(slopes, _NormalScale, false, f);
    s.glossNormal = NPRDecode(slopes, _SpecNormalScale, true, f);
    s.edge = 1 - saturate(dot(s.normal, s.eye));
    s.metal = saturate(_Metallic * lerp(1, NPRChannel(packed, _MetalChannel), _MaskWeight));
    s.reflection = _Specular * lerp(1, NPRChannel(packed, _SpecChannel), _MaskWeight * _MaskReflectance);
    float gloss = NPRChannel(packed, _GlossChannel);
    if (_InvertGloss > 0)
        gloss = 1 - gloss;
    s.shine = saturate(_Smoothness * lerp(1, gloss, _MaskWeight));
    s.ao = lerp(1, NPRChannel(packed, _AOChannel), _Occlusion * _MaskWeight);
    FaceBasis(s.faceForward, s.faceRight);
    s.faceMask = SAMPLE_TEXTURE2D(_FaceMask, sampler_BaseMap, uv);
    float sn, cs;
    sincos(radians(_FiberAngle), sn, cs);
    float2 strokeUV = uv * _StrokeST.xy + _StrokeST.zw;
    float pattern = NPRChannel(SAMPLE_TEXTURE2D(_StrokeMap, sampler_BaseMap, strokeUV), _StrokeChannel);
    float variation = pattern * 2 - 1;
    s.fiber = SafeNormalize(f.b * cs + f.t * sn + s.glossNormal * variation * _StrokeStrength);
    s.base = Chroma(s.base * (1 - pattern * _StrandShade), _StrandChroma);
    s.shadowAlbedo = Chroma(s.base, _ShadowSaturation) * _ShadowColor.rgb * _ShadowFloor;

    InputData inputData = (InputData)0;
    inputData.positionWS = v.positionWS;
    inputData.normalWS = s.normal;
    inputData.viewDirectionWS = s.eye;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(v.clip);
    bool transparent = _Surface >= NPR_ALPHA;
    inputData.shadowCoord = TransformWorldToShadowCoord(v.positionWS, transparent);
    Light key = GetMainLight(inputData.shadowCoord, v.positionWS, half4(1, 1, 1, 1), _Receive > 0, transparent);
    float3 color = s.base * (_Fill.rgb + max(SampleSH(s.normal), 0) * _Ambient * s.ao);
    color += Direct(s, key, _SunGain);
#if defined(_ADDITIONAL_LIGHTS)
    uint count = GetAdditionalLightsCount();
#if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS);
                lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        Light extra = TsukuyomiAdditionalLight(lightIndex, v.positionWS, half4(1, 1, 1, 1));
        color += Direct(s, extra, _Additional);
    }
#endif
    LIGHT_LOOP_BEGIN(count)
        Light extra = TsukuyomiAdditionalLight(lightIndex, v.positionWS, half4(1, 1, 1, 1));
        color += Direct(s, extra, _Additional);
    LIGHT_LOOP_END
#elif defined(_ADDITIONAL_LIGHTS_VERTEX)
    color += s.base * v.vertexLightFog.xyz * _Additional;
#endif
    float3 r = TransformWorldToViewDir(reflect(-s.eye, s.glossNormal));
    float2 capUV = saturate(.5 + .5 * r.xy * _MatcapScale);
    float3 reflection = SAMPLE_TEXTURE2D(_Matcap, sampler_LinearClamp, capUV).rgb * _MatcapTint.rgb;
    color += reflection * _MatcapGain * lerp(1, s.metal, _MatcapMetal);
    if (_FaceHighlightGain > 0)
    {
        float2 headUV = float2(dot(s.eye, s.faceRight), dot(s.eye, normalize(cross(s.faceForward, s.faceRight))));
        color += SAMPLE_TEXTURE2D(_FaceHighlight, sampler_BaseMap, uv + headUV * _HighlightShift.xy).rgb *
                 _FaceHighlightGain;
    }
    color = lerp(color, s.base, _Unlit);
    float eyeMask = NPRChannel(tex, _EyeMaskChannel);
    color += eyeMask * _EyeGlow.rgb + reflection * _EyeReflection;
    float3 emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_BaseMap, uv).rgb;
    color += _EmissionColor.rgb * _EmissionPower *
             lerp(emission, NPRChannel(packed, _EmissionChannel).xxx, _UsePackedEmission);
    float3 litRim = key.color * key.distanceAttenuation * saturate(dot(s.normal, key.direction)) *
                    lerp(1, key.shadowAttenuation, _Receive);
    if (!IsMatchingLightLayer(key, GetMeshRenderingLayer()))
        litRim = 0;
    color += _RimColor.rgb * pow(s.edge, _RimPower) * _RimGain * lerp(1.0.xxx, litRim, _RimLit);
    return NPRCameraOutput(max(color, 0), opacity, v.vertexLightFog.w);
}
#endif
