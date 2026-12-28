using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Tsukuyomi.Rendering
{
    /// <summary>One clock for the active scene. The render feature also works with an ordinary sun and no clock.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("Rendering/Tsukuyomi Time Of Day")]
    public sealed class TsukuyomiTimeOfDay : MonoBehaviour
    {
        [Header("Local solar time")]
        public TsukuyomiAtmosphereProfile atmosphere;
        [Range(0, 24)] public float hours = 8;
        public bool runClock;
        [Min(0.01f)] public float minutesPerDay = 12;
        [Range(-180, 180)] public float sunriseAzimuth;
        [Range(5, 90)] public float noonAltitude = 65;
        [Tooltip("Use a dedicated directional light. It switches to moonlight below the horizon.")]
        public Light keyLight;
        [Min(0)] public float sunlight = 3.6f;
        [Min(0)] public float moonlight = 0.16f;
        [Tooltip("Visible fraction of the moon. 0 is new, 0.5 is quarter and 1 is full.")]
        [Range(0, 1)] public float moonPhase = 1;
        [Tooltip("Multipliers use local hours 0–24 on the horizontal axis.")]
        public AnimationCurve keyIntensity = AnimationCurve.Linear(0, 1, 24, 1);
        public AnimationCurve skyIntensity = AnimationCurve.Linear(0, 1, 24, 1);
        [GradientUsage(true)] public Gradient skyTint = new();

        [Header("Daylight grading")]
        [Tooltip("Optional solar grade. Multiplies indirect fill and adds to the camera's resolved URP grade.")]
        public TsukuyomiDaylightProfile daylight;
        [Range(0, 1)] public float daylightWeight = 1;

        [Tooltip("Soften the horizon handover of projected cloud shadows and adapt fog history to dim key lighting.")]
        public bool stabilizeTwilight;

        TsukuyomiPipelineProfile _sourceProfile, _sceneProfile;

        /// <summary>Use a scene-owned profile only on renderers that use the specified source.</summary>
        public void SetSceneProfile(TsukuyomiPipelineProfile source, TsukuyomiPipelineProfile replacement)
        {
            _sourceProfile = source;
            _sceneProfile = replacement;
        }

        internal TsukuyomiPipelineProfile ResolveProfile(TsukuyomiPipelineProfile source)
        {
            return source && source == _sourceProfile && _sceneProfile ? _sceneProfile : source;
        }

        [Header("World weather")]
        [Tooltip("Keep local sky Volume overrides out of the shared environment and cloud cookie. Reduce shadow contrast under complete overcast.")]
        public bool linkWeather;
        public AtmosphereWeather weather = AtmosphereWeather.Fair;
        public AtmosphereWeather targetWeather = AtmosphereWeather.Overcast;
        [Range(0, 1)] public float weatherBlend;
        [Tooltip("Initial cloud offset on the XZ plane in kilometres.")]
        public Vector2 cloudOffset;
        public bool animateClouds = true;
        [Tooltip("Optional Point or Spot lights for the cloud interior. Up to four active lights, in list order. Use large ranges for the kilometre-scale volume.")]
        public Light[] cloudLights;
        [Tooltip("Scale the weather wind for low-altitude fog. Disable Animate Clouds to pause both clouds and fog drift.")]
        [Range(0, 2)] public float fogWindScale = 0.14f;
        [Tooltip("Extra fog velocity in metres per second. Y controls vertical drift.")]
        public Vector3 fogDrift;
        [Tooltip("Project the sun through the cloud layer using an unoccupied URP main light cookie.")]
        public bool castCloudShadows;
        [Range(0, 1)] public float cloudShadowStrength = 0.55f;
        [Tooltip("Width of the cloud projection in the light plane, in kilometres.")]
        [Range(1, 32)] public float cloudShadowSpanKm = 12;

        [Tooltip("Fraction of the cloud shadow applied to solar single scattering in aerial perspective.")]
        [Range(0, 1)] public float aerialCloudShadow;

        [Header("Environment lighting")]
        public bool updateAmbient = true;
        public bool updateReflections = true;
        [Tooltip("Optional source for the scene environment. By default the main game camera is used.")]
        public Camera environmentCamera;
        [Range(0, 3)] public float ambientIntensity = 1;
        [Range(0, 3)] public float reflectionIntensity = 1;
        [Tooltip("Maximum seconds between captures when the sky is changing.")]
        [Range(0.05f, 5f)] public float environmentInterval = 0.5f;
        [Tooltip("Interpolate diffuse SH and all filtered reflection mips. Capture faster at twilight and during weather transitions.")]
        public bool smoothEnvironment;
        [Tooltip("Lower limit in seconds for continuous updates. Time cuts and explicit refreshes bypass this limit.")]
        [Range(0.05f, 1)] public float twilightInterval = 0.16f;
        [Tooltip("Fraction of the actual capture interval spent approaching the new environment.")]
        [Range(0.1f, 1.5f)] public float environmentBlend = 1;

        static readonly List<TsukuyomiTimeOfDay> Clocks = new();
        internal static TsukuyomiTimeOfDay Active
        {
            get
            {
                var scene = SceneManager.GetActiveScene();
                for (int i = Clocks.Count - 1; i >= 0; --i)
                {
                    var clock = Clocks[i];
                    if (clock && clock.isActiveAndEnabled && clock.gameObject.scene == scene)
                        return clock;
                }
                return null;
            }
        }

        bool _scoped;
        AtmosphereWeather _weather;
        SolarGrade _grade;
        internal readonly SkyCameraGrade CameraGrade = new();
        public AtmosphereWeather CurrentWeather => _scoped ? _weather :
            AtmosphereWeather.Lerp(weather, targetWeather, weatherBlend);
        public SolarGrade CurrentGrade => _scoped ? _grade : ResolveGrade(CurrentWeather);
        public float EffectiveCloudShadow
        {
            get
            {
                if (!castCloudShadows) return 0;
                var w = CurrentWeather;
                if (w.cloudCover <= 0 || w.cloudDensity <= 0) return 0;
                float amount = Mathf.Clamp01(cloudShadowStrength);
                if (stabilizeTwilight)
                    amount *= Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.04f, 0.115f, SunDirection.y));
                if (!linkWeather) return amount;
                // Global sunlight already accounts for overcast extinction. Let the cookie
                // carry local contrast, strongest under broken clouds and softer under stratus.
                float broken = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.08f, 0.46f, w.cloudCover));
                float stratus = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.68f, 0.94f, w.cloudCover));
                return amount * broken * (1 - 0.78f * stratus * Mathf.Clamp01(w.cloudDensity));
            }
        }

        SolarGrade ResolveGrade(AtmosphereWeather w)
        {
            if (!daylight || daylightWeight <= 0) return SolarGrade.Neutral;
            float elevation = Mathf.Asin(Mathf.Clamp(SunDirection.y, -1, 1)) * Mathf.Rad2Deg;
            return daylight.Evaluate(hours, elevation, noonAltitude, (1 - w.Sunlight) / 0.86f, daylightWeight);
        }
        public Vector3 SunDirection => SolarDirection(hours, sunriseAzimuth, noonAltitude);
        public Vector3 MoonDirection => -SunDirection;
        public Vector2 WindOffset => cloudOffset + _travel;

        /// <summary>Integrated ground wind in metres. Independent of the cloud atlas origin.</summary>
        public Vector3 FogWindOffset { get; set; }
        internal SkyEnvironment Environment => _environment ??= new SkyEnvironment();
        internal readonly SkyCloudShadow CloudShadow = new();
        SkyEnvironment _environment;
        Vector2 _travel;
        Light _driven;
        Quaternion _rotation;
        Color _color;
        float _intensity;
        bool _temperature;
        Light _oldSun;
        bool _ownsSun;
        int _contextDepth;

        public static Vector3 SolarDirection(float localHour, float azimuth, float noonDegrees)
        {
            float a = (Mathf.Repeat(localHour, 24) - 6) * Mathf.PI / 12;
            float tilt = Mathf.Clamp(noonDegrees, 5, 90) * Mathf.Deg2Rad;
            return Quaternion.Euler(0, azimuth, 0) *
                new Vector3(Mathf.Cos(tilt) * Mathf.Sin(a), Mathf.Sin(tilt) * Mathf.Sin(a), Mathf.Cos(a));
        }

        public void SetTime(float localHour) => hours = Mathf.Repeat(localHour, 24);

        /// <summary>Schedule an environment refresh on the next eligible camera, without blocking on GPU readback.</summary>
        public void RequestEnvironmentUpdate() => _environment?.RequestUpdate();

        internal bool IsEnvironmentSource(Camera camera)
        {
            if (!camera || camera.cameraType != CameraType.Game) return false;
            var source = environmentCamera ? environmentCamera : Camera.main;
            return !source || source == camera;
        }

        public void Advance(float seconds)
        {
            if (runClock) SetTime(hours + seconds * 0.4f / Mathf.Max(0.01f, minutesPerDay));
            if (animateClouds)
            {
                Vector2 wind = CurrentWeather.wind;
                _travel += wind * (seconds * 0.001f);
                FogWindOffset += (new Vector3(wind.x, 0, wind.y) * fogWindScale + fogDrift) * seconds;
            }
        }

        void Update()
        {
            if (Application.IsPlaying(gameObject)) Advance(Time.deltaTime);
        }

        void OnEnable()
        {
            if (!Clocks.Contains(this)) Clocks.Add(this);
            RenderPipelineManager.beginContextRendering += Begin;
            RenderPipelineManager.endCameraRendering += EndCamera;
            RenderPipelineManager.endContextRendering += End;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginContextRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            RenderPipelineManager.endContextRendering -= End;
            Clocks.Remove(this);
            _contextDepth = 0;
            Restore();
            CloudShadow.Invalidate();
            _environment?.Dispose();
            _environment = null;
        }

        // Lighting is scoped to a render context. In a multi-camera context the environment camera
        // takes precedence. Per-camera Volumes affect sky composition, not shared world lighting.
        SkyAtmospherePass FindSky(List<Camera> cameras)
        {
            SkyAtmospherePass first = null;
            foreach (var c in cameras)
            {
                if (!c || c.clearFlags != CameraClearFlags.Skybox || c.stereoEnabled ||
                    (c.cameraType != CameraType.Game && c.cameraType != CameraType.SceneView)) continue;
                if (!TsukuyomiCameraBridge.TryGetBaseRendererData(c, out var renderer) ||
                    !renderer.TryGetRendererFeature<TsukuyomiFeature>(out var feature) ||
                    !feature || !feature.isActive) continue;
                var profile = feature.ResolvedProfile;
                if (!profile || profile.Passes == null) continue;
                foreach (var pass in profile.Passes)
                {
                    if (pass is not SkyAtmospherePass sky || !sky.Enabled ||
                        (c.cameraType == CameraType.SceneView && !sky.SceneView)) continue;
                    if (c == environmentCamera) return sky;
                    first ??= sky;
                    break;
                }
            }
            return first;
        }

        // Apply before URP determines its main light, builds shadow culling parameters and uploads SH.
        // The edit-time preview never serializes transient light settings or the generated cubemap.
        void Begin(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (_contextDepth++ != 0 || Active != this || cameras.Count == 0) return;
            var sky = FindSky(cameras);
            if (sky == null || !SkyRuntime.Supported) return;
            _weather = AtmosphereWeather.Lerp(weather, targetWeather, weatherBlend);
            _grade = ResolveGrade(_weather);
            _scoped = true;
            if (!sky.VolumetricClouds || EffectiveCloudShadow <= 0)
                CloudShadow.Invalidate();

            if (keyLight && keyLight.type == LightType.Directional)
            {
                _driven = keyLight;
                _oldSun = RenderSettings.sun;
                _ownsSun = true;
                _rotation = _driven.transform.rotation;
                _intensity = _driven.intensity;
                _color = _driven.color;
                _temperature = _driven.useColorTemperature;
                RenderSettings.sun = _driven;

                var sun = SunDirection;
                var light = sun.y >= 0 ? sun : -sun;
                var weatherState = CurrentWeather;
                var air = atmosphere ? atmosphere : sky.Atmosphere;
                var rgb = DirectTransmission(light.y, air ? air.rayleigh : 1,
                    (air ? air.mie : 1) * weatherState.haze, air ? air.ozone : 1);
                rgb *= sun.y >= 0 ? Color.white : new Color(0.47f, 0.67f, 1);
                float peak = Mathf.Max(0.001f, rgb.maxColorComponent);
                _driven.transform.rotation = Quaternion.LookRotation(-light,
                    Mathf.Abs(light.y) > 0.9999f ? Vector3.forward : Vector3.up);
                _driven.useColorTemperature = false;
                _driven.color = new Color(rgb.r / peak, rgb.g / peak, rgb.b / peak).gamma;
                _driven.intensity = peak * Mathf.Max(0, sun.y >= 0 ? sunlight : moonlight * Mathf.Clamp01(moonPhase))
                    * Mathf.SmoothStep(0, 1, light.y * 24) * (sky.VolumetricClouds ? weatherState.Sunlight : 1)
                    * Mathf.Max(0, keyIntensity?.Evaluate(hours) ?? 1);
                if (sky.VolumetricClouds && weatherState.cloudCover > 0 && weatherState.cloudDensity > 0 &&
                    SkyCloudShadow.Eligible(this)) CloudShadow.Apply(this, sun);
            }
            _environment?.Apply(this);
        }

        void EndCamera(ScriptableRenderContext context, Camera camera) => CameraGrade.Restore(camera);

        void End(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (_contextDepth > 0 && --_contextDepth == 0) Restore();
        }

        void Restore()
        {
            _scoped = false;
            CameraGrade.Restore();
            CloudShadow.Restore();
            bool current = gameObject.scene == SceneManager.GetActiveScene();
            _environment?.Restore(current);
            if (!_ownsSun) return;
            if (current && RenderSettings.sun == _driven) RenderSettings.sun = _oldSun;
            if (_driven)
            {
                _driven.transform.rotation = _rotation;
                _driven.color = _color;
                _driven.intensity = _intensity;
                _driven.useColorTemperature = _temperature;
            }
            _ownsSun = false;
            _driven = null;
        }

        // Same optical coefficients as SkyMedium.hlsl. Integrate the solar path once on the CPU
        // so a time jump also affects this frame's direct lighting without waiting for a readback.
        public static Color DirectTransmission(float cosine, float rayleigh, float mie, float ozone)
        {
            if (cosine < 0) return Color.black;
            const float radius = 6360;
            const int count = 24;
            float b = radius * Mathf.Clamp01(cosine);
            float distance = Mathf.Sqrt(b * b + 100 * (2 * radius + 100)) - b;
            float r = 0, m = 0, o = 0;
            for (int i = 0; i < count; i++)
            {
                float s = distance * ((i + 0.5f) * (i + 0.5f) / (count * count));
                float length = distance * (2 * i + 1) / (count * count);
                float h = Mathf.Sqrt(radius * radius + s * (2 * b + s)) - radius;
                r += length * Mathf.Exp(-h / 8);
                m += length * Mathf.Exp(-h / 1.2f);
                o += length * Mathf.Clamp01(1 - Mathf.Abs(h - 25) / 15);
            }
            r *= Mathf.Max(0, rayleigh);
            m *= Mathf.Max(0, mie) * 0.00444f;
            o *= Mathf.Max(0, ozone);
            return new Color(Mathf.Exp(-0.005802f * r - m - 0.00065f * o),
                Mathf.Exp(-0.013558f * r - m - 0.001881f * o),
                Mathf.Exp(-0.0331f * r - m - 0.000085f * o));
        }
    }
}
