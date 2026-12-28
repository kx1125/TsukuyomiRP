using System;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    /// <summary>Camera-local overrides. A volume never repositions the scene sun.</summary>
    [Serializable, VolumeComponentMenu("TsukuyomiRP/Sky Atmosphere")]
    [DisplayInfo(name = "Sky Atmosphere")]
    public sealed class TsukuyomiSkyAtmosphereVolume : VolumeComponent
    {
        public BoolParameter enable = new(true);
        [UnityEngine.Tooltip("Camera-only multiplier for solar color grading. Does not change shared lighting.")]
        public ClampedFloatParameter daylightWeight = new(1, 0, 1);
        public ClampedFloatParameter skyIntensity = new(1, 0, 8);
        public ClampedFloatParameter aerialStrength = new(1, 0, 4);
        public ClampedFloatParameter cloudCover = new(0.43f, 0, 1);
        public ClampedFloatParameter cloudDensity = new(1, 0, 3);
        public BoolParameter temporalClouds = new(true);
        public ClampedFloatParameter haze = new(1, 0, 6);
    }
}
