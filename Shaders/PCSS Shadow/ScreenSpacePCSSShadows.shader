Shader "Hidden/Tsukuyomi/ScreenSpacePCSSShadows"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE

        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/EntityLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/ImageBasedLighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

        #define TSUKUYOMI_PCSS_DISK_SAMPLE_COUNT 64

        TEXTURE2D_X(_TsukuyomiPenumbraMaskTex);
        TEXTURE2D_X(_ContactShadowMap);
        TEXTURE2D_X(_TsukuyomiBaseScreenSpaceShadowmapTexture);
        float4 _TsukuyomiPenumbraMaskTex_TexelSize;
        float4 _TsukuyomiColorAttachmentTexelSize;
        float4 _TsukuyomiMainAtlasSize;

        float _TsukuyomiEnablePCSS;
        float _TsukuyomiEnableMainLightShadow;
        float _TsukuyomiPcssFindBlockerSampleCount;
        float _TsukuyomiPcssPcfSampleCount;
        float _TsukuyomiPcssAngularDiameter;
        float _TsukuyomiPcssBlockerSearchAngularDiameter;
        float _TsukuyomiPcssMinFilterMaxAngularDiameter;
        float _TsukuyomiPcssMaxPenumbraSize;
        float _TsukuyomiPcssMaxSamplingDistance;
        float _TsukuyomiPcssMinFilterSizeTexels;

        #define TSUKUYOMI_MAX_PER_OBJECT_SHADOW_COUNT 16

        #if UNITY_REVERSED_Z
            #define TSUKUYOMI_Z_OFFSET_DIRECTION 1.0
        #else
            #define TSUKUYOMI_Z_OFFSET_DIRECTION (-1.0)
        #endif

        TEXTURE2D_SHADOW(_PerObjSceneShadowMap);
        SAMPLER_CMP(sampler_PerObjSceneShadowMap);
        float _TsukuyomiEnablePerObjectShadow;
        int _PerObjSceneShadowCount;
        float4x4 _PerObjSceneShadowMatrices[TSUKUYOMI_MAX_PER_OBJECT_SHADOW_COUNT];
        float4 _PerObjSceneShadowMapRects[TSUKUYOMI_MAX_PER_OBJECT_SHADOW_COUNT];
        float4 _PerObjSceneShadowMapSize;
        float4 _PerObjShadowBiases[TSUKUYOMI_MAX_PER_OBJECT_SHADOW_COUNT];
        float4 _PerObjShadowPcssParams0[TSUKUYOMI_MAX_PER_OBJECT_SHADOW_COUNT];
        float4 _PerObjShadowPcssParams1[TSUKUYOMI_MAX_PER_OBJECT_SHADOW_COUNT];
        float4 _PerObjShadowPcssProjs[TSUKUYOMI_MAX_PER_OBJECT_SHADOW_COUNT];
        static const float2 TsukuyomiPenumbraOffsets[4] =
        {
            float2(-1.0, 1.0),
            float2(1.0, 1.0),
            float2(-1.0, -1.0),
            float2(1.0, -1.0)
        };

        static const float2 TsukuyomiPcssDisk[TSUKUYOMI_PCSS_DISK_SAMPLE_COUNT] =
        {
            float2(1, 0),
            float2(-0.7373689, 0.6754903),
            float2(0.08742572, -0.996171),
            float2(0.6084389, 0.7936008),
            float2(-0.9847135, -0.174182),
            float2(0.8437553, -0.5367281),
            float2(-0.2596043, 0.9657151),
            float2(-0.460907, -0.8874484),
            float2(0.9393213, 0.3430386),
            float2(-0.9243456, 0.3815564),
            float2(0.423846, -0.9057343),
            float2(0.2992839, 0.9541641),
            float2(-0.8652112, -0.5014076),
            float2(0.9766758, -0.2147194),
            float2(-0.5751294, 0.8180624),
            float2(-0.1285107, -0.9917081),
            float2(0.764649, 0.644447),
            float2(-0.9991461, 0.04131783),
            float2(0.7088294, -0.7053799),
            float2(-0.04619145, 0.9989326),
            float2(-0.6407092, -0.7677837),
            float2(0.9910694, 0.133347),
            float2(-0.8208583, 0.5711319),
            float2(0.2194814, -0.9756167),
            float2(0.4971809, 0.8676469),
            float2(-0.9526928, -0.303935),
            float2(0.9077911, -0.4194225),
            float2(-0.3860611, 0.9224732),
            float2(-0.3384523, -0.9409836),
            float2(0.8851894, 0.4652308),
            float2(-0.96697, 0.2548902),
            float2(0.5408377, -0.8411269),
            float2(0.1693762, 0.9855515),
            float2(-0.7906232, -0.612303),
            float2(0.9965857, -0.08256509),
            float2(-0.6790793, 0.7340649),
            float2(0.004878277, -0.9999881),
            float2(0.6718852, 0.7406553),
            float2(-0.9957327, -0.09228428),
            float2(0.7965594, -0.6045602),
            float2(-0.1789836, 0.9838521),
            float2(-0.5326056, -0.8463636),
            float2(0.9644372, 0.2643122),
            float2(-0.8896863, 0.4565723),
            float2(0.3476168, -0.9376367),
            float2(0.3770427, 0.9261959),
            float2(-0.9036559, -0.4282594),
            float2(0.9556128, -0.2946256),
            float2(-0.5056224, 0.8627549),
            float2(-0.2099524, -0.9777116),
            float2(0.8152471, 0.5791133),
            float2(-0.9923232, 0.1236713),
            float2(0.6481695, -0.7614961),
            float2(0.03644322, 0.9993357),
            float2(-0.7019137, -0.712262),
            float2(0.9986954, 0.05106397),
            float2(-0.7709001, 0.6369561),
            float2(0.1381801, -0.9904071),
            float2(0.5671207, 0.8236347),
            float2(-0.9745344, -0.2242381),
            float2(0.870062, -0.4929423),
            float2(-0.3085789, 0.9511988),
            float2(-0.4149891, -0.9098264),
            float2(0.9205789, 0.3905566)
        };

        float SampleRawMainLightShadow(float4 shadowCoord)
        {
            return SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, shadowCoord.xyz);
        }

        float SampleMainLightShadowWithStrength(float4 shadowCoord)
        {
            if (BEYOND_SHADOW_FAR(shadowCoord))
                return 1.0;

            return LerpWhiteTo(SampleRawMainLightShadow(shadowCoord), GetMainLightShadowParams().x);
        }

        float2 RotateSample(float2 sample, float2 jitter)
        {
            return float2(sample.x * jitter.y + sample.y * jitter.x,
                          sample.x * -jitter.x + sample.y * jitter.y);
        }

        float2 SampleJitter(float2 positionCS)
        {
            float angle = InterleavedGradientNoise(positionCS, 0) * TWO_PI;
            return float2(sin(angle), cos(angle));
        }

        float RawShadowDepth(float2 uv)
        {
            return SAMPLE_TEXTURE2D_LOD(_MainLightShadowmapTexture, sampler_LinearClamp, uv, 0).r;
        }

        float EstimateBaseRadius(float receiverDepth)
        {
            float texelRadius = max(_TsukuyomiMainAtlasSize.x, _TsukuyomiMainAtlasSize.y) * max(1.0, _TsukuyomiPcssMinFilterSizeTexels);
            float blockerAngle = max(_TsukuyomiPcssBlockerSearchAngularDiameter, _TsukuyomiPcssAngularDiameter);
            float angularRadius = tan(0.5 * radians(blockerAngle)) * max(0.0001, _TsukuyomiPcssMaxSamplingDistance);
            float depthScale = UNITY_REVERSED_Z ? (1.0 - receiverDepth) : receiverDepth;
            return max(texelRadius, angularRadius * saturate(depthScale));
        }

        float FindAverageBlocker(float4 shadowCoord, float4 limits, float searchRadius, float2 jitter, int sampleCount)
        {
            float depthSum = 0.0;
            float depthCount = 0.0;
            float sampleCountInv = rcp((float)sampleCount);

            [loop]
            for (int i = 0; i < sampleCount && i < TSUKUYOMI_PCSS_DISK_SAMPLE_COUNT; ++i)
            {
                float sampleDist = (float)i * sampleCountInv;
                sampleDist = sampleDist * sampleDist * sampleDist;
                float2 uv = shadowCoord.xy + RotateSample(TsukuyomiPcssDisk[i], jitter) * sampleDist * searchRadius;

                if (any(uv < limits.xy) || any(uv > limits.zw))
                    continue;

                float sampleDepth = RawShadowDepth(uv);
                if (COMPARE_DEVICE_DEPTH_CLOSER(sampleDepth, shadowCoord.z))
                {
                    depthSum += sampleDepth;
                    depthCount += 1.0;
                }
            }

            return depthCount > 0.0 ? depthSum / depthCount : 0.0;
        }

        float FilterShadow(float4 shadowCoord, float4 limits, float filterRadius, float2 jitter, int sampleCount)
        {
            float sum = 0.0;
            float count = 0.0;
            float sampleCountInv = rcp((float)sampleCount);
            float sampleBias = 0.5 * sampleCountInv;

            [loop]
            for (int i = 0; i < sampleCount && i < TSUKUYOMI_PCSS_DISK_SAMPLE_COUNT; ++i)
            {
                float sampleDist = sqrt((float)i * sampleCountInv + sampleBias);
                float2 uv = shadowCoord.xy + RotateSample(TsukuyomiPcssDisk[i], jitter) * sampleDist * filterRadius;

                if (any(uv < limits.xy) || any(uv > limits.zw))
                    continue;

                sum += SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, float3(uv, shadowCoord.z));
                count += 1.0;
            }

            return count > 0.0 ? sum / count : 1.0;
        }

        float SampleMainLightPCSS(float4 shadowCoord, float4 limits, float2 positionCS)
        {
            if (BEYOND_SHADOW_FAR(shadowCoord))
                return 1.0;

            int blockerSamples = clamp((int)_TsukuyomiPcssFindBlockerSampleCount, 1, TSUKUYOMI_PCSS_DISK_SAMPLE_COUNT);
            int pcfSamples = clamp((int)_TsukuyomiPcssPcfSampleCount, 1, TSUKUYOMI_PCSS_DISK_SAMPLE_COUNT);
            float2 jitter = SampleJitter(positionCS);

            float searchRadius = EstimateBaseRadius(shadowCoord.z);
            float avgBlockerDepth = FindAverageBlocker(shadowCoord, limits, searchRadius, jitter, blockerSamples);

            float texelRadius = max(_TsukuyomiMainAtlasSize.x, _TsukuyomiMainAtlasSize.y) * max(1.0, _TsukuyomiPcssMinFilterSizeTexels);
            float filterRadius = texelRadius;
            if (avgBlockerDepth > 0.0)
            {
                float blockerDistance = abs(shadowCoord.z - avgBlockerDepth);
                float penumbra = saturate(blockerDistance / max(0.0001, _TsukuyomiPcssMaxSamplingDistance));
                float angularFilter = tan(0.5 * radians(max(_TsukuyomiPcssMinFilterMaxAngularDiameter, _TsukuyomiPcssAngularDiameter)));
                filterRadius = max(texelRadius, penumbra * angularFilter * max(0.0, _TsukuyomiPcssMaxPenumbraSize));
            }

            return LerpWhiteTo(FilterShadow(shadowCoord, limits, filterRadius, jitter, pcfSamples), GetMainLightShadowParams().x);
        }

        bool PerObjectShadowCoordInRect(float4 shadowCoord, float4 rect)
        {
            // Four pixels are scissored away on every side. Include the comparison footprint.
            float2 inset = 4.5 * _PerObjSceneShadowMapSize.xy;
            return all(shadowCoord.xy >= rect.xz + inset) && all(shadowCoord.xy <= rect.yw - inset);
        }

        float SamplePerObjectHardShadow(int shadowIndex, float4 shadowCoord)
        {
            float4 rect = _PerObjSceneShadowMapRects[shadowIndex];
            if (!PerObjectShadowCoordInRect(shadowCoord, rect) || BEYOND_SHADOW_FAR(shadowCoord))
                return 1.0;

            float shadow = SAMPLE_TEXTURE2D_SHADOW(_PerObjSceneShadowMap, sampler_PerObjSceneShadowMap, shadowCoord.xyz);
            return LerpWhiteTo(shadow, GetMainLightShadowParams().x);
        }

        float PerObjectRawShadowDepth(float2 uv)
        {
            return SAMPLE_TEXTURE2D_LOD(_PerObjSceneShadowMap, sampler_LinearClamp, uv, 0).r;
        }

        float BlockerSearchRadius(float receiverDepth, float depthToRadialScale, float maxSampleDepthDistance, float minFilterRadius)
        {
        #if UNITY_REVERSED_Z
            return max(min(1.0 - receiverDepth, maxSampleDepthDistance) * depthToRadialScale, minFilterRadius);
        #else
            return max(min(receiverDepth, maxSampleDepthDistance) * depthToRadialScale, minFilterRadius);
        #endif
        }

        float2 ComputeFindBlockerSampleOffset(float searchRadius, int sampleIndex, float sampleCountInv, float2 jitter, float2 atlasScale, out float sampleDistNorm)
        {
            sampleDistNorm = (float)sampleIndex * sampleCountInv;
            float2 offset = RotateSample(TsukuyomiPcssDisk[sampleIndex] * sampleDistNorm, jitter);
            return offset * searchRadius * atlasScale;
        }

        float2 ComputePcfSampleOffset(float filterSize, float samplingFilterSize, int sampleIndex, float sampleCountInv, float sampleBias, float2 jitter, float2 atlasScale, float radialToDepthScale, float maxPcssOffset, out float zOffset)
        {
            float sampleDistNorm = sqrt((float)sampleIndex * sampleCountInv + sampleBias);
            float2 offset = RotateSample(TsukuyomiPcssDisk[sampleIndex] * sampleDistNorm, jitter);
            zOffset = min(filterSize * sampleDistNorm * radialToDepthScale, maxPcssOffset) * TSUKUYOMI_Z_OFFSET_DIRECTION;
            return offset * samplingFilterSize * atlasScale;
        }

        float FindPerObjectBlocker(float4 shadowCoord, float searchRadius, float2 jitter, float2 minCoord, float2 maxCoord, float2 atlasScale, float minFilterRadius, float minFilterRadialToDepthScale, float blockerRadialToDepthScale)
        {
            float depthSum = 0.0;
            float depthCount = 0.0;
            int sampleCount = clamp((int)_TsukuyomiPcssFindBlockerSampleCount, 1, TSUKUYOMI_PCSS_DISK_SAMPLE_COUNT);
            float sampleCountInv = rcp((float)sampleCount);

            [loop]
            for (int i = 0; i < sampleCount && i < TSUKUYOMI_PCSS_DISK_SAMPLE_COUNT; ++i)
            {
                float sampleDistNorm;
                float2 uv = shadowCoord.xy + ComputeFindBlockerSampleOffset(searchRadius, i, sampleCountInv, jitter, atlasScale, sampleDistNorm);
                if (any(uv < minCoord) || any(uv > maxCoord))
                    continue;

                float radialOffset = searchRadius * sampleDistNorm;
                float zOffset = radialOffset * (radialOffset < minFilterRadius ? minFilterRadialToDepthScale : blockerRadialToDepthScale);
                float receiverDepth = shadowCoord.z + TSUKUYOMI_Z_OFFSET_DIRECTION * zOffset;
                float sampleDepth = PerObjectRawShadowDepth(uv);
                if (COMPARE_DEVICE_DEPTH_CLOSER(sampleDepth, receiverDepth))
                {
                    depthSum += sampleDepth;
                    depthCount += 1.0;
                }
            }

            return depthCount > Eps_float() ? depthSum / depthCount : 0.0;
        }

        float EstimatePerObjectPenumbra(float receiverDepth, float avgBlockerDepth, float depthToRadialScale, float maxSampleDepthDistance, float minFilterRadius, out float filterSize, out float blockerDistance)
        {
            if (avgBlockerDepth < Eps_float())
            {
                filterSize = 0.0;
                blockerDistance = 0.0;
                return 0.0;
            }

            blockerDistance = min(abs(avgBlockerDepth - receiverDepth) * 0.9, maxSampleDepthDistance);
            filterSize = blockerDistance * depthToRadialScale;
            return max(filterSize, minFilterRadius);
        }

        float FilterPerObjectPCSS(float4 shadowCoord, float samplingFilterSize, float filterSize, float2 jitter, float2 minCoord, float2 maxCoord, float2 atlasScale, float radialToDepthScale, float maxPcssOffset)
        {
            float sum = 0.0;
            float count = 0.0;
            int sampleCount = clamp((int)_TsukuyomiPcssPcfSampleCount, 1, TSUKUYOMI_PCSS_DISK_SAMPLE_COUNT);
            float sampleCountInv = rcp((float)sampleCount);
            float sampleBias = 0.5 * sampleCountInv;

            [loop]
            for (int i = 0; i < sampleCount && i < TSUKUYOMI_PCSS_DISK_SAMPLE_COUNT; ++i)
            {
                float zOffset;
                float2 uv = shadowCoord.xy + ComputePcfSampleOffset(filterSize, samplingFilterSize, i, sampleCountInv, sampleBias, jitter, atlasScale, radialToDepthScale, maxPcssOffset, zOffset);
                if (any(uv < minCoord) || any(uv > maxCoord))
                    continue;

                sum += SAMPLE_TEXTURE2D_SHADOW(_PerObjSceneShadowMap, sampler_PerObjSceneShadowMap, float3(uv, shadowCoord.z + zOffset));
                count += 1.0;
            }

            return count > 0.0 ? sum / count : 1.0;
        }

        float SamplePerObjectPCSS(int shadowIndex, float4 shadowCoord, float2 positionCS)
        {
            float4 rect = _PerObjSceneShadowMapRects[shadowIndex];
            if (!PerObjectShadowCoordInRect(shadowCoord, rect) || BEYOND_SHADOW_FAR(shadowCoord))
                return 1.0;

            float2 minCoord = float2(rect.x, rect.z);
            float2 maxCoord = float2(rect.y, rect.w);
            float2 atlasScale = max(maxCoord - minCoord, Eps_float());
            float4 pcss0 = _PerObjShadowPcssParams0[shadowIndex];
            float4 pcss1 = _PerObjShadowPcssParams1[shadowIndex];
            float4 proj = _PerObjShadowPcssProjs[shadowIndex];
            float minFilterRadius = (_PerObjSceneShadowMapSize.x / atlasScale.x) * max(0.0, pcss1.x);
            float maxPcssOffset = max(0.0, pcss0.w * abs(proj.z));
            float maxSampleDepthDistance = max(0.0, pcss0.z * abs(proj.z));
            float2 jitter = SampleJitter(positionCS);
            // Preserve the full viewport for radius conversion, then inset only the legal taps.
            atlasScale.y *= abs(proj.y) / max(abs(proj.x), Eps_float());
            minCoord += 4.5 * _PerObjSceneShadowMapSize.xy;
            maxCoord -= 4.5 * _PerObjSceneShadowMapSize.xy;

            float searchRadius = BlockerSearchRadius(shadowCoord.z, max(0.0, pcss0.x), maxSampleDepthDistance, minFilterRadius);
            float avgBlockerDepth = FindPerObjectBlocker(shadowCoord, searchRadius, jitter, minCoord, maxCoord, atlasScale, minFilterRadius, pcss1.y, pcss1.z);

            float filterSize;
            float blockerDistance;
            float samplingFilterSize = EstimatePerObjectPenumbra(shadowCoord.z, avgBlockerDepth, max(0.0, pcss0.x), maxSampleDepthDistance, minFilterRadius, filterSize, blockerDistance);
            if (samplingFilterSize <= Eps_float())
                return 1.0;

            maxPcssOffset = min(maxPcssOffset, blockerDistance * 0.25);
            return LerpWhiteTo(FilterPerObjectPCSS(shadowCoord, samplingFilterSize, filterSize, jitter, minCoord, maxCoord, atlasScale, pcss1.y, maxPcssOffset), GetMainLightShadowParams().x);
        }
        float SamplePerObjectScreenShadow(float3 positionWS, float2 positionCS, bool enablePcss, float penumbraMask)
        {
            if (_TsukuyomiEnablePerObjectShadow < 0.5 || _PerObjSceneShadowCount <= 0)
                return 1.0;

            float shadow = 1.0;
            int count = min(_PerObjSceneShadowCount, TSUKUYOMI_MAX_PER_OBJECT_SHADOW_COUNT);
            [loop]
            for (int i = 0; i < count; ++i)
            {
                // URP applies bias in the caster pass. The receiver uses the unmodified position.
                float4 shadowCoord = mul(_PerObjSceneShadowMatrices[i], float4(positionWS, 1.0));
                float sample = enablePcss && penumbraMask > Eps_float()
                    ? SamplePerObjectPCSS(i, shadowCoord, positionCS)
                    : SamplePerObjectHardShadow(i, shadowCoord);
                shadow = min(shadow, sample);
            }

            return shadow;
        }
        float4 LoadWorldAndShadow(float2 uv, out float3 positionWS, out float4 limits, out bool valid)
        {
            float depth = SampleSceneDepth(uv);
            valid = depth != UNITY_RAW_FAR_CLIP_VALUE;
#if !UNITY_REVERSED_Z
            depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
#endif
            positionWS = ComputeWorldSpacePosition(uv, depth, unity_MatrixInvVP);
            uint index = 0;
            float2 first = 0.0, extent = 1.0;
#if defined(_MAIN_LIGHT_SHADOWS_CASCADE)
            index = (uint)ComputeCascadeIndex(positionWS);
            // ShadowUtils packs two columns. A two-cascade atlas has just one row.
            extent = float2(0.5, min(1.0, 0.5 * _TsukuyomiMainAtlasSize.z * _TsukuyomiMainAtlasSize.y));
            first = float2(index & 1u, index >> 1u) * extent;
#endif
            float2 inset = 0.5 * _TsukuyomiMainAtlasSize.xy;
            limits = float4(first + inset, first + extent - inset);
            float3 coord = mul(_MainLightWorldToShadow[min(index, 4u)], float4(positionWS, 1.0)).xyz;
            if (!valid || index >= 4u || any(coord.xy < first) || any(coord.xy > first + extent))
                return 0.0;
            return float4(clamp(coord.xy, limits.xy, limits.zw), coord.z, 1.0);
        }

        float PCSSPenumbraMaskFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

            float shadowAttenuation = 0.0;

            [unroll]
            for (int i = 0; i < 4; ++i)
            {
                float2 stepUV = _TsukuyomiColorAttachmentTexelSize.xy;
                float2 uv = clamp(input.texcoord.xy + TsukuyomiPenumbraOffsets[i] * stepUV * 10.0, 0.5 * stepUV, 1.0 - 0.5 * stepUV);
                float3 positionWS;
                float4 limits;
                bool valid;
                float4 shadowCoord = LoadWorldAndShadow(uv, positionWS, limits, valid);
                float main = BEYOND_SHADOW_FAR(shadowCoord) ? 1.0 : SampleRawMainLightShadow(shadowCoord);
                float perObject = SamplePerObjectScreenShadow(positionWS, uv * _TsukuyomiColorAttachmentTexelSize.zw, false, 1.0);
                shadowAttenuation += valid ? 0.25 * min(main, perObject) : 0.25;
            }

            return shadowAttenuation > 1.0 - Eps_float() ? 0.0 : 1.0;
        }

        float PCSSBlurHorizontalFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

            float texelSize = _TsukuyomiPenumbraMaskTex_TexelSize.x * 2.0;
            float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);

            float m0 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - float2(texelSize * 4.0, 0.0)).r;
            float m1 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - float2(texelSize * 3.0, 0.0)).r;
            float m2 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - float2(texelSize * 2.0, 0.0)).r;
            float m3 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - float2(texelSize * 1.0, 0.0)).r;
            float m4 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).r;
            float m5 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(texelSize * 1.0, 0.0)).r;
            float m6 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(texelSize * 2.0, 0.0)).r;
            float m7 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(texelSize * 3.0, 0.0)).r;
            float m8 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(texelSize * 4.0, 0.0)).r;

            return m0 * 0.01621622 + m1 * 0.05405405 + m2 * 0.12162162 + m3 * 0.19459459
                + m4 * 0.22702703
                + m5 * 0.19459459 + m6 * 0.12162162 + m7 * 0.05405405 + m8 * 0.01621622;
        }

        float PCSSBlurVerticalFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

            float texelSize = _TsukuyomiPenumbraMaskTex_TexelSize.y;
            float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);

            float m0 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - float2(0.0, texelSize * 3.23076923)).r;
            float m1 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - float2(0.0, texelSize * 1.38461538)).r;
            float m2 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).r;
            float m3 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(0.0, texelSize * 1.38461538)).r;
            float m4 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(0.0, texelSize * 3.23076923)).r;

            return m0 * 0.07027027 + m1 * 0.31621622
                + m2 * 0.22702703
                + m3 * 0.31621622 + m4 * 0.07027027;
        }

        half4 ScreenSpacePCSSFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

            float3 positionWS;
            float4 limits;
            bool valid;
            float4 shadowCoord = LoadWorldAndShadow(input.texcoord.xy, positionWS, limits, valid);
            if (!valid)
                return 1.0;

            float penumbraMask = SAMPLE_TEXTURE2D_X(_TsukuyomiPenumbraMaskTex, sampler_LinearClamp, UnityStereoTransformScreenSpaceTex(input.texcoord)).r;
            float attenuation = 1.0;
            if (_TsukuyomiEnableMainLightShadow > 0.5)
            {
                attenuation = (_TsukuyomiEnablePCSS > 0.5 && penumbraMask > Eps_float())
                    ? SampleMainLightPCSS(shadowCoord, limits, input.positionCS.xy)
                    : SampleMainLightShadowWithStrength(shadowCoord);
            }

            attenuation = min(attenuation, SamplePerObjectScreenShadow(positionWS, input.positionCS.xy, _TsukuyomiEnablePCSS > 0.5, penumbraMask));

#ifdef _CONTACT_SHADOWS
            float contactShadow = 1.0 - LOAD_TEXTURE2D_X(_ContactShadowMap, input.positionCS.xy).r;
            attenuation = min(attenuation, contactShadow);
#endif

            return half4(attenuation, attenuation, attenuation, attenuation);
        }

        half4 ContactShadowCompositeFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

            float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);
            float attenuation = (_TsukuyomiEnableMainLightShadow > 0.5)
                ? SAMPLE_TEXTURE2D_X(_TsukuyomiBaseScreenSpaceShadowmapTexture, sampler_PointClamp, uv).r
                : 1.0;

            float deviceDepth = SampleSceneDepth(input.texcoord.xy);
            if (deviceDepth != UNITY_RAW_FAR_CLIP_VALUE && _TsukuyomiEnablePerObjectShadow > 0.5)
            {
#if !UNITY_REVERSED_Z
                deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, deviceDepth);
#endif
                float3 positionWS = ComputeWorldSpacePosition(input.texcoord.xy, deviceDepth, unity_MatrixInvVP);
                attenuation = min(attenuation, SamplePerObjectScreenShadow(positionWS, input.positionCS.xy, false, 1.0));
            }
#ifdef _CONTACT_SHADOWS
            float contactShadow = 1.0 - LOAD_TEXTURE2D_X(_ContactShadowMap, input.positionCS.xy).r;
            attenuation = min(attenuation, contactShadow);
#endif

            return half4(attenuation, attenuation, attenuation, attenuation);
        }

        ENDHLSL

        Pass
        {
            Name "Tsukuyomi PCSS Penumbra Mask"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma vertex Vert
            #pragma fragment PCSSPenumbraMaskFrag
            ENDHLSL
        }

        Pass
        {
            Name "Tsukuyomi PCSS Penumbra Blur Horizontal"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment PCSSBlurHorizontalFrag
            ENDHLSL
        }

        Pass
        {
            Name "Tsukuyomi PCSS Penumbra Blur Vertical"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment PCSSBlurVerticalFrag
            ENDHLSL
        }

        Pass
        {
            Name "Tsukuyomi Screen Space PCSS Shadows"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma multi_compile _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _CONTACT_SHADOWS
            #pragma vertex Vert
            #pragma fragment ScreenSpacePCSSFrag
            ENDHLSL
        }
        Pass
        {
            Name "Tsukuyomi Contact Shadow Composite"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma multi_compile_fragment _ _CONTACT_SHADOWS
            #pragma vertex Vert
            #pragma fragment ContactShadowCompositeFrag
            ENDHLSL
        }
    }
}













