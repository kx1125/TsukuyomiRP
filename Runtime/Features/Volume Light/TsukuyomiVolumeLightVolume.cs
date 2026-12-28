using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    [Serializable, VolumeComponentMenu("TsukuyomiRP/Volume Light")]
    [DisplayInfo(name = "Volume Light Volume")]
    public sealed class TsukuyomiVolumeLightVolume : VolumeComponent
    {
        public BoolParameter enable = new(false, BoolParameter.DisplayType.EnumPopup);
        public ClampedFloatParameter froxelSkyScattering = new(0.55f, 0.0f, 2.0f);
        public ClampedFloatParameter froxelHeightFalloff = new(0, 0, 8);
        public ClampedFloatParameter froxelGroundMist = new(0, 0, 3);
        public MinFloatParameter froxelMistHeight = new(5, 0.1f);
        public BoolParameter temporalFroxels = new(true, BoolParameter.DisplayType.Checkbox);
        public ClampedFloatParameter froxelHistoryWeight = new(0.88f, 0.0f, 0.97f);
        public BoolParameter froxelLocalVolumes = new(false, BoolParameter.DisplayType.Checkbox);
        public ClampedFloatParameter froxelLocalMultiplier = new(1, 0, 4);
        public ClampedFloatParameter froxelNoiseWeight = new(1, 0, 1);
        public ClampedFloatParameter froxelNoise = new(0, 0, 1);
        public MinFloatParameter froxelNoiseScale = new(42, 0.5f);
        public ClampedFloatParameter froxelTurbulence = new(0.45f, 0, 1);
        public Vector3Parameter froxelWindOffset = new(Vector3.zero);
        public ClampedFloatParameter froxelFarDistance = new(0, 0, 4096);
        public ClampedFloatParameter froxelFarMultiplier = new(0.15f, 0, 1);
        public BoolParameter froxelFarShadows = new(false, BoolParameter.DisplayType.Checkbox);
        public ClampedFloatParameter froxelFarShadowStrength = new(1, 0, 1);
        public ClampedFloatParameter distance = new(64.0f, 0.0f, 512.0f);
        public FloatParameter baseHeight = new(0.0f);
        public FloatParameter maximumHeight = new(50.0f);
        public BoolParameter enableGround = new(false, BoolParameter.DisplayType.Checkbox);
        public FloatParameter groundHeight = new(0.0f);
        public ClampedFloatParameter density = new(0.2f, 0.0f, 1.0f);
        public MinFloatParameter attenuationDistance = new(128.0f, 0.05f);
        public BoolParameter enableProbeVolumeContribution = new(false, BoolParameter.DisplayType.Checkbox);
        public ClampedFloatParameter probeVolumeContributionWeight = new(1.0f, 0.0f, 1.0f);
        public BoolParameter enableMainLightContribution = new(false, BoolParameter.DisplayType.Checkbox);
        public ClampedFloatParameter anisotropy = new(0.4f, -1.0f, 1.0f);
        public ClampedFloatParameter scattering = new(0.15f, 0.0f, 1.0f);
        public ColorParameter tint = new(Color.white, true, false, true);
        public BoolParameter enableAdditionalLightsContribution = new(false, BoolParameter.DisplayType.Checkbox);
        public ClampedIntParameter maxSteps = new(128, 8, 256);
        public ClampedIntParameter blurIterations = new(2, 1, 4);
        public ClampedFloatParameter transmittanceThreshold = new(0.01f, 0.0f, 0.1f);
    }

    internal readonly struct TsukuyomiVolumeLightResolvedSettings
    {
        public readonly bool Enabled;
        public readonly float FroxelSkyScattering;
        public readonly float FroxelHeightFalloff, FroxelGroundMist, FroxelMistHeight;
        public readonly bool TemporalFroxels;
        public readonly float FroxelHistoryWeight;
        public readonly bool LocalVolumes, FarShadows;
        public readonly float LocalMultiplier, NoiseWeight;
        public readonly float Noise, NoiseScale, Turbulence, FarDistance, FarMultiplier, FarShadowStrength, WeatherDensity;
        public readonly Vector3 WindOffset;
        public readonly int ShadowResolution;
        public readonly float Distance;
        public readonly float BaseHeight;
        public readonly float MaximumHeight;
        public readonly bool EnableGround;
        public readonly float GroundHeight;
        public readonly float Density;
        public readonly float AttenuationDistance;
        public readonly bool EnableProbeVolumeContribution;
        public readonly float ProbeVolumeContributionWeight;
        public readonly bool EnableMainLightContribution;
        public readonly float Anisotropy;
        public readonly float Scattering;
        public readonly Color Tint;
        public readonly bool EnableAdditionalLightsContribution;
        public readonly int MaxSteps;
        public readonly int BlurIterations;
        public readonly float TransmittanceThreshold;

        private TsukuyomiVolumeLightResolvedSettings(VolumeLightPass profile, TsukuyomiVolumeLightVolume volume)
        {
            Enabled = profile.Enabled && Resolve(volume?.enable, true);
            FroxelSkyScattering = Resolve(volume?.froxelSkyScattering, profile.FroxelSkyScattering);
            FroxelHeightFalloff = Resolve(volume?.froxelHeightFalloff, profile.FroxelHeightFalloff);
            FroxelGroundMist = Resolve(volume?.froxelGroundMist, profile.FroxelGroundMist);
            FroxelMistHeight = Resolve(volume?.froxelMistHeight, profile.FroxelMistHeight);
            TemporalFroxels = Resolve(volume?.temporalFroxels, profile.TemporalFroxels);
            FroxelHistoryWeight = Resolve(volume?.froxelHistoryWeight, profile.FroxelHistoryWeight);
            LocalVolumes = Resolve(volume?.froxelLocalVolumes, profile.FroxelLocalVolumes);
            LocalMultiplier = Mathf.Clamp(Resolve(volume?.froxelLocalMultiplier, profile.FroxelLocalMultiplier), 0, 4);
            NoiseWeight = Mathf.Clamp01(Resolve(volume?.froxelNoiseWeight, profile.FroxelNoiseWeight));
            Noise = Mathf.Clamp01(Resolve(volume?.froxelNoise, profile.FroxelNoise)) * NoiseWeight;
            NoiseScale = Mathf.Max(0.5f, Resolve(volume?.froxelNoiseScale, profile.FroxelNoiseScale));
            Turbulence = Mathf.Clamp01(Resolve(volume?.froxelTurbulence, profile.FroxelTurbulence));
            FarDistance = Mathf.Clamp(Resolve(volume?.froxelFarDistance, profile.FroxelFarDistance), 0, 4096);
            FarMultiplier = Mathf.Clamp01(Resolve(volume?.froxelFarMultiplier, profile.FroxelFarMultiplier));
            FarShadows = Resolve(volume?.froxelFarShadows, profile.FroxelFarShadows);
            FarShadowStrength = Mathf.Clamp01(Resolve(volume?.froxelFarShadowStrength, profile.FroxelFarShadowStrength));
            ShadowResolution = Mathf.Clamp((int)profile.FroxelShadowMap, 512, 2048);
            var clock = TsukuyomiTimeOfDay.Active;
            if (clock && profile.FollowTimeOfDayWeather)
                FroxelSkyScattering *= clock.CurrentGrade.fogSky;
            WindOffset = clock ? clock.FogWindOffset : profile.FroxelWind * Time.time;
            if (volume != null && volume.froxelWindOffset.overrideState)
                WindOffset = volume.froxelWindOffset.value;
            Distance = Resolve(volume?.distance, profile.VolumeLightDistance);
            BaseHeight = Resolve(volume?.baseHeight, profile.VolumeLightBaseHeight);
            MaximumHeight = Mathf.Max(BaseHeight, Resolve(volume?.maximumHeight, profile.VolumeLightMaximumHeight));
            EnableGround = Resolve(volume?.enableGround, profile.VolumeLightEnableGround);
            GroundHeight = Resolve(volume?.groundHeight, profile.VolumeLightGroundHeight);
            Density = Resolve(volume?.density, profile.VolumeLightDensity);
            WeatherDensity = profile.FollowTimeOfDayWeather && clock ? Mathf.Max(0, clock.CurrentWeather.fogMultiplier) : 1;
            Density = Mathf.Clamp01(Density * WeatherDensity);
            AttenuationDistance = Resolve(volume?.attenuationDistance, profile.VolumeLightAttenuationDistance);
            EnableProbeVolumeContribution = Resolve(volume?.enableProbeVolumeContribution, profile.VolumeLightEnableProbeVolumeContribution);
            ProbeVolumeContributionWeight = Resolve(volume?.probeVolumeContributionWeight, profile.VolumeLightProbeVolumeContributionWeight);
            EnableMainLightContribution = Resolve(volume?.enableMainLightContribution, profile.VolumeLightEnableMainLightContribution);
            Anisotropy = Resolve(volume?.anisotropy, profile.VolumeLightAnisotropy);
            Scattering = Resolve(volume?.scattering, profile.VolumeLightScattering);
            Tint = Resolve(volume?.tint, profile.VolumeLightTint);
            EnableAdditionalLightsContribution = Resolve(volume?.enableAdditionalLightsContribution, profile.VolumeLightEnableAdditionalLightsContribution);
            MaxSteps = Resolve(volume?.maxSteps, profile.VolumeLightMaxSteps);
            BlurIterations = Resolve(volume?.blurIterations, profile.VolumeLightBlurIterations);
            TransmittanceThreshold = Resolve(volume?.transmittanceThreshold, profile.VolumeLightTransmittanceThreshold);
        }

        public bool IsActive => Enabled && Distance > 0.0f && (!EnableGround || GroundHeight < Mathf.Max(BaseHeight, MaximumHeight)) && Density > 0.0f;

        public static TsukuyomiVolumeLightResolvedSettings From(VolumeLightPass profile, TsukuyomiVolumeLightVolume volume)
        {
            return new TsukuyomiVolumeLightResolvedSettings(profile, volume);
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

        private static Color Resolve(VolumeParameter<Color> parameter, Color fallback)
        {
            return parameter != null && parameter.overrideState ? parameter.value : fallback;
        }
    }
}
