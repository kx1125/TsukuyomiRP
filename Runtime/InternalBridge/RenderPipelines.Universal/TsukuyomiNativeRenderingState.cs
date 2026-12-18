namespace UnityEngine.Rendering.Universal
{
    internal enum TsukuyomiNativeShadow { None, Queued, Unconfirmed }
    internal enum TsukuyomiNativeAO { None, SSAO, GTAO, Unconfirmed }

    // An enqueue-time decision for one camera invocation. Never retain graph handles here.
    internal readonly struct TsukuyomiNativeRenderingState
    {
        internal readonly TsukuyomiNativeAO AO;
        internal readonly TsukuyomiNativeShadow ScreenShadow;
        internal readonly RenderPassEvent AOEvent, ReflectionEvent;
        internal readonly bool ReflectionQueued, WritesSmoothness, PostProcessing, Bloom, BloomFromFlare;
        internal readonly bool ExposureEnabled;
        internal readonly float PreExposure, PreviousPreExposure;
        internal readonly TonemappingMode Tonemapping;
        internal bool NativeAO => AO != TsukuyomiNativeAO.None;
        internal bool CanStyleAO => (AO == TsukuyomiNativeAO.SSAO || AO == TsukuyomiNativeAO.GTAO)
            && AOEvent < RenderPassEvent.BeforeRenderingOpaques;
        internal TsukuyomiNativeRenderingState(TsukuyomiNativeAO ao, RenderPassEvent aoEvent,
            ScreenSpaceReflectionPass reflection, bool post, ContextContainer frame,
            float preExposure, float previous, TsukuyomiNativeShadow screenShadow)
        {
            ScreenShadow = screenShadow;
            AO = ao;
            AOEvent = aoEvent;
            ReflectionQueued = reflection != null;
            ReflectionEvent = reflection?.renderPassEvent ?? default;
            WritesSmoothness = frame.Get<UniversalRenderingData>().writesSmoothnessToDepthNormalsAlpha;
            var stack = VolumeManager.instance.stack;
            ExposureEnabled = GraphicsSettings.TryGetRenderPipelineSettings<URPExposureSettings>(out var settings)
                && settings.UseExposure && stack?.GetComponent<ExposureVolume>()?.mode.value == ExposureVolume.Mode.Fixed;
            PreExposure = preExposure;
            PreviousPreExposure = previous;
            PostProcessing = post;
            Tonemapping = post ? stack.GetComponent<Tonemapping>()?.mode.value ?? TonemappingMode.None : TonemappingMode.None;
            // URP 17.7's screen-space flare can force a bloom composite even at zero bloom intensity.
            bool regularBloom = post && stack.GetComponent<Bloom>()?.IsActive() == true;
            BloomFromFlare = post && !regularBloom && stack.GetComponent<ScreenSpaceLensFlare>() != null
                && LensFlareScreenSpacePostProcessPass.IsActive(stack, frame);
            Bloom = regularBloom || BloomFromFlare;
        }
    }

    public abstract partial class ScriptableRenderer
    {
#if UNITY_EDITOR
        private ScriptableRendererFeature m_TsukuyomiOrderWarning;
        private ScriptableRendererFeature m_TsukuyomiShadowWarning;
#endif
        internal TsukuyomiNativeRenderingState QueryTsukuyomiState(ScriptableRendererFeature owner,
            ContextContainer frame, float exposure, float previous)
        {
            var ao = TsukuyomiNativeAO.None;
            RenderPassEvent aoEvent = default;
            ScreenSpaceReflectionPass reflection = null;
            foreach (var pass in activeRenderPassQueue)
            {
                if (pass is ScreenSpaceReflectionPass ssr) reflection = ssr;
                if (pass is not AAOPass && pass is not GTAOPass) continue;
                ao = pass is GTAOPass ? TsukuyomiNativeAO.GTAO : TsukuyomiNativeAO.SSAO;
                aoEvent = pass.renderPassEvent;
            }

            // A later feature has not run Setup yet. Only its competing producer is uncertain.
            var screenShadow = TsukuyomiNativeShadow.None;
            bool afterOwner = false;
            foreach (var feature in rendererFeatures)
            {
                if (!feature || !feature.isActive) continue;
                if (feature == owner) { afterOwner = true; continue; }
                if (feature is ScreenSpaceShadows)
                {
                    if (afterOwner)
                        screenShadow = TsukuyomiNativeShadow.Unconfirmed;
                    else
                    {
                        // URP 17.7 keeps the raster and post pass types private to this feature.
                        foreach (var queued in activeRenderPassQueue)
                            if (queued?.GetType().DeclaringType == typeof(ScreenSpaceShadows))
                            {
                                screenShadow = TsukuyomiNativeShadow.Queued;
                                break;
                            }
                    }
#if UNITY_EDITOR
                    if (screenShadow != TsukuyomiNativeShadow.None && !m_TsukuyomiShadowWarning)
                    {
                        m_TsukuyomiShadowWarning = feature;
                        Debug.LogWarning($"Tsukuyomi {GetType().Name} on {frame.Get<UniversalCameraData>().camera.name} " +
                            $"skips PCSS, Contact and Per Object for native Screen Space Shadows ({screenShadow}, " +
                            $"{(afterOwner ? "after" : "before")} {owner.name}).", feature);
                    }
#endif
                    continue;
                }
                if (!afterOwner || (feature is not ScreenSpaceAmbientOcclusion && feature is not ScreenSpaceReflectionRendererFeature)) continue;
                if (feature is ScreenSpaceAmbientOcclusion && ao == TsukuyomiNativeAO.None)
                    ao = TsukuyomiNativeAO.Unconfirmed;
#if UNITY_EDITOR
                if (!m_TsukuyomiOrderWarning)
                {
                    m_TsukuyomiOrderWarning = feature;
                    Debug.LogWarning($"Tsukuyomi: move {feature.name} before {owner.name} on {GetType().Name}. " +
                        "Native pass order cannot be confirmed for this camera.", feature);
                }
#endif
            }
            bool post = this is UniversalRenderer { postProcessEnabled: true }
                && frame.Get<UniversalCameraData>().postProcessEnabled;
            return new TsukuyomiNativeRenderingState(ao, aoEvent, reflection, post, frame, exposure, previous, screenShadow);
        }
    }
}
