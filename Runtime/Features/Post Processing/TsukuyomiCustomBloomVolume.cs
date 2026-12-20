using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    [Serializable]
    public sealed class ClampedVector4Parameter : VolumeParameter<Vector4>
    {
        public ClampedVector4Parameter(Vector4 value, bool overrideState = false)
            : base(Clamp01(value), overrideState)
        {
        }

        public override Vector4 value
        {
            get => m_Value;
            set => m_Value = Clamp01(value);
        }

        public override void Interp(Vector4 from, Vector4 to, float t)
        {
            m_Value = Clamp01(Vector4.Lerp(from, to, t));
        }

        internal static Vector4 Clamp01(Vector4 value)
        {
            value.x = float.IsFinite(value.x) ? Mathf.Clamp01(value.x) : 0f;
            value.y = float.IsFinite(value.y) ? Mathf.Clamp01(value.y) : 0f;
            value.z = float.IsFinite(value.z) ? Mathf.Clamp01(value.z) : 0f;
            value.w = float.IsFinite(value.w) ? Mathf.Clamp01(value.w) : 0f;
            return value;
        }
    }

    [Serializable, VolumeComponentMenu("TsukuyomiRP/Postprocessing/Custom Bloom")]
    [DisplayInfo(name = "Custom Bloom Volume")]
    public sealed class TsukuyomiCustomBloomVolume : VolumeComponent
    {
        public BoolParameter enable = new(false, BoolParameter.DisplayType.EnumPopup);
        public MinFloatParameter threshold = new(0.7f, 0.0f);
        public MinFloatParameter intensity = new(0.75f, 0.0f);
        public ClampedFloatParameter lumRangeScale = new(0.2f, 0.0f, 1.0f);
        public ClampedFloatParameter preFilterScale = new(2.5f, 0.0f, 5.0f);
        public ClampedVector4Parameter blurCompositeWeight = new(new Vector4(0.3f, 0.3f, 0.26f, 0.15f));
        public ColorParameter tint = new(new Color(1.0f, 1.0f, 1.0f, 0.0f), false, true, true);
    }

    internal readonly struct TsukuyomiCustomBloomResolvedSettings
    {
        public readonly bool Enabled;
        public readonly float Threshold;
        public readonly float Intensity;
        public readonly float LumRangeScale;
        public readonly float PreFilterScale;
        public readonly Vector4 BlurCompositeWeight;
        public readonly Color Tint;

        private TsukuyomiCustomBloomResolvedSettings(BloomPass profile, TsukuyomiCustomBloomVolume volume)
        {
            Enabled = profile.Enabled && PostParameters.Value(volume?.enable, true);
            Threshold = PostParameters.Range(volume?.threshold, profile.CustomBloomThreshold, 0f, float.MaxValue, .7f);
            Intensity = PostParameters.Range(volume?.intensity, profile.CustomBloomIntensity, 0f, float.MaxValue, 0f);
            LumRangeScale = PostParameters.Range(volume?.lumRangeScale, profile.CustomBloomLumRangeScale, 0f, 1f, .2f);
            PreFilterScale = PostParameters.Range(volume?.preFilterScale, profile.CustomBloomPreFilterScale, 0f, 5f, 0f);
            BlurCompositeWeight = ClampedVector4Parameter.Clamp01(
                PostParameters.Value(volume?.blurCompositeWeight, profile.CustomBloomBlurCompositeWeight));
            var tint = PostParameters.Value(volume?.tint, profile.CustomBloomTint);
            Tint = float.IsFinite(tint.r) && float.IsFinite(tint.g) && float.IsFinite(tint.b) && float.IsFinite(tint.a)
                ? tint : new Color(1f, 1f, 1f, 0f);
        }

        public bool IsActive => Enabled && Intensity > 0.0f && PreFilterScale > 0.0f;

        public Vector4 Params => new(Threshold, LumRangeScale, PreFilterScale, Intensity);

        public static TsukuyomiCustomBloomResolvedSettings From(BloomPass profile, TsukuyomiCustomBloomVolume volume)
        {
            return new TsukuyomiCustomBloomResolvedSettings(profile, volume);
        }
    }
}
