using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if ENABLE_AMD && ENABLE_AMD_MODULE
using UnityEngine.AMD;
#endif
#if ENABLE_NVIDIA && ENABLE_NVIDIA_MODULE
using UnityEngine.NVIDIA;
#endif

namespace Tsukuyomi.Rendering
{
    internal static class NativeOptions
    {
        internal static bool Check(string id, out IUpscaler instance, out string reason)
        {
            instance = null;
            reason = null;
            if (string.IsNullOrWhiteSpace(id) || !UpscalerRegistry.s_RegisteredUpscalers.ContainsKey(id))
                reason = "Unregistered upscaler: " + id;
            else if ((instance = TsukuyomiUpscalingBridge.Find(id)) == null)
                reason = "No live URP instance for " + id;
            else if (!instance.isSupportedOnDevice)
                reason = "Device does not support " + id;
            return reason == null;
        }

        // Do not rely on ordinal values. DLSS uses a different order than the AMD modules.
        internal static UpscalingQuality? Quality(UpscalerOptions options, UpscalingQuality? set = null)
        {
#if ENABLE_NVIDIA && ENABLE_NVIDIA_MODULE
            if (options is DLSSOptions dlss)
            {
                if (set.HasValue) dlss.dlssQualityMode = set.Value switch
                {
                    UpscalingQuality.NativeAA => DLSSQuality.DLAA,
                    UpscalingQuality.Balanced => DLSSQuality.Balanced,
                    UpscalingQuality.Performance => DLSSQuality.MaximumPerformance,
                    UpscalingQuality.UltraPerformance => DLSSQuality.UltraPerformance,
                    _ => DLSSQuality.MaximumQuality
                };
                return dlss.dlssQualityMode switch
                {
                    DLSSQuality.DLAA => UpscalingQuality.NativeAA,
                    DLSSQuality.MaximumQuality => UpscalingQuality.Quality,
                    DLSSQuality.Balanced => UpscalingQuality.Balanced,
                    DLSSQuality.MaximumPerformance => UpscalingQuality.Performance,
                    DLSSQuality.UltraPerformance => UpscalingQuality.UltraPerformance,
                    _ => null
                };
            }
#endif
#if ENABLE_AMD && ENABLE_AMD_MODULE
            if (options is FSR2Options fsr2)
            {
                if (set.HasValue && System.Enum.TryParse<FSR2Quality>(set.Value.ToString(), out var mode))
                    fsr2.fsr2QualityMode = mode;
                return System.Enum.TryParse<UpscalingQuality>(fsr2.fsr2QualityMode.ToString(), out var q) ? q : null;
            }
            if (options is FSR3Options fsr3)
            {
                if (set.HasValue) fsr3.fsr3QualityMode = System.Enum.Parse<FSR3Quality>(set.Value.ToString());
                return System.Enum.TryParse<UpscalingQuality>(fsr3.fsr3QualityMode.ToString(), out var q) ? q : null;
            }
            if (options is FSR4Options fsr4)
            {
                if (set.HasValue) fsr4.fsr4QualityMode = System.Enum.Parse<FSR4Quality>(set.Value.ToString());
                return System.Enum.TryParse<UpscalingQuality>(fsr4.fsr4QualityMode.ToString(), out var q) ? q : null;
            }
#endif
            return null;
        }
    }
}
