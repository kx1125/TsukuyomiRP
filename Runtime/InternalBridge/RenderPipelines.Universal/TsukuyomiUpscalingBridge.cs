namespace UnityEngine.Rendering.Universal
{
    internal static class TsukuyomiUpscalingBridge
    {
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
