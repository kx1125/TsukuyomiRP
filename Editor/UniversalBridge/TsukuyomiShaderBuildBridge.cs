using System;
using System.Collections.Generic;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace UnityEditor.Rendering.Universal
{
    // Compiled in URP Editor so the build uses the same renderer capabilities as its stripper.
    public static class TsukuyomiShaderBuildBridge
    {
        public static void IncludeScreenSpacePasses(Func<ScriptableRendererFeature, (bool ao, bool shadows)> requirements)
        {
            if (!ShaderBuildPreprocessor.s_StripUnusedVariants)
                return;

            var assets = new List<UniversalRenderPipelineAsset>();
            if (!EditorUserBuildSettings.activeBuildTarget.TryGetRenderPipelineAssets(assets))
                return;

            var supported = ShaderBuildPreprocessor.supportedFeaturesList;
            var rendererMasks = new List<ShaderFeatures>();
            var nativeAO = new List<ScreenSpaceAmbientOcclusionSettings>();
            foreach (var pipeline in assets)
            {
                if (!pipeline)
                    continue;

                rendererMasks.Clear();
                nativeAO.Clear();
                var asset = pipeline;
                ShaderBuildPreprocessor.GetSupportedShaderFeaturesFromAsset(
                    ref asset, ref rendererMasks, ref nativeAO, true, out _, out _, out _);

                // URP emits one mask per non-null renderer, even when a renderer is listed twice.
                int index = 0;
                foreach (var renderer in pipeline.m_RendererDataList)
                {
                    if (!renderer)
                        continue;

                    ShaderFeatures mask = rendererMasks[index++];
                    ShaderFeatures extra = ShaderFeatures.None;
                    foreach (var feature in renderer.rendererFeatures)
                    {
                        if (!feature || !feature.isActive)
                            continue;

                        var passes = requirements(feature);
                        if (passes.ao)
                            extra |= ShaderFeatures.ScreenSpaceOcclusion | ShaderFeatures.ScreenSpaceOcclusionAfterOpaque;
                        if (passes.shadows && (mask & ShaderFeatures.MainLightShadows) != 0)
                            extra |= ShaderFeatures.ScreenSpaceShadows;
                    }

                    // Preserve URP's original mask for cameras that skip the effect.
                    if (extra != ShaderFeatures.None && !supported.Contains(mask | extra))
                        supported.Add(mask | extra);
                }
            }
        }
    }
}
