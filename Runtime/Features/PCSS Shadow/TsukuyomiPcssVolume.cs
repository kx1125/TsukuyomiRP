using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    [Serializable, VolumeComponentMenu("TsukuyomiRP/PCSS Screen Space Shadows")]
    [DisplayInfo(name = "Pcss Volume")]
    public sealed class TsukuyomiPcssVolume : VolumeComponent
    {
        public BoolParameter enable = new(false);
        public NoInterpClampedIntParameter findBlockerSampleCount = new(16, 1, 64);
        public NoInterpClampedIntParameter pcfSampleCount = new(32, 1, 64);
        public ClampedFloatParameter angularDiameter = new(0.5357f, 0.001f, 10.0f);
        public ClampedFloatParameter blockerSearchAngularDiameter = new(0.5357f, 0.001f, 10.0f);
        public ClampedFloatParameter minFilterMaxAngularDiameter = new(0.5357f, 0.001f, 10.0f);
        public NoInterpMinFloatParameter maxPenumbraSize = new(0.56f, 0.0f);
        public NoInterpMinFloatParameter maxSamplingDistance = new(0.1f, 0.0f);
        public NoInterpMinFloatParameter minFilterSizeTexels = new(1.0f, 0.0f);
        public NoInterpClampedIntParameter penumbraMaskScale = new(4, 1, 32);
        [Tooltip("Override the Pass gradient from full shadow (left) to full light (right). With no assigned ramp, the pipeline supplies its default texture.")]
        public GradientRampParameter shadowGradient = new(null);
        [InspectorName("Gradient Intensity")]
        public ClampedFloatParameter penumbraTintIntensity = new(1f, 0f, 1f);

        // Keep existing Volume profiles and their overrides readable.
        [HideInInspector] public Texture2DParameter shadowRamp = new(null);
        [HideInInspector] public ColorParameter penumbraTint = new(PcssPass.DefaultPenumbraTint, hdr: false, showAlpha: false, showEyeDropper: true);
        [HideInInspector] public ClampedFloatParameter penumbraTintSharpness = new(1f, 0f, 1f);
    }

    public readonly struct TsukuyomiPcssResolvedSettings
    {
        public readonly bool Enabled;
        public readonly int FindBlockerSampleCount;
        public readonly int PcfSampleCount;
        public readonly float AngularDiameter;
        public readonly float BlockerSearchAngularDiameter;
        public readonly float MinFilterMaxAngularDiameter;
        public readonly float MaxPenumbraSize;
        public readonly float MaxSamplingDistance;
        public readonly float MinFilterSizeTexels;
        public readonly int PenumbraMaskScale;
        // RGB is the intensity-weighted offset from white in the rendering color space.
        // W controls the interpolation between the broad and squared bands.
        internal readonly Vector4 PenumbraTint;
        internal readonly Texture ShadowRamp;
        internal readonly float TintIntensity;

        private TsukuyomiPcssResolvedSettings(PcssPass profile, TsukuyomiPcssVolume volume)
        {
            Enabled = profile.Enabled && Resolve(volume?.enable, true);
            FindBlockerSampleCount = Resolve(volume?.findBlockerSampleCount, profile.PcssFindBlockerSampleCount);
            PcfSampleCount = Resolve(volume?.pcfSampleCount, profile.PcssPcfSampleCount);
            AngularDiameter = Resolve(volume?.angularDiameter, profile.PcssAngularDiameter);
            BlockerSearchAngularDiameter = Resolve(volume?.blockerSearchAngularDiameter, profile.PcssBlockerSearchAngularDiameter);
            MinFilterMaxAngularDiameter = Resolve(volume?.minFilterMaxAngularDiameter, profile.PcssMinFilterMaxAngularDiameter);
            MaxPenumbraSize = Resolve(volume?.maxPenumbraSize, profile.PcssMaxPenumbraSize);
            MaxSamplingDistance = Resolve(volume?.maxSamplingDistance, profile.PcssMaxSamplingDistance);
            MinFilterSizeTexels = Resolve(volume?.minFilterSizeTexels, profile.PcssMinFilterSizeTexels);
            PenumbraMaskScale = Resolve(volume?.penumbraMaskScale, profile.PcssPenumbraMaskScale);
            Color color = volume != null && volume.penumbraTint.overrideState ? volume.penumbraTint.value : profile.PenumbraTint;
            if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                color = color.linear;
            GradientRamp gradient = volume != null && volume.shadowGradient.overrideState ? volume.shadowGradient.value : null;
            if (gradient == null || gradient.Texture == null)
                gradient = profile.ShadowGradient;
            ShadowRamp = gradient != null ? gradient.Texture : null;

            float intensity = profile.GradientIntensity;
            if (ShadowRamp == null)
            {
                ShadowRamp = volume != null && volume.shadowRamp.overrideState ? volume.shadowRamp.value : null;
                if (ShadowRamp == null)
                    ShadowRamp = profile.ShadowRamp;
                if (ShadowRamp != null)
                    intensity = profile.PenumbraTintIntensity;
            }
            TintIntensity = Mathf.Clamp01(Resolve(volume?.penumbraTintIntensity, intensity));
            if (ShadowRamp == null && Enabled && TintIntensity > 0f && TsukuyomiRenderPipelineResourcesProvider.TryGet(out var resources))
                ShadowRamp = resources.PcssShadowRamp;

            float sharpness = Mathf.Clamp01(Resolve(volume?.penumbraTintSharpness, profile.PenumbraTintSharpness));
            PenumbraTint = new Vector4((color.r - 1f) * TintIntensity, (color.g - 1f) * TintIntensity, (color.b - 1f) * TintIntensity, sharpness);
        }

        public static TsukuyomiPcssResolvedSettings From(PcssPass profile, TsukuyomiPcssVolume volume)
        {
            return new TsukuyomiPcssResolvedSettings(profile, volume);
        }

        private static bool Resolve(BoolParameter parameter, bool fallback)
        {
            return parameter != null && parameter.overrideState ? parameter.value : fallback;
        }

        private static int Resolve(VolumeParameter<int> parameter, int fallback)
        {
            return parameter != null && parameter.overrideState ? parameter.value : fallback;
        }

        private static float Resolve(VolumeParameter<float> parameter, float fallback)
        {
            return parameter != null && parameter.overrideState ? parameter.value : fallback;
        }
    }
}
