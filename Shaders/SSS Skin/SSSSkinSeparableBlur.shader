Shader "Hidden/SSSSkin/SeparableBlur"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "SSSSkin Separable Blur"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Fragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/DenoiseUtils.hlsl"

            TEXTURE2D_X_FLOAT(_SSSSkinDepthTexture);
            TEXTURE2D_X(_SSSSkinNormalsTexture);
            TEXTURE2D_X(_SSSSkinMaskTexture);
            TEXTURE2D(NoiseTexture);
            SAMPLER(sampler_NoiseTexture);

            float4 _TexelOffsetScale;
            float4 _SSSSkinBlurColor;
            float _SSSSkinDepthTest;
            float _SSSSkinNormalTest;
            float _SSSSkinMaxDistance;
            float _SSSSkinRandomizedRotation;
            float _SSSSkinUseSharedDepthNormals;
            float DitherScale;
            float DitherIntensity;
            int _SSSSkinSampleCount;

            float2 RandN2(float2 pos, float2 random)
            {
                return frac(sin(dot(pos + random, float2(12.9898, 78.233))) * float2(43758.5453, 28001.8384));
            }

            float EdgeWeight(float centerDepth, float sampleDepth, float2 centerNormal, float2 sampleNormal, float sampleMask)
            {
                float depthPass = abs(sampleDepth - centerDepth) < max(_SSSSkinDepthTest, 0.00001);
                float normalXPass = abs(sampleNormal.x - centerNormal.x) < max(_SSSSkinNormalTest, 0.00001);
                float normalYPass = abs(sampleNormal.y - centerNormal.y) < max(_SSSSkinNormalTest, 0.00001);
                return depthPass * normalXPass * normalYPass * step(0.001, sampleMask);
            }

            float2 EncodeViewNormalStereoCompatible(float3 viewNormal)
            {
                const float kScale = 1.7777;
                float2 encodedNormal = viewNormal.xy / max(viewNormal.z + 1.0, 1e-4);
                encodedNormal /= kScale;
                return encodedNormal * 0.5 + 0.5;
            }

            float2 ComparableNormal(float3 normalWS)
            {
                float normalLength = length(normalWS);
                if (normalLength < 1e-4)
                    return 0.0.xx;

                normalWS /= normalLength;
                float3 normalVS = normalize(mul((float3x3)UNITY_MATRIX_V, normalWS));
                return EncodeViewNormalStereoCompatible(normalVS);
            }

            float2 SampleComparableNormal(float2 uv)
            {
                float3 normalWS = _SSSSkinUseSharedDepthNormals > 0.5
                    ? SampleSceneNormals(uv)
                    : SAMPLE_TEXTURE2D_X_LOD(_SSSSkinNormalsTexture, sampler_PointClamp, uv, 0).xyz;
                return ComparableNormal(normalWS);
            }

            float SampleLinearEyeDepth(float2 uv)
            {
                float rawDepth = _SSSSkinUseSharedDepthNormals > 0.5
                    ? SampleSceneDepth(uv)
                    : SAMPLE_TEXTURE2D_X_LOD(_SSSSkinDepthTexture, sampler_PointClamp, uv, 0).r;
                return IsPerspectiveProjection() ? LinearEyeDepth(rawDepth, _ZBufferParams) : LinearDepthToEyeDepth(rawDepth);
            }

            float SampleSkinMask(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X_LOD(_SSSSkinMaskTexture, sampler_PointClamp, uv, 0).r;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord.xy;
                float4 centerColor = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
                float centerMask = SampleSkinMask(uv);
                if (centerMask <= 0.001)
                    return centerColor;

                float centerDepth = SampleLinearEyeDepth(uv);
                if (centerDepth >= _SSSSkinMaxDistance) return centerColor;

                float2 scale = _TexelOffsetScale.xy * _BlitTexture_TexelSize.xy;
                scale *= IsPerspectiveProjection() ? 20.0 * rcp(max(centerDepth, 1e-4)) : 20.0;

                int sampleCount = max(_SSSSkinSampleCount, 2);
                float3 sssColor = max(_SSSSkinBlurColor.rgb, 1e-10);
                // Compare the effective footprint in lighting-buffer pixels.
                // A fixed UV cutoff incorrectly disables small radii at any distance.
                float2 pixelExtent = abs(scale) * _BlitTexture_TexelSize.zw;
                float pixelRadius = max(pixelExtent.x, pixelExtent.y) * max(sssColor.r, max(sssColor.g, sssColor.b));
                if (pixelRadius <= 0.25)
                    return centerColor;

                // k = 0 is the same accepted centre tap on both sides.
                float2 centerNormal = SampleComparableNormal(uv);
                float3 blurred = centerColor.rgb;
                float3 weightSum = 1.0;
                float2 rotationNoise = 0;
                if (_SSSSkinRandomizedRotation > 0.5)
                {
                    float ditherScale = max(DitherScale, 0.0);
                    float2 random = RandN2(1.0.xx, SAMPLE_TEXTURE2D_LOD(NoiseTexture, sampler_NoiseTexture, uv + ditherScale.xx * _Time.xx, 0).xy);
                    rotationNoise = SAMPLE_TEXTURE2D_LOD(NoiseTexture, sampler_NoiseTexture, uv * ditherScale - random, 0).xy * 2.0 - 1.0;
                }

                [loop]
                for (int k = 1; k < sampleCount; k++)
                {
                    float stepValue = (float)k / sampleCount;
                    float2 offset = stepValue * scale;

                    if (_SSSSkinRandomizedRotation > 0.5)
                    {
                        float2 uf = saturate(uv + offset), ub = saturate(uv - offset);
                        float edge = EdgeWeight(centerDepth, SampleLinearEyeDepth(uf), centerNormal, SampleComparableNormal(uf), SampleSkinMask(uf))
                            * EdgeWeight(centerDepth, SampleLinearEyeDepth(ub), centerNormal, SampleComparableNormal(ub), SampleSkinMask(ub));
                        float2 rotatedOffset = mul(offset, float2x2(rotationNoise.x, rotationNoise.y, -rotationNoise.y, rotationNoise.x));
                        offset = lerp(offset, rotatedOffset, saturate(DitherIntensity) * edge);
                    }

                    float2 uvForward = saturate(uv + offset);
                    float2 uvBackward = saturate(uv - offset);

                    // Test and read the same lighting pixel. A hardware bilinear
                    // fetch otherwise imports colour from behind a rejected edge.
                    uvForward = (floor(uvForward * _BlitTexture_TexelSize.zw) + 0.5) * _BlitTexture_TexelSize.xy;
                    uvBackward = (floor(uvBackward * _BlitTexture_TexelSize.zw) + 0.5) * _BlitTexture_TexelSize.xy;
                    float2 normalForward = SampleComparableNormal(uvForward);
                    float2 normalBackward = SampleComparableNormal(uvBackward);
                    float depthForward = SampleLinearEyeDepth(uvForward);
                    float depthBackward = SampleLinearEyeDepth(uvBackward);
                    float maskForward = SampleSkinMask(uvForward);
                    float maskBackward = SampleSkinMask(uvBackward);

                    float edgeForward = EdgeWeight(centerDepth, depthForward, centerNormal, normalForward, maskForward);
                    float edgeBackward = EdgeWeight(centerDepth, depthBackward, centerNormal, normalBackward, maskBackward);

                    float3 weight = DenoiseGaussianWeight(stepValue / sssColor);
                    float3 weightForward = weight * edgeForward;
                    float3 weightBackward = weight * edgeBackward;

                    float3 colorForward = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uvForward, 0).rgb;
                    float3 colorBackward = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uvBackward, 0).rgb;

                    blurred += colorForward * weightForward * 0.5;
                    blurred += colorBackward * weightBackward * 0.5;
                    weightSum += (weightForward + weightBackward) * 0.5;
                }

                return half4(blurred / weightSum, centerColor.a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
