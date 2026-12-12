namespace UnityEngine.Rendering.Universal
{
    internal static class TsukuyomiUpscalingBridge
    {
        internal static bool Temporal(UniversalCameraData camera) => camera.IsTemporalAAEnabled();
        // URP has already copied and decremented the camera component's reset counter.
        // The post-process pass consumes this per-invocation copy when it fills UpscalingIO.
        internal static void ResetCurrentFrame(UniversalCameraData camera)
        {
            if (!camera.resetHistory) camera.taaSettings.resetHistoryFrames = 1;
        }

        internal static Vector2 Jitter(UniversalCameraData camera) => camera.subpixelJitter;
        internal static Matrix4x4 Projection(UniversalCameraData camera) => camera.GetProjectionMatrixNoJitter();
        internal static RenderGraphModule.TextureHandle Exposure(UniversalResourceData resources) => resources.exposureMultiplier;
        // Matches ExposurePass.RecordRenderGraph for URP 17.7. The upscaler IO remains exposure-neutral.
        internal static float PreExposure()
        {
            if (!GraphicsSettings.TryGetRenderPipelineSettings<URPExposureSettings>(out var settings) || !settings.UseExposure)
                return 1;
            var exposure = VolumeManager.instance.stack?.GetComponent<ExposureVolume>();
            return exposure != null && exposure.mode.value == ExposureVolume.Mode.Fixed
                ? Mathf.Pow(2f, -exposure.GetClampedFixedExposure()) : 1f;
        }

        internal static string Resolve(UniversalCameraData camera)
        {
            if (camera.imageScalingMode != ImageScalingMode.Upscaling) return "";
            if (camera.resolvedUpscalerHash == UniversalRenderPipeline.k_UpscalerHash_Point) return "unity.point";
            if (camera.resolvedUpscalerHash == UniversalRenderPipeline.k_UpscalerHash_Linear) return "unity.bilinear";
            return ActiveId;
        }
        internal static IUpscaler Find(string id) => UniversalRenderPipeline.upscaling?.GetIUpscalerById(id);
        internal static string ActiveId => UniversalRenderPipeline.upscaling?.activeUpscaler?.upscalerId ?? "";
        internal static UpscalerOptions Options(IUpscaler instance) =>
            instance == null ? null : UniversalRenderPipeline.upscaling?.GetGlobalOptions(instance);
        internal static void Configure(UniversalRenderPipelineAsset asset, bool native, float scale)
        {
            asset.scalingMode = native ? ScalingMode.None : ScalingMode.Upscaling;
            if (asset.renderScale != scale) asset.renderScale = scale;
        }
        internal static bool Scaling(UniversalRenderPipelineAsset asset) => asset && asset.scalingMode == ScalingMode.Upscaling;
        internal static string FirstChoice(UniversalRenderPipelineAsset asset) =>
            Scaling(asset) && asset.upscalerPriority.Count > 0 ? asset.upscalerPriority[0].upscalerId : "";
    }
}
