using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    // Value snapshots only. Graph callbacks can execute after another camera has prepared its own settings.
    internal readonly struct SkyParameters
    {
        public readonly Vector4 Air, View, Sun, Moon, Zenith, Horizon, NightTop, NightEdge;
        public readonly Vector4 Discs, Lunar, Cloud, Wind, CloudTint, Aerial;
        public readonly Vector4 Shape, Lighting, ShadowTint;
        public readonly Vector4 FarAir, FarTint, UrbanAir, SunArt, MoonArt, SunTint, MoonTint;
        public readonly Vector4 Deck, DeckStyle, Drift;
        public readonly bool Flight, HalfUpper, StableFlight, EfficientFlight;
        public readonly float SceneShadows, ShadowReachKm, Fibres;
        internal static readonly int FibresId = Shader.PropertyToID("_SkyIceFibres");
        public readonly Vector4 Ice, Interior; // base, thickness, opacity, budget / strength and light direction
        internal static readonly int IceId = Shader.PropertyToID("_SkyIce");
        internal static readonly int InteriorId = Shader.PropertyToID("_SkyInterior");
        public readonly int DepthSteps;
        public readonly float KmPerUnit, SeaLevel;
        public bool Spectral => Aerial.w > 0;
        static readonly int UrbanId = Shader.PropertyToID("_SkyUrbanAir");
        static readonly int FarId = Shader.PropertyToID("_SkyFarAir");
        static readonly int FarTintId = Shader.PropertyToID("_SkyFarTint");
        static readonly int SunArtId = Shader.PropertyToID("_SkySunArt");
        static readonly int MoonArtId = Shader.PropertyToID("_SkyMoonArt");
        static readonly int SunTintId = Shader.PropertyToID("_SkySunTint");
        static readonly int MoonTintId = Shader.PropertyToID("_SkyMoonTint");
        static readonly int DeckId = Shader.PropertyToID("_SkyDeck");
        static readonly int DeckStyleId = Shader.PropertyToID("_SkyDeckStyle");
        static readonly int DriftId = Shader.PropertyToID("_SkyDrift");
        static readonly int AirId = Shader.PropertyToID("_SkyAir");
        static readonly int ViewId = Shader.PropertyToID("_SkyView");
        static readonly int SunId = Shader.PropertyToID("_SkySun");
        static readonly int MoonId = Shader.PropertyToID("_SkyMoon");
        static readonly int ZenithId = Shader.PropertyToID("_SkyZenith");
        static readonly int HorizonId = Shader.PropertyToID("_SkyHorizon");
        static readonly int NightTopId = Shader.PropertyToID("_SkyNightTop");
        static readonly int NightEdgeId = Shader.PropertyToID("_SkyNightEdge");
        static readonly int DiscsId = Shader.PropertyToID("_SkyDiscs");
        static readonly int LunarId = Shader.PropertyToID("_SkyLunar");
        static readonly int CloudId = Shader.PropertyToID("_SkyCloud");
        static readonly int WindId = Shader.PropertyToID("_SkyWind");
        static readonly int CloudTintId = Shader.PropertyToID("_SkyCloudTint");
        static readonly int ShapeId = Shader.PropertyToID("_SkyCloudShape");
        static readonly int LightingId = Shader.PropertyToID("_SkyCloudLighting");
        static readonly int ShadowTintId = Shader.PropertyToID("_SkyCloudShadowTint");
        internal static readonly int AerialId = Shader.PropertyToID("_TsukuyomiAerialParams");

        public SkyParameters(SkyAtmospherePass settings, TsukuyomiAtmosphereProfile p,
            TsukuyomiTimeOfDay clock, Camera camera, TsukuyomiSkyAtmosphereVolume volume)
        {
            Flight = p.cloudFlight && !camera.orthographic;
            HalfUpper = p.halfResolutionUpper;
            DepthSteps = Mathf.Clamp(p.cloudDepthSteps, 6, 40);
            Vector3 eye = camera.transform.position;
            float km = Mathf.Max(0.001f, p.metresPerUnit) * 0.001f;
            KmPerUnit = km;
            SeaLevel = p.seaLevel;
            float height = Mathf.Clamp((eye.y - p.seaLevel) * km, 0.002f, 99f);
            var weather = clock ? clock.CurrentWeather : settings.Weather;
            weather.haze = Resolve(volume?.haze, weather.haze);
            weather.cloudCover = Resolve(volume?.cloudCover, weather.cloudCover);
            weather.cloudDensity = Resolve(volume?.cloudDensity, weather.cloudDensity);
            Air = new Vector4(Mathf.Max(0, p.rayleigh), Mathf.Max(0, p.mie * weather.haze),
                Mathf.Max(0, p.ozone), Mathf.Clamp01(p.groundAlbedo));
            View = new Vector4(height, Mathf.Clamp(p.anisotropy, 0, 0.95f),
                Mathf.Clamp(p.multipleScattering, 0, 2), Mathf.Max(0, p.sunsetGlow));

            var light = RenderSettings.sun;
            var direction = clock ? clock.SunDirection : light ? -light.transform.forward :
                TsukuyomiTimeOfDay.SolarDirection(10, 0, 65);
            float solar = clock ? clock.sunlight : light ? light.intensity : 3.6f;
            Sun = new Vector4(direction.x, direction.y, direction.z, 5.5f * Mathf.Max(0, solar));
            float phase = clock ? Mathf.Clamp01(clock.moonPhase) : 1;
            float moon = 2 * Mathf.Max(0, clock ? clock.moonlight : 0.16f);
            Moon = new Vector4(-direction.x, -direction.y, -direction.z, moon * phase);
            float cosPhase = 2 * phase - 1;
            Lunar = new Vector4(Mathf.Sqrt(Mathf.Max(0, 1 - cosPhase * cosPhase)), 0, cosPhase, moon);
            float time = clock ? clock.hours : 12;
            float intensity = Resolve(volume?.skyIntensity, p.skyIntensity) *
                (clock ? Mathf.Max(0, clock.skyIntensity?.Evaluate(time) ?? 1) : 1);
            Color tint = (clock && clock.skyTint != null ? clock.skyTint.Evaluate(time / 24) : Color.white) * intensity;
            Zenith = tint * p.zenithTint;
            Horizon = tint * p.horizonTint;
            NightTop = tint * p.nightZenith;
            NightEdge = tint * p.nightHorizon;
            Discs = new Vector4(p.sunRadiusDegrees * Mathf.Deg2Rad, p.moonRadiusDegrees * Mathf.Deg2Rad,
                p.starBrightness * intensity, time * Mathf.PI / 12);
            float art = Mathf.Clamp01(p.celestialStyle);
            SunArt = new Vector4(art, Mathf.Clamp(p.lowSunScale, 1, 4), Mathf.Clamp(p.sunHalo, 0, 3), 0);
            float roll = p.moonRoll * Mathf.Deg2Rad;
            MoonArt = new Vector4(Mathf.Clamp(p.moonScale, 1, 4), Mathf.Clamp(p.moonHalo, 0, 3),
                Mathf.Cos(roll), Mathf.Sin(roll));
            SunTint = p.sunRimTint;
            MoonTint = p.moonTint;
            Cloud = new Vector4(p.cloudBase, Mathf.Max(0.1f, p.cloudThickness), Mathf.Max(0.2f, p.cloudScale),
                Mathf.Max(0, weather.cloudDensity));
            var wind = clock ? clock.WindOffset : Vector2.zero;
            Wind = new Vector4(eye.x * km - wind.x, eye.z * km - wind.y, Mathf.Clamp01(weather.cloudCover),
                settings.VolumetricClouds ? weather.Sunlight : 1);
            CloudTint = p.cloudTint;
            Shape = new Vector4(Mathf.Clamp01(p.cloudCumulus), Mathf.Clamp01(p.cloudErosion),
                1f / Mathf.Max(p.cloudGrouping, 0.3f), Mathf.Clamp(p.cloudExtinction, 0.1f, 24));
            Lighting = new Vector4(Mathf.Clamp(p.cloudMultipleScattering, 0, 2),
                Mathf.Clamp(p.cloudSilverLining, 0, 3), Mathf.Clamp(settings.CloudLightSteps, 3, 10),
                Mathf.Clamp01(p.cloudCirrus));
            ShadowTint = p.cloudShadowTint;
            FarAir = new Vector4(Mathf.Clamp01(p.distantAir), Mathf.Max(0, p.hazeStartKm),
                Mathf.Max(0.05f, p.hazeHeightKm), Mathf.Clamp(p.hazeExtinction, 0, 0.25f));
            FarTint = p.distanceTint;
            float start = Mathf.Max(0, p.urbanStartMetres);
            UrbanAir = new Vector4(start * 0.001f, 1000f / Mathf.Max(1, p.urbanEndMetres - start),
                1000f / Mathf.Max(1, p.urbanHeightMetres), Mathf.Clamp(p.urbanOpticalDepth, 0, 1.5f));
            Deck = DeckStyle = Drift = Vector4.zero;
            if (p.middleDensity > 0 || Flight)
            {
                Deck = new Vector4(Cloud.x + Cloud.y + Mathf.Max(0.1f, p.middleGapKm),
                    Mathf.Clamp(p.middleThicknessKm, 0.25f, 3), Mathf.Max(0.3f, p.middleScale),
                    Mathf.Clamp(p.middleDensity, 0, 2));
                DeckStyle = new Vector4(Mathf.Clamp01(p.middleCover), Deck.x + Deck.y + Mathf.Max(0.25f, p.cirrusGapKm),
                    Mathf.Clamp01(p.middleShadow), Mathf.Clamp(p.middleSteps, 4, 20));
                // Preserve the common artist offset and eye motion. Only wind travel shears with altitude.
                var travel = clock ? wind - clock.cloudOffset : Vector2.zero;
                var mid = RelativeTravel(travel, p.middleWind);
                var high = RelativeTravel(travel, p.cirrusWind);
                Drift = new Vector4(mid.x, mid.y, high.x, high.y);
            }
            bool volumeIce = Flight && p.volumetricCirrus;
            float depth = volumeIce ? Mathf.Min(Mathf.Clamp(p.cirrusThicknessKm, 0.18f, 2),
                2 * (DeckStyle.y - Deck.x - Deck.y - 0.02f)) : 0.24f;
            Ice = new Vector4(DeckStyle.y - 0.5f * depth, depth, Lighting.w,
                volumeIce ? Mathf.Clamp(p.cirrusSteps, 6, 28) : 0);
            Vector3 key = direction.y > -0.1f ? direction : -direction;
            Interior = new Vector4(Flight ? Mathf.Clamp01(p.cloudInteriorLighting) : 0, key.x, key.y, key.z);
            StableFlight = Flight && p.stableCloudFlight;
            EfficientFlight = StableFlight && p.efficientCloudFlight;
            Fibres = volumeIce ? Mathf.Clamp01(p.cirrusFilaments) : 0;
            SceneShadows = Interior.x > 0 ? Mathf.Clamp01(p.cloudSceneShadows) : 0;
            ShadowReachKm = SceneShadows > 0 ? Mathf.Clamp(p.cloudShadowReachKm, 0, 1.5f) : 0;
            float range = Mathf.Max(0.1f, settings.AerialDistanceKm);
            float strength = settings.AerialPerspective ? Resolve(volume?.aerialStrength, p.aerialStrength) : 0;
            Aerial = new Vector4(strength > 0 ? km / range : 0, range, strength,
                strength > 0 && p.chromaticAir ? 1 : 0);
        }

        static Vector2 RelativeTravel(Vector2 travel, Vector2 flow)
        {
            float theta = flow.y * Mathf.Deg2Rad;
            float c = Mathf.Cos(theta), s = Mathf.Sin(theta);
            return travel - new Vector2(c * travel.x - s * travel.y, s * travel.x + c * travel.y) * flow.x;
        }

        static float Resolve(VolumeParameter<float> parameter, float fallback)
            => parameter != null && parameter.overrideState ? parameter.value : fallback;

        public bool SameAirLayers(in SkyParameters b) => FarAir.Equals(b.FarAir) && FarTint.Equals(b.FarTint) && UrbanAir.Equals(b.UrbanAir);
        public bool SameLighting(in SkyParameters b) => View.Equals(b.View) && Sun.Equals(b.Sun) && Moon.Equals(b.Moon)
            && Zenith.Equals(b.Zenith) && Horizon.Equals(b.Horizon) && NightTop.Equals(b.NightTop)
            && NightEdge.Equals(b.NightEdge) && Wind.w == b.Wind.w && SameAirLayers(b);

        // Positions are kilometres. Allow a millimetre of rounding error between
        // camera movement in metres and the corresponding wind displacement.
        public bool SameClouds(in SkyParameters b) => Flight == b.Flight && HalfUpper == b.HalfUpper && Cloud.Equals(b.Cloud)
            && Mathf.Abs(Wind.x - b.Wind.x) < 1e-6f && Mathf.Abs(Wind.y - b.Wind.y) < 1e-6f
            && Wind.z == b.Wind.z && Wind.w == b.Wind.w
            && Shape.Equals(b.Shape) && Lighting.Equals(b.Lighting) && CloudTint.Equals(b.CloudTint)
            && ShadowTint.Equals(b.ShadowTint) && Deck.Equals(b.Deck) && DeckStyle.Equals(b.DeckStyle)
            && Drift.Equals(b.Drift) && Ice.Equals(b.Ice) && Fibres == b.Fibres && Interior.x == b.Interior.x
            && (FarAir.x <= 0 || Aerial.Equals(b.Aerial));

        public void Bind(ComputeCommandBuffer cmd, ComputeShader cs)
        {
            cmd.SetComputeVectorParam(cs, FarId, FarAir);
            cmd.SetComputeVectorParam(cs, UrbanId, UrbanAir);
            cmd.SetComputeVectorParam(cs, FarTintId, FarTint);
            cmd.SetComputeVectorParam(cs, DeckId, Deck);
            cmd.SetComputeVectorParam(cs, DeckStyleId, DeckStyle);
            cmd.SetComputeVectorParam(cs, DriftId, Drift);
            cmd.SetComputeVectorParam(cs, IceId, Ice);
            cmd.SetComputeFloatParam(cs, FibresId, Fibres);
            cmd.SetComputeVectorParam(cs, InteriorId, Interior);
            cmd.SetComputeVectorParam(cs, AirId, Air);
            cmd.SetComputeVectorParam(cs, ViewId, View);
            cmd.SetComputeVectorParam(cs, SunId, Sun);
            cmd.SetComputeVectorParam(cs, MoonId, Moon);
            cmd.SetComputeVectorParam(cs, ZenithId, Zenith);
            cmd.SetComputeVectorParam(cs, HorizonId, Horizon);
            cmd.SetComputeVectorParam(cs, NightTopId, NightTop);
            cmd.SetComputeVectorParam(cs, NightEdgeId, NightEdge);
            cmd.SetComputeVectorParam(cs, CloudId, Cloud);
            cmd.SetComputeVectorParam(cs, WindId, Wind);
            cmd.SetComputeVectorParam(cs, CloudTintId, CloudTint);
            cmd.SetComputeVectorParam(cs, ShapeId, Shape);
            cmd.SetComputeVectorParam(cs, LightingId, Lighting);
            cmd.SetComputeVectorParam(cs, ShadowTintId, ShadowTint);
            cmd.SetComputeVectorParam(cs, AerialId, Aerial);
        }

        public void Bind(MaterialPropertyBlock block)
        {
            block.SetVector(SunArtId, SunArt);
            block.SetVector(MoonArtId, MoonArt);
            block.SetVector(SunTintId, SunTint);
            block.SetVector(MoonTintId, MoonTint);
            block.SetVector(ViewId, View);
            block.SetVector(SunId, Sun);
            block.SetVector(MoonId, Moon);
            block.SetVector(DiscsId, Discs);
            block.SetVector(LunarId, Lunar);
            block.SetVector(HorizonId, Horizon);
            block.SetVector(ZenithId, Zenith);
        }
    }
}
