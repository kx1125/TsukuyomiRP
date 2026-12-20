using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    [Serializable]
    public sealed class TsukuyomiTonemappingModeParameter : VolumeParameter<TsukuyomiTonemappingMode>
    {
        public TsukuyomiTonemappingModeParameter(TsukuyomiTonemappingMode value, bool overrideState = false)
            : base(value, overrideState)
        {
        }
    }

    [Serializable, VolumeComponentMenu("TsukuyomiRP/Postprocessing/Tonemapping")]
    [DisplayInfo(name = "Tonemapping Volume")]
    public sealed class TsukuyomiTonemappingVolume : VolumeComponent
    {
        public BoolParameter enable = new(false, BoolParameter.DisplayType.EnumPopup);
        public TsukuyomiTonemappingModeParameter mode = new(TsukuyomiTonemappingMode.None);
        public ClampedFloatParameter maxBrightness = new(1.0f, 1.0f, 20.0f);
        public ClampedFloatParameter contrast = new(1.11f, 0.0f, 5.0f);
        public ClampedFloatParameter linearSectionStart = new(0.2f, 0.0f, 1.0f);
        public ClampedFloatParameter linearSectionLength = new(0.4f, 0.0f, 1.0f);
        public ClampedFloatParameter blackPow = new(1.29f, 1.0f, 3.0f);
        public ClampedFloatParameter blackMin = new(0.0f, 0.0f, 1.0f);
    }

    internal readonly struct TsukuyomiTonemappingResolvedSettings
    {
        public readonly bool Enabled;
        public readonly TsukuyomiTonemappingMode Mode;
        public readonly float MaxBrightness;
        public readonly float Contrast;
        public readonly float LinearSectionStart;
        public readonly float LinearSectionLength;
        public readonly float BlackPow;
        public readonly float BlackMin;

        private TsukuyomiTonemappingResolvedSettings(TonemappingPass profile, TsukuyomiTonemappingVolume volume)
        {
            Enabled = profile.Enabled && PostParameters.Value(volume?.enable, true);
            var mode = PostParameters.Value(volume?.mode, profile.TonemappingMode);
            Mode = (uint)mode <= (uint)TsukuyomiTonemappingMode.GranTurismo ? mode : TsukuyomiTonemappingMode.None;
            MaxBrightness = PostParameters.Range(volume?.maxBrightness, profile.TonemappingMaxBrightness, 1f, 20f, 1f);
            Contrast = PostParameters.Range(volume?.contrast, profile.TonemappingContrast, 0f, 5f, 1.11f);
            LinearSectionStart = PostParameters.Range(volume?.linearSectionStart, profile.TonemappingLinearSectionStart, 0f, 1f, .2f);
            LinearSectionLength = PostParameters.Range(volume?.linearSectionLength, profile.TonemappingLinearSectionLength, 0f, 1f, .4f);
            BlackPow = PostParameters.Range(volume?.blackPow, profile.TonemappingBlackPow, 1f, 3f, 1.29f);
            BlackMin = PostParameters.Range(volume?.blackMin, profile.TonemappingBlackMin, 0f, 1f, 0f);
        }

        public bool IsActive => Enabled && Mode != TsukuyomiTonemappingMode.None;

        public Vector4 Params0 => new(MaxBrightness, Contrast, LinearSectionStart, LinearSectionLength);

        public Vector4 Params1 => new(BlackPow, BlackMin, 0.0f, 0.0f);

        public static TsukuyomiTonemappingResolvedSettings From(TonemappingPass profile, TsukuyomiTonemappingVolume volume)
        {
            return new TsukuyomiTonemappingResolvedSettings(profile, volume);
        }

    }
}
