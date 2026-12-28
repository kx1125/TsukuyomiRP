Shader "Hidden/TsukuyomiRP/Sky Atmosphere"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareExposureTexture.hlsl"
        #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/SkyAtmosphere/AerialPerspective.hlsl"

        struct Interpolators
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        Interpolators Vertex(uint vertexID : SV_VertexID)
        {
            Interpolators o;
            o.positionCS = GetFullScreenTriangleVertexPosition(vertexID, UNITY_RAW_FAR_CLIP_VALUE);
            o.uv = GetFullScreenTriangleTexCoord(vertexID);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Sky"
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment SkyFragment
            #pragma multi_compile_fragment _ _EXPOSURE

            TEXTURE2D(_TsSkyRadiance);
            SAMPLER(sampler_TsSkyRadiance);
            TEXTURE2D(_TsSkyClouds);
            SAMPLER(sampler_TsSkyClouds);
            float4 _SkySun, _SkyMoon, _SkyView, _SkyDiscs, _SkyZenith, _SkyHorizon;
            float4 _SkySunlight, _SkyMoonlight, _SkyLunar;
            float _SkyHasClouds;
            float4 _SkyCloudPixelSize;

            float4 CloudAt(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_TsSkyClouds, sampler_TsSkyClouds, uv, 0);
            }

            // A longitude map is magnified by the perspective view. Restore contrast
            // lost to interpolation without ringing past zero or brightening clear sky.
            float4 SampleCloudLayer(float2 uv)
            {
                float4 center = CloudAt(uv);
                // A fixed texel radius subtends a much larger angle at the lower settings.
                float scale = saturate(rcp(2048 * _SkyCloudPixelSize.x));
                float2 stepUV = _SkyCloudPixelSize.xy * lerp(1.15, 1.75, scale);
                float4 broad = (CloudAt(uv + float2(stepUV.x, 0)) + CloudAt(uv - float2(stepUV.x, 0))
                    + CloudAt(uv + float2(0, stepUV.y)) + CloudAt(uv - float2(0, stepUV.y))) * 0.25;
                float4 delta = (center - broad) * lerp(0.64, 0.86, scale);
                float4 limit = 0.28 * float4(center.rgb, min(center.a, 1 - center.a));
                return center + clamp(delta, -limit, limit);
            }

            float StarHash(float3 p)
            {
                p = frac(p * float3(0.1031, 0.11369, 0.13787));
                p += dot(p, p.yzx + 19.19);
                return frac((p.x + p.y) * p.z);
            }

            float Stars(float3 dir)
            {
                float sn, cs;
                sincos(_SkyDiscs.w, sn, cs);
                dir.yz = mul(float2x2(cs, -sn, sn, cs), dir.yz);
                float3 p = dir * 148;
                float h = StarHash(floor(p));
                float radius = length(frac(p) - 0.5);
                float star = (1 - smoothstep(0.025, 0.235, radius)) * smoothstep(0.966, 1, h);
                return star * _SkyDiscs.z;
            }

            float LunarNoise(float2 p)
            {
                float2 q = floor(p);
                float2 f = frac(p);
                f = f * f * (3 - 2 * f);
                float a = StarHash(float3(q, 1));
                float b = StarHash(float3(q + float2(1, 0), 1));
                float c = StarHash(float3(q + float2(0, 1), 1));
                float d = StarHash(float3(q + 1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float MoonDisc(float3 dir)
            {
                float3 axis = abs(_SkyMoon.y) < 0.999 ? float3(0, 1, 0) : float3(0, 0, 1);
                float3 right = normalize(cross(axis, _SkyMoon.xyz));
                float3 up = cross(_SkyMoon.xyz, right);
                float2 p = float2(dot(dir, right), dot(dir, up)) / max(_SkyDiscs.y, 0.0001);
                float3 n = float3(p, sqrt(saturate(1 - dot(p, p))));
                float phase = smoothstep(-0.045, 0.045, dot(n, _SkyLunar.xyz));
                float2 uv = n.xy * (1.5 - 0.5 * n.z);
                float maria = 0.65 * LunarNoise(uv * 3.4) + 0.35 * LunarNoise(uv * 8.2);
                return phase * (2.9 + 2.1 * n.z) * lerp(0.38, 1, smoothstep(0.27, 0.59, maria));
            }

            float Disc(float distanceToCenter, float radius)
            {
                float aa = max(fwidth(distanceToCenter) * 0.57, 0.00004);
                return 1 - smoothstep(radius - aa, radius + aa, distanceToCenter);
            }

            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/SkyAtmosphere/SkyCelestial.hlsl"

            float4 SkyFragment(Interpolators i) : SV_Target
            {
                float3 view = mul((float3x3)UNITY_MATRIX_I_V,
                    mul(UNITY_MATRIX_I_P, ComputeClipSpacePosition(i.uv, 0.5)).xyz);
                float3 dir = unity_OrthoParams.w > 0.5 ? -UNITY_MATRIX_V[2].xyz : normalize(view);
                float3 sky = SAMPLE_TEXTURE2D_LOD(_TsSkyRadiance, sampler_TsSkyRadiance, TsSkyUV(dir), 0).rgb;
                float sunDistance = length(dir - _SkySun.xyz);
                float moonDistance = length(dir - _SkyMoon.xyz);
                float night = 1 - smoothstep(-0.24, -0.055, _SkySun.y);
                float visible = smoothstep(-0.004, 0.002, dir.y);
                float3 tint = lerp(_SkyHorizon.rgb, _SkyZenith.rgb, smoothstep(0, 0.55, max(dir.y, 0)));
                float moon;
                float3 bodies = TsCelestial(dir, sunDistance, moonDistance, night, moon);
                sky += Stars(dir) * night * smoothstep(0, 0.25, dir.y) * (1 - moon);
                sky += visible * tint * bodies;

                if (_SkyHasClouds > 1 || (_SkyHasClouds > 0 && dir.y > 0))
                {
                    float4 layer = SampleCloudLayer(_SkyHasClouds > 1 ? TsFlightUV(dir) : TsCloudUV(dir));
                    sky = sky * layer.a + layer.rgb;
                }
                return float4(ClampExposed(sky * GetPreExposureMultiplier()), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Aerial Perspective"
            ZTest Always
            ColorMask RGB
            Blend One SrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment AerialFragment
            #pragma multi_compile_fragment _ _EXPOSURE

            float4 AerialFragment(Interpolators i) : SV_Target
            {
                float raw = SampleSceneDepth(i.uv);
                if (raw == UNITY_RAW_FAR_CLIP_VALUE) return float4(0, 0, 0, 1);
                #if !UNITY_REVERSED_Z
                    raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                #endif
                float3 world = ComputeWorldSpacePosition(i.uv, raw, UNITY_MATRIX_I_VP);
                float3 delta = world - GetCameraPositionWS();
                float4 atmosphere = TsukuyomiAirOnly(delta);
                float4 c = TsCloudPrefix(delta);
                float3 L = c.rgb + c.a * atmosphere.rgb;
                return float4(ClampExposed(L * GetPreExposureMultiplier()),
                    c.a * (_TsukuyomiAerialParams.w > 0 ? 1 : atmosphere.a));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Froxel Fog"
            ZTest Always
            ColorMask RGB
            Blend One SrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment FroxelFragment
            #pragma multi_compile_fragment _ _EXPOSURE

            float4 FroxelFragment(Interpolators i) : SV_Target
            {
                float raw = SampleSceneDepth(i.uv);
                bool background = raw == UNITY_RAW_FAR_CLIP_VALUE;
                #if !UNITY_REVERSED_Z
                    raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                #endif
                // Avoid projecting a point at infinity. The sky already contains distant air.
                float3 ray = ComputeWorldSpacePosition(i.uv, background ? 0.5 : raw, UNITY_MATRIX_I_VP)
                    - GetCameraPositionWS();
                if (background) ray = normalize(ray) * _TsFroxelGrid.w;
                float4 fog = TsukuyomiFroxelSample(ray);
                return float4(ClampExposed(fog.rgb * GetPreExposureMultiplier()), fog.a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Aerial RGB Transmission"
            ZTest Always
            ColorMask RGB
            Blend Zero SrcColor
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment AirTransmissionFragment
            SAMPLER(sampler_TsukuyomiAirTransmission);
            float4 AirTransmissionFragment(Interpolators i) : SV_Target
            {
                float raw = SampleSceneDepth(i.uv);
                if (raw == UNITY_RAW_FAR_CLIP_VALUE) return 1;
                #if !UNITY_REVERSED_Z
                    raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                #endif
                float3 world = ComputeWorldSpacePosition(i.uv, raw, UNITY_MATRIX_I_VP);
                float3 uvw = TsAirUVW(world - GetCameraPositionWS());
                return float4(SAMPLE_TEXTURE3D_LOD(_TsukuyomiAirTransmission, sampler_TsukuyomiAirTransmission, uvw, 0).rgb, 1);
            }
            ENDHLSL
        }
    }
}
