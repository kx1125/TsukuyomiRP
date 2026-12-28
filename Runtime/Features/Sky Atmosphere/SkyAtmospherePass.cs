using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    [Serializable, InjectionPoint(InjectionPoint.BeforeSkybox)]
    public sealed class SkyAtmospherePass : RenderPassDefinition
    {
        public SkyAtmospherePass() => InjectionPoint = InjectionPoint.BeforeSkybox;
        public override string Name => "Sky Atmosphere";
        public override string MenuPath => "Environment/Sky Atmosphere";
        [Tooltip("Used when the active scene's Time Of Day has no atmosphere profile.")]
        public TsukuyomiAtmosphereProfile Atmosphere;
        [Tooltip("Weather when there is no Time Of Day component.")]
        public AtmosphereWeather Weather = AtmosphereWeather.Fair;
        public bool AerialPerspective = true;
        [Range(0.1f, 64)] public float AerialDistanceKm = 24;
        public bool VolumetricClouds = true;
        public bool SceneView = true;
        [Range(12, 64)] public int SkySteps = 36;
        [Range(8, 64)] public int ScatteringDirections = 32;
        [Range(8, 64)] public int CloudSteps = 32;
        [Tooltip("Samples toward the sun or moon per occupied cloud sample.")]
        [Range(3, 10)] public int CloudLightSteps = 6;
        [Tooltip("Reproject an interleaved quarter of the rays each update. A new or invalid history starts at full resolution.")]
        public bool TemporalClouds = true;
        public CloudResolution CloudMap = CloudResolution.Medium;
        public enum CloudResolution { Low = 256, Medium = 512, High = 1024, Ultra = 2048 }
        public override IRenderPassRuntime CreateRuntime() => new SkyRuntime(this);
    }

    internal sealed class SkyRuntime : GraphFeaturePass
    {
        const GraphicsFormat Half = GraphicsFormat.R16G16B16A16_SFloat;
        const GraphicsFormat Packed = GraphicsFormat.B10G11R11_UFloatPack32;
        const GraphicsFormatUsage Usage = GraphicsFormatUsage.Sample | GraphicsFormatUsage.LoadStore | GraphicsFormatUsage.Linear;
        internal const string Capability = "Tsukuyomi.SkyAtmosphere";
        internal const string AerialCapability = "Tsukuyomi.AerialPerspective";
        internal static bool Supported => SystemInfo.supportsComputeShaders && SystemInfo.IsFormatSupported(Half, Usage);
        internal static readonly int SkyId = Shader.PropertyToID("_TsSkyRadiance");
        internal static readonly int CloudsId = Shader.PropertyToID("_TsSkyClouds");
        internal static readonly int AerialId = Shader.PropertyToID("_TsukuyomiAerialLut");
        internal static readonly int AirRGBId = Shader.PropertyToID("_TsukuyomiAirTransmission");
        static readonly int TransmissionOutputId = Shader.PropertyToID("_SkyTransmissionOutput");
        internal static readonly int TransmissionId = Shader.PropertyToID("_TsSkyTransmittance");
        static readonly int ScatterId = Shader.PropertyToID("_TsSkyMultiple");
        static readonly int OutputId = Shader.PropertyToID("_SkyOutput");
        static readonly int VolumeId = Shader.PropertyToID("_SkyVolumeOutput");
        static readonly int NoiseOutId = Shader.PropertyToID("_SkyNoiseOutput");
        static readonly int QualityId = Shader.PropertyToID("_SkyQuality");

        static readonly int ShadowMapId = Shader.PropertyToID("_SkyAirShadow");
        static readonly int ShadowUId = Shader.PropertyToID("_SkyAirShadowU");
        static readonly int ShadowVId = Shader.PropertyToID("_SkyAirShadowV");
        static readonly int ShadowMixId = Shader.PropertyToID("_SkyAirShadowMix");

        readonly SkyAtmospherePass _settings;
        readonly Dictionary<Camera, Cache> _caches = new();
        ComputeShader _shader;
        Material _composite;
        RTHandle _blackVolume;
        TsukuyomiAtmosphereProfile _default;
        GraphicsFormat _format;
        Kernels _kernels;
        SkyParameters _state, _world;
        TsukuyomiTimeOfDay _clock;
        bool _active, _aerial, _clouds, _temporalClouds, _worldClouds, _separateWorld;
        bool DepthEffect => _aerial || (_clouds && _state.Flight);
        public override string Name => "Atmosphere LUTs";

        public SkyRuntime(SkyAtmospherePass settings) => _settings = settings;

        public override void Build(PassPlanBuilder plan)
        {
            var tables = plan.Add(this, RenderPassEvent.BeforeRenderingPrePasses - 2);
            plan.Provides(tables, Capability);
            var sky = plan.Add(new SkyDraw(this), RenderPassEvent.AfterRenderingSkybox);
            plan.After(sky, tables);
            var aerial = plan.Add(new SkyAerial(this), RenderPassEvent.AfterRenderingSkybox);
            plan.Provides(aerial, AerialCapability);
            plan.After(aerial, sky);
            plan.After(plan.Add(new SkyClear(this), RenderPassEvent.AfterRenderingTransparents), aerial);
        }

        public override void Initialize()
        {
            if (!Supported) return;
            _format = SystemInfo.IsFormatSupported(Packed, Usage) ? Packed : Half;
            _shader = Resources.Load<ComputeShader>("TsukuyomiSky/SkyAtmosphere");
            var shader = Resources.Load<Shader>("TsukuyomiSky/SkyComposite");
            if (!_shader || !shader || !shader.isSupported) return;
            _kernels = new Kernels(_shader);
            _composite = CoreUtils.CreateEngineMaterial(shader);
            if (SystemInfo.supports3DTextures) _blackVolume = RTHandles.Alloc(CoreUtils.blackVolumeTexture);
            _default = ScriptableObject.CreateInstance<TsukuyomiAtmosphereProfile>();
            _default.hideFlags = HideFlags.HideAndDontSave;
        }

        public override void PrepareRecording(in PassCameraContext context, ref RenderingData data)
        {
            _active = _aerial = _clouds = false;
            var camera = context.Camera;
            if (!_composite || !camera || context.Frame.CameraData.renderType != CameraRenderType.Base ||
                camera.clearFlags != CameraClearFlags.Skybox || context.Frame.CameraData.isPreviewCamera ||
                camera.cameraType == CameraType.Reflection || camera.stereoEnabled ||
                (camera.cameraType == CameraType.SceneView && !_settings.SceneView)) return;
            var volume = context.Volumes?.GetComponent<TsukuyomiSkyAtmosphereVolume>();
            if (volume != null && volume.enable.overrideState && !volume.enable.value)
            {
                if (_caches.TryGetValue(camera, out var previous)) previous.Clouds.Invalidate();
                return;
            }

            _clock = TsukuyomiTimeOfDay.Active;
            var p = _clock && _clock.atmosphere ? _clock.atmosphere : _settings.Atmosphere;
            if (!p) p = _default;
            _state = new SkyParameters(_settings, p, _clock, camera, volume);
            _world = _clock && _clock.linkWeather && _clock.IsEnvironmentSource(camera)
                ? new SkyParameters(_settings, p, _clock, camera, null) : _state;
            // Linked probes use a stable sampling grid even when the visible cloud layers
            // use different resolutions or a local volume clears the camera's clouds.
            _separateWorld = (_world.Flight && _clock && _clock.linkWeather) ||
                !_world.Air.Equals(_state.Air) || !_world.SameLighting(_state) || !_world.SameClouds(_state);
            if (_clock && _clock.daylight && _clock.daylightWeight > 0 && context.AllowsPostProcessing)
            {
                float weight = volume != null && volume.daylightWeight.overrideState ? volume.daylightWeight.value : 1;
                _clock.CameraGrade.Apply(camera, context.Volumes, _clock.CurrentGrade, weight);
            }
            _active = true;
            _aerial = _settings.AerialPerspective && _state.Aerial.z > 0 && SystemInfo.supports3DTextures && !camera.orthographic;
            bool clouds = _settings.VolumetricClouds && SystemInfo.supports3DTextures &&
                SystemInfo.IsFormatSupported(GraphicsFormat.R8G8B8A8_UNorm, Usage);
            _clouds = clouds && _state.Wind.z > 0 && _state.Cloud.w > 0;
            _worldClouds = clouds && _world.Wind.z > 0 && _world.Cloud.w > 0;
            _temporalClouds = volume != null && volume.temporalClouds.overrideState
                ? volume.temporalClouds.value : _settings.TemporalClouds;
        }

        public override bool IsActive(in FrameContext frame) => _active;
        public override void Deactivate(Camera camera) { _active = _aerial = _clouds = false; _clock = null; }
        public override void ReleaseCamera(Camera camera) => _caches.Remove(camera);
        public override void Dispose()
        {
            CoreUtils.Destroy(_composite);
            _blackVolume?.Release();
            _blackVolume = null;
            CoreUtils.Destroy(_default);
            _caches.Clear();
        }

        readonly struct Kernels
        {
            public readonly int Transmit, Scatter, Sky, Aerial, AerialRGB, Noise, Shadow, Environment, Stack;
            public readonly SkyCloudInterior.Kernels Interior;
            public readonly SkyCloudHistory.Kernels Clouds;
            public Kernels(ComputeShader cs)
            {
                Transmit = cs.FindKernel("Transmittance");
                Scatter = cs.FindKernel("MultiScattering");
                Sky = cs.FindKernel("SkyView");
                Aerial = cs.FindKernel("AerialPerspective");
                AerialRGB = cs.FindKernel("AerialPerspectiveRGB");
                Noise = cs.FindKernel("CloudNoise");
                Clouds = new SkyCloudHistory.Kernels(cs);
                Stack = cs.FindKernel("CloudStack");
                Interior = new SkyCloudInterior.Kernels(cs);
                Shadow = cs.FindKernel("CloudShadow");
                Environment = cs.FindKernel("Environment");
            }
        }

        // RTHandles belong to the camera's ResourceHub. A camera cut does not invalidate a
        // world-space LUT. Texture replacement and changes in physical inputs do.
        sealed class Cache
        {
            public RTHandle Transmission, Scatter, Sky, Volume, AirRGB, Noise, ShadowA, ShadowB;
            public readonly SkyCloudStack Clouds = new();
            public readonly SkyCloudInterior Interior = new();
            public SkyParameters State;
            public Vector4 Quality;
            public Color Sunlight, Moonlight;
            public bool Initialized, HasAerial;
            public RTHandle AirShadow;
            public Vector4 U, V;
            public float Mix;
        }

        internal static TextureHandle Import(in FeatureGraphContext graph, string name, int width, int height,
            GraphicsFormat format, ref RTHandle stored, out bool changed, int slices = 1, bool wrap = false,
            bool tile = false)
        {
            var desc = new RenderTextureDescriptor(width, height, format, 0)
            {
                enableRandomWrite = true, msaaSamples = 1, volumeDepth = slices,
                dimension = slices > 1 ? TextureDimension.Tex3D : TextureDimension.Tex2D
            };
            RTHandle handle = graph.ResourceHub.GetOrCreateHistoryTexture(name, desc);
            changed = !ReferenceEquals(handle, stored);
            if (changed)
            {
                handle.rt.filterMode = FilterMode.Bilinear;
                handle.rt.wrapMode = tile ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                if (wrap) handle.rt.wrapModeU = TextureWrapMode.Repeat;
                stored = handle;
            }
            return graph.RenderGraph.ImportTexture(handle);
        }

        sealed class LutData
        {
            public ComputeShader Shader;
            public Kernels Kernels;
            public SkyParameters State;
            public Vector4 Quality;
            public TextureHandle Transmission, Scatter, Sky, Aerial, AirRGB, Noise, AirShadow, CaptureClouds;
            public Vector4 U, V;
            public float Mix;
            public bool WriteTransmission, WriteScatter, WriteSky, WriteAerial, WriteNoise;
            public Cache Cache;
        }

        public override void RecordGraph(in FeatureGraphContext graph)
        {
            var camera = graph.CameraData.camera;
            if (!_caches.TryGetValue(camera, out Cache cache)) _caches.Add(camera, cache = new Cache());
            var frame = graph.FrameData.GetOrCreate<SkyFrame>();
            frame.State = _state;
            frame.Material = _composite;
            var transmission = Import(graph, "Tsukuyomi Transmittance", 256, 64, _format, ref cache.Transmission, out bool t);
            var scatter = Import(graph, "Tsukuyomi Multi Scattering", 32, 32, _format, ref cache.Scatter, out bool m);
            frame.Sky = Import(graph, "Tsukuyomi Sky View", 128, 128, _format, ref cache.Sky, out bool s, wrap: true);
            int width = _settings.CloudMap switch
            {
                SkyAtmospherePass.CloudResolution.Low => 256,
                SkyAtmospherePass.CloudResolution.High => 1024,
                SkyAtmospherePass.CloudResolution.Ultra => 2048,
                _ => 512
            };
            var quality = new Vector4(Mathf.Clamp(_settings.SkySteps, 12, 64),
                Mathf.Clamp(_settings.ScatteringDirections, 8, 64), Mathf.Clamp(_settings.CloudSteps, 8, 64), width);
            var last = cache.State;
            t |= !cache.Initialized || last.Air.x != _state.Air.x || last.Air.y != _state.Air.y || last.Air.z != _state.Air.z;
            m |= t || last.Air.w != _state.Air.w || cache.Quality.y != quality.y;
            s |= m || !_state.SameLighting(last) || cache.Quality.x != quality.x;
            if (t || last.Sun.y != _state.Sun.y)
            {
                var air = _state.Air;
                cache.Sunlight = TsukuyomiTimeOfDay.DirectTransmission(Mathf.Max(0, _state.Sun.y), air.x, air.y, air.z);
                cache.Moonlight = new Color(0.47f, 0.67f, 1) *
                    TsukuyomiTimeOfDay.DirectTransmission(Mathf.Max(0, _state.Moon.y), air.x, air.y, air.z);
            }
            frame.DirectSun = cache.Sunlight;
            frame.DirectMoon = cache.Moonlight;
            bool a = false, n = false;
            TextureHandle noise = default;
            RTHandle shadow = null;
            Vector4 u = default, v = default;
            float mix = 0;
            if (_aerial)
            {
                frame.Aerial = Import(graph, "Tsukuyomi Aerial Perspective", 64, 32, Half, ref cache.Volume, out a, 32, true);
                if (_state.Spectral)
                {
                    frame.AirRGB = Import(graph, "Tsukuyomi Air Transmission", 64, 32, Half,
                        ref cache.AirRGB, out bool rgbChanged, 32, true);
                    a |= rgbChanged;
                }
                if (_clock && _clock.aerialCloudShadow > 0 && _clock.CloudShadow.Applied != null)
                {
                    shadow = _clock.CloudShadow.Applied;
                    _clock.CloudShadow.Projection(camera.transform.position, _state.KmPerUnit, out u, out v);
                    mix = Mathf.Clamp01(_clock.aerialCloudShadow);
                }
                a |= s || !cache.HasAerial || !last.Aerial.Equals(_state.Aerial) ||
                    cache.AirShadow != shadow || cache.Mix != mix || !cache.U.Equals(u) || !cache.V.Equals(v);
            }
            if (_clouds || _worldClouds)
                noise = Import(graph, "Tsukuyomi Sky Noise", 64, 64, GraphicsFormat.R8G8B8A8_UNorm, ref cache.Noise, out n, 64, tile: true);
            if (s || a || n)
            {
                using var node = graph.AddCompute<LutData>("Tsukuyomi Atmosphere LUTs");
                var data = node.Data;
                data.Shader = _shader;
                data.Kernels = _kernels;
                data.State = _state;
                data.Cache = cache;
                data.Quality = quality;
                data.WriteTransmission = t;
                data.WriteScatter = m;
                data.WriteSky = s;
                data.WriteAerial = a;
                if (a)
                {
                    data.AirShadow = node.ReadTexture(shadow != null ? graph.RenderGraph.ImportTexture(shadow) :
                        graph.RenderGraph.defaultResources.whiteTexture);
                    data.U = u;
                    data.V = v;
                    data.Mix = mix;
                }
                data.WriteNoise = n;
                data.Transmission = node.Resources.UseTexture(transmission, t ? AccessFlags.ReadWrite : AccessFlags.Read);
                data.Scatter = node.Resources.UseTexture(scatter, m ? AccessFlags.ReadWrite : AccessFlags.Read);
                data.Sky = node.Resources.UseTexture(frame.Sky, s ? AccessFlags.ReadWrite : AccessFlags.Read);
                data.Aerial = a ? node.Resources.UseTexture(frame.Aerial, AccessFlags.WriteAll) : default;
                data.AirRGB = a && frame.AirRGB.IsValid()
                    ? node.Resources.UseTexture(frame.AirRGB, AccessFlags.WriteAll) : default;
                data.Noise = n ? node.Resources.UseTexture(noise, AccessFlags.WriteAll) : default;
                node.SetRenderFunc(static (d, ctx) => Dispatch(d, ctx.cmd));
            }
            cache.HasAerial = _aerial;
            if (_clouds)
            {
                cache.Interior.Record(graph, frame, _shader, _kernels.Interior, transmission, noise, n, _clock);
                cache.Clouds.Record(graph, frame, _shader, _kernels.Clouds, _kernels.Stack,
                    transmission, noise, quality, _temporalClouds, n, a);
            }
            else
            {
                cache.Interior.Invalidate();
                cache.Clouds.Invalidate();
            }

            bool isSource = _clock && _clock.IsEnvironmentSource(camera);
            if (isSource && _clock.castCloudShadows)
            {
                if (_worldClouds && _world.Sun.y > 0.04f && SkyCloudShadow.Eligible(_clock) &&
                    SystemInfo.IsFormatSupported(SkyCloudShadow.Format, Usage))
                    _clock.CloudShadow.Record(graph, _clock, _world, _shader, _kernels.Shadow, noise, n,
                        ref cache.ShadowA, ref cache.ShadowB);
                else _clock.CloudShadow.Invalidate();
            }
            if (isSource && (_clock.updateAmbient || _clock.updateReflections) &&
                _clock.Environment.ShouldCapture(camera, _world, _worldClouds, _clock, out bool snap, out float interval))
            {
                TextureHandle sky = frame.Sky, clouds = frame.Clouds;
                if (_separateWorld) WorldCapture(graph, quality, noise, out sky, out clouds);
                _clock.Environment.Record(graph, _shader, _kernels.Environment, _clock, _world, sky, clouds, snap, interval);
            }
        }

        static TextureDesc CaptureTable(int w, int h, GraphicsFormat format, string name)
        {
            var desc = TextureDescriptors.Color2D(w, h, format, name, FilterMode.Bilinear, randomWrite: true);
            // The zenith sample lands exactly at V=1. Repeating it mixes the underside of the sky into cloud fill.
            desc.wrapMode = TextureWrapMode.Clamp;
            return desc;
        }

        // A camera override may change the visible clouds, including removing them altogether.
        // Only on a scheduled readback, rebuild the world sky for the small 32px reflection faces.
        // No additional pass, allocation or trace is needed in the ordinary shared-sky case.
        static TextureDesc WorldAir(string name)
        {
            var desc = CaptureTable(64, 32, Half, name);
            desc.dimension = TextureDimension.Tex3D;
            desc.slices = 32;
            return desc;
        }

        void WorldCapture(in FeatureGraphContext graph, Vector4 quality, TextureHandle noise,
            out TextureHandle sky, out TextureHandle clouds)
        {
            using var node = graph.AddCompute<LutData>("Tsukuyomi World Weather");
            var d = node.Data;
            d.Shader = _shader;
            d.Kernels = _kernels;
            d.Cache = null;
            d.State = _world;
            quality.w = 256;
            d.Quality = quality;
            d.WriteTransmission = d.WriteScatter = d.WriteSky = true;
            d.WriteNoise = false;
            d.WriteAerial = _worldClouds && _aerial && _world.FarAir.x > 0;
            d.Aerial = d.AirRGB = default;
            if (d.WriteAerial)
            {
                d.AirShadow = node.ReadTexture(graph.RenderGraph.defaultResources.whiteTexture);
                d.Mix = 0;
                d.U = d.V = default;
                d.Aerial = node.Resources.CreateTexture(WorldAir("World Air"), AccessFlags.WriteAll);
                if (_world.Spectral)
                    d.AirRGB = node.Resources.CreateTexture(WorldAir("World Air Transmission"), AccessFlags.WriteAll);
            }
            d.Transmission = node.Resources.CreateTexture(CaptureTable(256, 64, _format, "World Transmission"), AccessFlags.WriteAll);
            d.Scatter = node.Resources.CreateTexture(CaptureTable(32, 32, _format, "World Scattering"), AccessFlags.WriteAll);
            sky = d.Sky = node.Resources.CreateTexture(CaptureTable(128, 128, _format, "World Sky"), AccessFlags.WriteAll);
            clouds = default;
            if (_worldClouds)
            {
                d.Noise = node.ReadTexture(noise);
                clouds = node.Resources.CreateTexture(CaptureTable(256, 128, Half, "World Clouds"), AccessFlags.WriteAll);
            }
            d.CaptureClouds = clouds;
            node.SetRenderFunc(static (data, ctx) => Dispatch(data, ctx.cmd));
        }

        static void Dispatch(LutData data, ComputeCommandBuffer cmd)
        {
            var k = data.Kernels;
            var cs = data.Shader;
            data.State.Bind(cmd, cs);
            cmd.SetComputeVectorParam(cs, QualityId, data.Quality);
            if (data.WriteTransmission)
            {
                cmd.SetComputeTextureParam(cs, k.Transmit, OutputId, data.Transmission);
                cmd.DispatchCompute(cs, k.Transmit, 32, 8, 1);
            }
            if (data.WriteScatter)
            {
                cmd.SetComputeTextureParam(cs, k.Scatter, TransmissionId, data.Transmission);
                cmd.SetComputeTextureParam(cs, k.Scatter, OutputId, data.Scatter);
                cmd.DispatchCompute(cs, k.Scatter, 4, 4, 1);
            }
            if (data.WriteSky)
            {
                cmd.SetComputeTextureParam(cs, k.Sky, TransmissionId, data.Transmission);
                cmd.SetComputeTextureParam(cs, k.Sky, ScatterId, data.Scatter);
                cmd.SetComputeTextureParam(cs, k.Sky, OutputId, data.Sky);
                cmd.DispatchCompute(cs, k.Sky, 16, 16, 1);
            }
            if (data.WriteAerial)
            {
                int kernel = data.AirRGB.IsValid() ? k.AerialRGB : k.Aerial;
                if (data.AirRGB.IsValid())
                    cmd.SetComputeTextureParam(cs, kernel, TransmissionOutputId, data.AirRGB);
                cmd.SetComputeTextureParam(cs, kernel, ShadowMapId, data.AirShadow);
                cmd.SetComputeVectorParam(cs, ShadowUId, data.U);
                cmd.SetComputeVectorParam(cs, ShadowVId, data.V);
                cmd.SetComputeFloatParam(cs, ShadowMixId, data.Mix);
                cmd.SetComputeTextureParam(cs, kernel, TransmissionId, data.Transmission);
                cmd.SetComputeTextureParam(cs, kernel, ScatterId, data.Scatter);
                cmd.SetComputeTextureParam(cs, kernel, VolumeId, data.Aerial);
                cmd.DispatchCompute(cs, kernel, 8, 4, 1);
                if (data.Cache != null)
                {
                    data.Cache.AirShadow = data.Mix > 0 ? (RTHandle)data.AirShadow : null;
                    data.Cache.U = data.U;
                    data.Cache.V = data.V;
                    data.Cache.Mix = data.Mix;
                }
            }
            if (data.WriteNoise)
            {
                cmd.SetComputeTextureParam(cs, k.Noise, NoiseOutId, data.Noise);
                cmd.DispatchCompute(cs, k.Noise, 16, 16, 16);
            }
            if (data.Cache == null)
            {
                if (data.CaptureClouds.IsValid())
                {
                    int kernel = k.Clouds.Full;
                    cmd.SetComputeIntParam(cs, SkyCloudHistory.LayerId, data.State.Flight ? 4 : 0);
                    cmd.SetComputeTextureParam(cs, kernel, TransmissionId, data.Transmission);
                    cmd.SetComputeTextureParam(cs, kernel, SkyId, data.Sky);
                    cmd.SetComputeTextureParam(cs, kernel, SkyCloudShadow.Noise, data.Noise);
                    SkyCloudHistory.BindAir(cmd, cs, kernel, data.Aerial, data.AirRGB, data.Noise);
                    // The shared weather probe excludes camera-local emitters.
                    cmd.SetComputeVectorParam(cs, SkyCloudInterior.GridId, Vector4.zero);
                    cmd.SetComputeTextureParam(cs, kernel, SkyCloudInterior.LightId, data.Noise);
                    cmd.SetComputeTextureParam(cs, kernel, OutputId, data.CaptureClouds);
                    cmd.DispatchCompute(cs, kernel, 32, 16, 1);
                }
                return;
            }
            data.Cache.State = data.State;
            data.Cache.Quality = data.Quality;
            data.Cache.Initialized = true;
        }

        sealed class SkyDraw : GraphFeaturePass
        {
            readonly SkyRuntime _owner;
            public SkyDraw(SkyRuntime owner) => _owner = owner;
            public override string Name => "Atmosphere Sky";
            public override bool IsActive(in FrameContext frame) => _owner._active;
            sealed class Data { public SkyFrame Sky; }

            public override void RecordGraph(in FeatureGraphContext graph)
            {
                var sky = graph.FrameData.Get<SkyFrame>();
                using var draw = graph.AddRaster<Data>("Tsukuyomi Sky");
                draw.Data.Sky = sky;
                sky.Read(draw.Builder);
                draw.Builder.UseAllGlobalTextures(true);
                draw.ColorAttachment(graph.Resources.ActiveColor, access: AccessFlags.ReadWrite);
                draw.DepthAttachment(graph.Resources.ActiveDepth, AccessFlags.Read);
                draw.SetRenderFunc(static (d, ctx) => d.Sky.Draw(ctx.cmd));
            }
        }

        sealed class SkyAerial : GraphFeaturePass
        {
            readonly SkyRuntime _owner;
            public SkyAerial(SkyRuntime owner) => _owner = owner;
            public override string Name => "Aerial Perspective";
            public override bool IsActive(in FrameContext frame) => _owner.DepthEffect;
            readonly TextureSlot _depth = TextureSlot.Read("Depth", BuiltinTexture.CameraDepthTexture);
            public override void CollectTextureSlots(List<TextureSlot> slots) => slots.Add(_depth);
            sealed class Data { public SkyFrame Sky; public TextureHandle Depth; }

            public override void RecordGraph(in FeatureGraphContext graph)
            {
                var sky = graph.FrameData.Get<SkyFrame>();
                using var draw = graph.AddRaster<Data>("Tsukuyomi Aerial Perspective");
                draw.Data.Sky = sky;
                draw.Data.Depth = draw.ReadTexture(_depth);
                sky.ReadDepthClouds(draw.Builder, true);
                if (sky.Aerial.IsValid())
                {
                    draw.ReadTexture(sky.Aerial);
                    draw.Builder.SetGlobalTextureAfterPass(sky.Aerial, AerialId);
                }
                if (sky.AirRGB.IsValid())
                {
                    draw.ReadTexture(sky.AirRGB);
                    draw.Builder.SetGlobalTextureAfterPass(sky.AirRGB, AirRGBId);
                }
                draw.Builder.UseAllGlobalTextures(true);
                draw.Builder.AllowGlobalStateModification(true);
                draw.ColorAttachment(graph.Resources.ActiveColor, access: AccessFlags.ReadWrite);
                draw.SetRenderFunc(static (d, ctx) => d.Sky.DrawAerial(ctx.cmd, d.Depth));
            }
        }

        sealed class SkyClear : GraphFeaturePass
        {
            readonly SkyRuntime _owner;
            public SkyClear(SkyRuntime owner) => _owner = owner;
            public override string Name => "Clear Aerial Perspective";
            public override bool IsActive(in FrameContext frame) => _owner.DepthEffect;
            sealed class Data { }
            public override void RecordGraph(in FeatureGraphContext graph)
            {
                var black = graph.RenderGraph.ImportTexture(_owner._blackVolume);
                using var node = graph.AddRaster<Data>("Tsukuyomi Clear Aerial Perspective");
                node.Builder.AllowGlobalStateModification(true);
                node.Builder.SetGlobalTextureAfterPass(black, AerialId);
                node.Builder.SetGlobalTextureAfterPass(black, AirRGBId);
                var empty = graph.RenderGraph.defaultResources.blackTexture;
                node.Builder.SetGlobalTextureAfterPass(empty, SkyFrame.LowId);
                node.Builder.SetGlobalTextureAfterPass(empty, SkyFrame.MiddleId);
                node.Builder.SetGlobalTextureAfterPass(empty, SkyFrame.IceId);
                node.Builder.SetGlobalTextureAfterPass(black, SkyFrame.NoiseId);
                node.Builder.SetGlobalTextureAfterPass(black, SkyCloudInterior.LightId);
                node.SetRenderFunc(static (_, ctx) =>
                {
                    ctx.cmd.SetGlobalVector(SkyParameters.AerialId, Vector4.zero);
                    ctx.cmd.SetGlobalVector(SkyFrame.FlightId, Vector4.zero);
                    ctx.cmd.SetGlobalVector(SkyCloudInterior.GridId, Vector4.zero);
                });
            }
        }
    }
}
