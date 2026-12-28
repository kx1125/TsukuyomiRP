using System;
using UnityEngine;

namespace Tsukuyomi.Rendering
{
    /// <summary>Scene-linear authoring parameters. Distances in the atmosphere model are kilometres.</summary>
    [CreateAssetMenu(menuName = "TsukuyomiRP/Sky Atmosphere", fileName = "Sky Atmosphere")]
    public sealed class TsukuyomiAtmosphereProfile : ScriptableObject
    {
        [Header("Air at sea level")]
        [Range(0, 4)] public float rayleigh = 1;
        [Range(0, 10)] public float mie = 1;
        [Range(0, 4)] public float ozone = 1;
        [Range(0, 0.95f)] public float anisotropy = 0.8f;
        [Range(0, 1)] public float groundAlbedo = 0.25f;
        [Range(0, 2)] public float multipleScattering = 1;
        [Tooltip("World height of sea level, in Unity units.")]
        public float seaLevel;
        [Min(0.001f)] public float metresPerUnit = 1;

        [Header("Art direction")]
        [ColorUsage(false, true)] public Color zenithTint = Color.white;
        [ColorUsage(false, true)] public Color horizonTint = Color.white;
        [ColorUsage(false, true)] public Color nightZenith = new(0.009f, 0.018f, 0.055f);
        [ColorUsage(false, true)] public Color nightHorizon = new(0.046f, 0.085f, 0.17f);
        [Range(0.01f, 8)] public float skyIntensity = 1;
        [Range(0, 4)] public float sunsetGlow = 1;
        [Range(0.1f, 4)] public float sunRadiusDegrees = 0.53f;
        [Range(0.1f, 5)] public float moonRadiusDegrees = 1.3f;
        [Range(0, 2)] public float starBrightness = 0.75f;
        [Range(0, 4)] public float aerialStrength = 1;

        [Header("Distant air")]
        [Tooltip("Blend in two altitude bands of haze. Zero preserves the original single medium.")]
        [Range(0, 1)] public float distantAir;
        [Tooltip("Clear foreground in km. Haze builds gradually beyond this distance.")]
        [Range(0, 5)] public float hazeStartKm = 0.45f;
        [Range(0.05f, 2)] public float hazeHeightKm = 0.42f;
        [Tooltip("Additional lowland extinction per kilometre before the height falloff.")]
        [Range(0, 0.25f)] public float hazeExtinction = 0.075f;
        [ColorUsage(false, true)] public Color distanceTint = new(0.69f, 0.87f, 1.16f);
        [Tooltip("Keep RGB transmission for opaque, reflected, transparent and fog lighting. Uses a second 3D table.")]
        public bool chromaticAir;

        [Header("Urban aerial perspective")]
        [Tooltip("Optical depth across the city band. Zero disables this additional finite-distance layer.")]
        [Range(0, 1.5f)] public float urbanOpticalDepth;
        [Min(0)] public float urbanStartMetres = 25;
        [Min(1)] public float urbanEndMetres = 155;
        [Min(1)] public float urbanHeightMetres = 32;

        [Header("Sun and moon")]
        [Range(0, 1)] public float celestialStyle;
        [Range(1, 4)] public float lowSunScale = 2.45f;
        [Range(0, 3)] public float sunHalo = 1;
        [ColorUsage(false, true)] public Color sunRimTint = new(1, 0.46f, 0.14f);
        [Range(1, 4)] public float moonScale = 2.1f;
        [Range(0, 3)] public float moonHalo = 1;
        [Tooltip("Orientation of the lunar terminator in degrees. Phase and scene light follow Time Of Day.")]
        [Range(-180, 180)] public float moonRoll = -23;
        [ColorUsage(false, true)] public Color moonTint = new(0.8f, 0.93f, 1.14f);

        [Header("Cloud flight")]
        [Tooltip("Trace the full sphere with separate per-layer histories. Clip clouds to opaque and transparent surfaces.")]
        public bool cloudFlight;
        [Tooltip("Density samples for a surface inside a volumetric layer. Complete layers use the directional maps.")]
        [Range(6, 40)] public int cloudDepthSteps = 20;
        [Tooltip("Use half width for the two upper histories, with a minimum width of 128.")]
        public bool halfResolutionUpper = true;

        [Header("Cloud flight detail")]
        [Tooltip("Use wind-sheared 3D ice density and integrate through the high layer. Requires Cloud Flight.")]
        public bool volumetricCirrus;
        [Tooltip("Full depth of the high layer in km. Limited to keep it above the middle deck.")]
        [Range(0.18f, 2)] public float cirrusThicknessKm = 0.86f;
        [Range(6, 28)] public int cirrusSteps = 14;
        [Tooltip("Strength of the near-camera light volume. Zero skips the light volume pass.")]
        [Range(0, 1)] public float cloudInteriorLighting;
        [Tooltip("Use a stable sampling lattice and check visibility in both frames during fast flight.")]
        public bool stableCloudFlight;

        [Header("Cloud lighting and flight")]
        [Tooltip("Receive the main light and assigned Point/Spot shadow maps inside clouds. Requires Cloud Interior Lighting.")]
        [Range(0, 1)] public float cloudSceneShadows;
        [Tooltip("Additional directional shadow range in km. Zero uses only the camera shadow cascades.")]
        [Range(0, 1.5f)] public float cloudShadowReachKm = 0.72f;
        [Tooltip("Fine ice streamers, curved fall streaks and holes inside volumetric cirrus.")]
        [Range(0, 1)] public float cirrusFilaments;
        [Tooltip("Concentrate fast-flight sampling on the camera and its horizontal reflection.")]
        public bool efficientCloudFlight;

        [Header("Cloud layer (km)")]
        [Range(0.25f, 8)] public float cloudBase = 1.6f;
        [Range(0.1f, 6)] public float cloudThickness = 1.8f;
        [Range(0.2f, 4)] public float cloudScale = 1;
        [Tooltip("From shallow broken layers to tall cumulus with a flat base.")]
        [Range(0, 1)] public float cloudCumulus = 0.82f;
        [Tooltip("Controls the small billows and wind-torn openings on the cloud boundary.")]
        [Range(0, 1)] public float cloudErosion = 0.58f;
        [Tooltip("Size of the broad weather systems relative to the individual cloud shapes.")]
        [Range(0.3f, 3)] public float cloudGrouping = 1;
        [Tooltip("Opacity of the high ice layer. Zero disables it.")]
        [Range(0, 1)] public float cloudCirrus = 0.18f;

        [Header("Middle deck and high ice clouds")]
        [Tooltip("Extinction multiplier of the second volume. Zero uses the original cumulus and cirrus path.")]
        [Range(0, 2)] public float middleDensity;
        [Range(0, 1)] public float middleCover = 0.46f;
        [Tooltip("Vertical gap above the top of the main layer, in kilometres.")]
        [Range(0.1f, 5)] public float middleGapKm = 0.95f;
        [Range(0.25f, 3)] public float middleThicknessKm = 1.15f;
        [Range(0.3f, 4)] public float middleScale = 1;
        [Range(4, 20)] public int middleSteps = 10;
        [Range(0, 1)] public float middleShadow = 0.52f;
        [Tooltip("Speed relative to the weather wind, followed by yaw in degrees.")]
        public Vector2 middleWind = new(1.65f, 32);
        [Range(0.25f, 6)] public float cirrusGapKm = 2.8f;
        public Vector2 cirrusWind = new(2.6f, -25);

        [Header("Cloud lighting")]
        [Tooltip("Extinction per kilometre at unit density.")]
        [Range(0.1f, 24)] public float cloudExtinction = 7.8f;
        [Tooltip("Additional wide scattering lobes soften the shadow inside thick clouds.")]
        [Range(0, 2)] public float cloudMultipleScattering = 1;
        [Tooltip("Strength of the bright forward lobe near the sun.")]
        [Range(0, 3)] public float cloudSilverLining = 1;
        [ColorUsage(false, true)] public Color cloudShadowTint = new(0.72f, 0.82f, 1.08f);
        [ColorUsage(false, true)] public Color cloudTint = Color.white;
    }

    [Serializable]
    public struct AtmosphereWeather
    {
        [Range(0, 1)] public float cloudCover;
        [Range(0, 3)] public float cloudDensity;
        [Range(0, 6)] public float haze;
        [Range(0, 3)] public float fogMultiplier;
        [Tooltip("Wind velocity on the XZ plane in metres per second.")]
        public Vector2 wind;

        public static AtmosphereWeather Fair => new()
        {
            cloudCover = 0.43f, cloudDensity = 1, haze = 1, fogMultiplier = 1, wind = new Vector2(12, 2)
        };

        public static AtmosphereWeather Overcast => new()
        {
            cloudCover = 0.88f, cloudDensity = 1.6f, haze = 2.6f, fogMultiplier = 2.2f, wind = new Vector2(24, 7)
        };

        public static AtmosphereWeather Lerp(AtmosphereWeather a, AtmosphereWeather b, float t) => new()
        {
            cloudCover = Mathf.Lerp(a.cloudCover, b.cloudCover, t),
            cloudDensity = Mathf.Lerp(a.cloudDensity, b.cloudDensity, t),
            haze = Mathf.Lerp(a.haze, b.haze, t),
            fogMultiplier = Mathf.Lerp(a.fogMultiplier, b.fogMultiplier, t),
            wind = Vector2.Lerp(a.wind, b.wind, t)
        };

        internal float Sunlight => 1f - 0.86f * Mathf.SmoothStep(0, 1,
            Mathf.InverseLerp(0.38f, 0.95f, cloudCover) * Mathf.Clamp01(cloudDensity));
    }
}
