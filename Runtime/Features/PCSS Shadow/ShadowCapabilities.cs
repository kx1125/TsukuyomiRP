using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    /// <summary>Optional module contracts. Providers own their configuration and cleanup.</summary>
    public interface IPcssShadowSettingsProvider
    {
        TsukuyomiPcssResolvedSettings ShadowSettings { get; }
    }
    public interface IContactShadowProvider
    {
        bool Active { get; }
        bool DenoiseActive { get; }
        void Deactivate(Camera camera);
    }
    public interface IPerObjectShadowProvider
    {
        bool Active { get; }
        void Deactivate(Camera camera);
    }
    // Only the shadow owner may widen a punctual shadow mask during the native cull.
    internal interface IPunctualShadowCull
    {
        void BeforeCull(Camera camera);
        void AfterCull(Camera camera);
    }

    public static class ShadowDependencies
    {
        public const string Contact = "tsukuyomi.contact-shadow";
        public const string ContactDenoised = "tsukuyomi.contact-shadow.denoised";
        public const string PerObject = "tsukuyomi.per-object-shadow";
        internal static bool CanRender(in PassCameraContext context)
        {
            var camera = context.Frame.CameraData;
            var lights = context.Frame.LightData;
            if (camera.isPreviewCamera || UniversalRenderer.IsOffscreenDepthTexture(camera) ||
                camera.maxShadowDistance <= 0 || context.Native.ScreenShadow != TsukuyomiNativeShadow.None ||
                lights.mainLightIndex < 0 || lights.mainLightIndex >= lights.visibleLights.Length)
                return false;
            var sun = lights.visibleLights[lights.mainLightIndex];
            return sun.lightType == LightType.Directional && sun.light && sun.light.shadows != LightShadows.None;
        }

        public static void RequireComposition(PassPlanBuilder plan)
            => plan.Service(TsukuyomiPcssScreenSpaceShadowPass.Key, () => new TsukuyomiPcssScreenSpaceShadowPass());
    }
}
