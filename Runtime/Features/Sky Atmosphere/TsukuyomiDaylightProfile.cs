using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    /// <summary>Offsets to the camera grade, multipliers on the world's indirect illumination.</summary>
    [Serializable]
    public struct SolarGrade
    {
        [Range(-3, 3)] public float exposure;
        [Range(0, 4)] public float ambient;
        [Range(0, 4)] public float fogSky;
        [Tooltip("RGB offsets from neutral on the URP Lift wheel, W is its master offset.")]
        public Vector4 lift;
        [Range(-0.5f, 0.5f)] public float gamma;
        [Tooltip("Gain wheel offset for holding back bright surfaces as the shadows open up.")]
        [Range(-0.5f, 0.5f)] public float gain;
        [Range(-50, 50)] public float saturation;
        [ColorUsage(false)] public Color filter;

        public static SolarGrade Neutral => new() { ambient = 1, fogSky = 1, filter = Color.white };

        public static SolarGrade Lerp(SolarGrade a, SolarGrade b, float t) => new()
        {
            exposure = Mathf.Lerp(a.exposure, b.exposure, t),
            ambient = Mathf.Lerp(a.ambient, b.ambient, t),
            fogSky = Mathf.Lerp(a.fogSky, b.fogSky, t),
            lift = Vector4.Lerp(a.lift, b.lift, t),
            gamma = Mathf.Lerp(a.gamma, b.gamma, t),
            gain = Mathf.Lerp(a.gain, b.gain, t),
            saturation = Mathf.Lerp(a.saturation, b.saturation, t),
            filter = Color.Lerp(a.filter, b.filter, t)
        };
    }

    [CreateAssetMenu(menuName = "TsukuyomiRP/Daylight Grading", fileName = "Daylight Grading")]
    public sealed class TsukuyomiDaylightProfile : ScriptableObject
    {
        [Header("Solar elevations in degrees")]
        [Range(-24, -7)] public float nightElevation = -13;
        [Range(-6, -1)] public float blueElevation = -6;
        [Range(1, 24)] public float dayElevation = 10;
        [Tooltip("Extra exposure at full overcast. Follows optical cloud coverage, independent of preset order.")]
        [Range(-1, 1)] public float overcastEV = 0.15f;

        [Header("Transition stops")]
        public SolarGrade night = new()
        {
            ambient = 1.8f, fogSky = 2.05f, exposure = 0.32f,
            lift = new Vector4(-0.002f, 0, 0.010f, 0.0011f), gamma = 0.105f, gain = -0.075f,
            filter = new Color(0.95f, 0.985f, 1)
        };
        public SolarGrade morningBlue = new()
        {
            ambient = 1.95f, fogSky = 2.25f, exposure = 0.38f,
            lift = new Vector4(-0.002f, 0, 0.012f, 0.0014f), gamma = 0.118f, gain = -0.085f,
            filter = new Color(0.95f, 0.99f, 1)
        };
        public SolarGrade dawn = new()
        {
            ambient = 1.24f, fogSky = 1.36f, exposure = 0.12f,
            lift = new Vector4(-0.0005f, 0, 0.004f, 0.00045f), gamma = 0.05f, gain = -0.04f,
            filter = new Color(1, 0.982f, 0.969f), saturation = 4
        };
        public SolarGrade day = SolarGrade.Neutral;
        public SolarGrade dusk = new()
        {
            ambient = 1.16f, fogSky = 1.3f, exposure = 0.06f,
            lift = new Vector4(0.0004f, 0, 0.004f, 0.0004f), gamma = 0.044f, gain = -0.045f,
            filter = new Color(1, 0.956f, 0.925f), saturation = 5
        };
        public SolarGrade eveningBlue = new()
        {
            ambient = 1.85f, fogSky = 2.3f, exposure = 0.36f,
            lift = new Vector4(-0.002f, 0, 0.011f, 0.00135f), gamma = 0.115f, gain = -0.095f,
            filter = new Color(0.98f, 0.975f, 1), saturation = 2
        };

        public SolarGrade Evaluate(float hour, float elevation, float noonAltitude, float opacity, float weight = 1)
        {
            // Meeting at the actual solar extrema prevents a branch change at midnight or noon
            // even on a shallow solar arc. Both transitions have zero slope at each stop.
            float peak = Mathf.Clamp(noonAltitude, 5, 90);
            float blue = Mathf.Max(Mathf.Clamp(blueElevation, -6, -1), -peak * 0.8f);
            float dark = Mathf.Max(Mathf.Min(nightElevation, blue - 1), -peak);
            float light = Mathf.Min(Mathf.Max(1, dayElevation), peak);
            bool am = Mathf.Repeat(hour, 24) < 12;
            var twilight = am ? dawn : dusk;
            var edge = am ? morningBlue : eveningBlue;
            float Ramp(float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, elevation));
            SolarGrade grade = elevation < blue ? SolarGrade.Lerp(night, edge, Ramp(dark, blue))
                : elevation < 0 ? SolarGrade.Lerp(edge, twilight, Ramp(blue, 0))
                : SolarGrade.Lerp(twilight, day, Ramp(0, light));
            grade.exposure += overcastEV * Mathf.Clamp01(opacity);
            return SolarGrade.Lerp(SolarGrade.Neutral, grade, weight);
        }
    }

    // URP composes the stack after beginCameraRendering and reads it for both its LUT and
    // Uber pass. Change only resolved values during that camera. Never edit VolumeProfile assets.
    internal sealed class SkyCameraGrade
    {
        Camera _camera;
        ColorAdjustments _color;
        LiftGammaGain _wheels;
        float _ev, _sat;
        Color _filter;
        Vector4 _lift, _gamma, _gain;

        public void Apply(Camera camera, VolumeStack stack, in SolarGrade grade, float weight)
        {
            Restore();
            if (stack == null || weight <= 0) return;
            var c = stack.GetComponent<ColorAdjustments>();
            var w = stack.GetComponent<LiftGammaGain>();
            if (!c || !w) return;
            _camera = camera;
            _color = c;
            _wheels = w;
            _ev = c.postExposure.value;
            _filter = c.colorFilter.value;
            _sat = c.saturation.value;
            _lift = w.lift.value;
            _gamma = w.gamma.value;
            _gain = w.gain.value;
            c.postExposure.value = _ev + grade.exposure * weight;
            c.saturation.value = _sat + grade.saturation * weight;
            c.colorFilter.value = _filter * Color.Lerp(Color.white, grade.filter, weight);
            w.lift.value = _lift + grade.lift * weight;
            w.gamma.value = _gamma + new Vector4(0, 0, 0, grade.gamma * weight);
            w.gain.value = _gain + new Vector4(0, 0, 0, grade.gain * weight);
        }

        public void Restore(Camera camera = null)
        {
            if (camera && camera != _camera) return;
            if (_color)
            {
                _color.postExposure.value = _ev;
                _color.saturation.value = _sat;
                _color.colorFilter.value = _filter;
            }
            if (_wheels)
            {
                _wheels.lift.value = _lift;
                _wheels.gamma.value = _gamma;
                _wheels.gain.value = _gain;
            }
            _camera = null;
            _color = null;
            _wheels = null;
        }
    }
}
