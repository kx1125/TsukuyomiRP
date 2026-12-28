using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace Tsukuyomi.Rendering
{
    /// <summary>One scene environment, sourced from one designated camera, never from a mirror or overlay.</summary>
    internal sealed class SkyEnvironment : IDisposable
    {
        const int Side = 32;
        const int Count = (Side * Side * 4 - 1) / 3 * 6; // all faces and all mip levels
        static readonly Unity.Profiling.ProfilerMarker Present = new("Tsukuyomi.SkyEnvironment.Present");
        static readonly int Cube = Shader.PropertyToID("_SkyCubeFaces");
        static readonly int Capture = Shader.PropertyToID("_SkyCapture");
        readonly Action<AsyncGPUReadbackRequest> _callback;
        Cubemap _cube;
        // Swap readback and target buffers only after validating the result. Interpolate the
        // displayed values in place, so a new target can interrupt a blend without a pop.
        readonly Color[] _shown = new Color[Count];
        Color[] _target = new Color[Count], _incoming = new Color[Count];
        SphericalHarmonicsL2 _probe, _goal, _incomingProbe, _originalProbe;
        Camera _source;
        AtmosphereWeather _world;
        int _cut;
        bool _ready, _snap, _upload, _reflectionValid;
        bool _hasEnvironment, _blending;
        float _captureInterval;
        double _lastCapture, _lastStep, _finish;
        AmbientMode _mode;
        DefaultReflectionMode _reflectionMode;
        Texture _reflection;
        float _intensity;
        bool _disposed, _pending, _ambientApplied, _reflectionApplied, _retry;
        SkyParameters _sample;
        bool _hasClouds;

        public SkyEnvironment() => _callback = Received;

        // A pending request can complete before the next camera, so keep invalidation
        // independent of the retry bit that is cleared when a readback succeeds.
        bool _requested;
        public void RequestUpdate() => _requested = true;

        // Keep edits to tint/air and slow cloud motion inside the normal budget. Spend
        // more of it near the horizon and while the sky's direct transmission changes.
        float Interval(TsukuyomiTimeOfDay clock, in SkyParameters state)
        {
            float normal = Mathf.Max(0.05f, clock.environmentInterval);
            if (!clock.smoothEnvironment) return normal;
            float fast = Mathf.Clamp(clock.twilightInterval, 0.05f, normal);
            float twilight = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.04f, 0.26f, Mathf.Abs(state.Sun.y)));
            float weather = Mathf.Max(Mathf.Abs(state.Wind.w - _sample.Wind.w) * 14,
                Mathf.Abs(state.Air.y - _sample.Air.y) * 6);
            return Mathf.Lerp(normal, fast, Mathf.Max(twilight, weather));
        }

        bool Discontinuous(Vector3 sun, float cover, float density, float haze) =>
            Vector3.Dot(_sample.Sun, sun) < 0.99619f || Mathf.Abs(_sample.Wind.z - cover) > 0.1f ||
            Mathf.Abs(_sample.Cloud.w - density) > 0.35f || Mathf.Abs(_sample.Air.y - haze) > 0.5f;

        sealed class CaptureData
        {
            public ComputeShader Shader;
            public int Kernel;
            public TextureHandle Sky, Clouds;
            public BufferHandle Buffer;
            public bool HasClouds, Flight;
        }

        sealed class Download
        {
            public BufferHandle Buffer;
            public SkyEnvironment Owner;
            public SkyParameters Sample;
            public Camera Source;
            public AtmosphereWeather Weather;
            public bool HasClouds, Snap;
            public float Interval;
            public int Cut;
        }

        public bool ShouldCapture(Camera source, in SkyParameters state, bool clouds, TsukuyomiTimeOfDay clock,
            out bool snap, out float interval)
        {
            snap = _requested || !_hasEnvironment || source != _source || UpscalingController.Revision(source) != _cut ||
                _hasClouds != clouds || Discontinuous(state.Sun, state.Wind.z, state.Cloud.w, state.Air.y);
            interval = Interval(clock, state);
            if (_disposed || _pending || _ready || !SystemInfo.supportsAsyncGPUReadback) return false;
            if (snap) return true;
            if (Time.realtimeSinceStartupAsDouble < _lastCapture + interval) return false;
            return _retry || !_sample.Air.Equals(state.Air) || !_sample.SameLighting(state) ||
                (clouds && !_sample.SameClouds(state));
        }

        public void Record(in FeatureGraphContext graph, ComputeShader cs, int kernel, TsukuyomiTimeOfDay clock,
            in SkyParameters state, TextureHandle sky, TextureHandle layer, bool snap, float interval)
        {
            bool clouds = layer.IsValid();
            var source = graph.CameraData.camera;
            BufferHandle target = graph.RenderGraph.CreateBuffer(new BufferDesc(Count, 16) { name = "Tsukuyomi Sky Cube" });
            using (var pass = graph.AddCompute<CaptureData>("Tsukuyomi Sky Environment"))
            {
                var data = pass.Data;
                data.Shader = cs;
                data.Kernel = kernel;
                data.Sky = pass.ReadTexture(sky);
                data.Clouds = pass.ReadTexture(clouds ? layer : graph.RenderGraph.defaultResources.blackTexture);
                data.HasClouds = clouds;
                data.Flight = state.Flight;
                data.Buffer = pass.Resources.UseBuffer(target, AccessFlags.WriteAll);
                pass.SetRenderFunc(static (d, ctx) =>
                {
                    var cmd = ctx.cmd;
                    cmd.SetComputeTextureParam(d.Shader, d.Kernel, SkyRuntime.SkyId, d.Sky);
                    cmd.SetComputeTextureParam(d.Shader, d.Kernel, SkyRuntime.CloudsId, d.Clouds);
                    cmd.SetComputeBufferParam(d.Shader, d.Kernel, Cube, d.Buffer);
                    int offset = 0;
                    for (int size = Side, mip = 0; size > 0; size >>= 1, ++mip)
                    {
                        cmd.SetComputeVectorParam(d.Shader, Capture, new Vector4(size, mip, offset, d.HasClouds ? (d.Flight ? 2 : 1) : 0));
                        cmd.DispatchCompute(d.Shader, d.Kernel, (size + 7) / 8, (size + 7) / 8, 6);
                        offset += 6 * size * size;
                    }
                });
            }
            // Only UnsafeCommandBuffer exposes RequestAsyncReadback in Core RP 17.7.
            using var download = graph.AddUnsafe<Download>("Tsukuyomi Sky Readback");
            download.Data.Buffer = download.ReadBuffer(target);
            download.Data.Owner = this;
            download.Data.Sample = state;
            download.Data.Source = source;
            download.Data.Weather = clock.CurrentWeather;
            download.Data.Cut = UpscalingController.Revision(source);
            download.Data.Interval = interval;
            download.Data.Snap = snap;
            download.Data.HasClouds = clouds;
            download.Builder.AllowPassCulling(false);
            download.SetRenderFunc(static (d, ctx) =>
            {
                var owner = d.Owner;
                if (owner._disposed || owner._pending) return;
                owner._sample = d.Sample;
                owner._lastCapture = Time.realtimeSinceStartupAsDouble;
                owner._source = d.Source;
                owner._world = d.Weather;
                owner._cut = d.Cut;
                owner._captureInterval = d.Interval;
                owner._snap = d.Snap;
                owner._hasClouds = d.HasClouds;
                owner._requested = false;
                owner._pending = true;
                ctx.cmd.RequestAsyncReadback((GraphicsBuffer)d.Buffer, owner._callback);
            });
        }

        static Vector3 Direction(int face, float x, float y) => face switch
        {
            0 => new Vector3(1, -y, -x),
            1 => new Vector3(-1, -y, x),
            2 => new Vector3(x, 1, y),
            3 => new Vector3(x, -1, -y),
            4 => new Vector3(x, -y, 1),
            _ => new Vector3(-x, -y, -1)
        };

        void Received(AsyncGPUReadbackRequest result)
        {
            _pending = false;
            _retry = true;
            if (_disposed || result.hasError) return;
            var pixels = result.GetData<Color>();
            if (pixels.Length != Count) return;
            pixels.CopyTo(_incoming);
            int index = 0;
            _incomingProbe.Clear();
            for (int face = 0; face < 6; ++face)
            {
                // Solid angle of the sampled area on a unit cube divided by pi.
                // Use the unfiltered mip so roughness isn't convolved into diffuse twice.
                const int count = 8;
                for (int y = 0; y < count; y++)
                for (int x = 0; x < count; x++)
                {
                    float u = (x + 0.5f) * (2f / count) - 1;
                    float v = (y + 0.5f) * (2f / count) - 1;
                    var dir = Direction(face, u, v);
                    float distance = dir.magnitude;
                    float weight = 4f / (Mathf.PI * count * count * distance * distance * distance);
                    int texel = (y * 4 + 2) * Side + x * 4 + 2;
                    _incomingProbe.AddDirectionalLight(dir / distance, pixels[index + texel], weight);
                }
                index += Side * Side;
            }
            _ready = true;
            _retry = false;
        }

        // Apply at a render-context boundary, never while a camera is using the old cube.
        // SH and specular mips share one linear ramp, independent of game time scale.
        void Step(TsukuyomiTimeOfDay clock)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (_ready)
            {
                var w = clock.CurrentWeather;
                bool stale = !_source || !clock.IsEnvironmentSource(_source) ||
                    UpscalingController.Revision(_source) != _cut ||
                    Vector3.Dot(_sample.Sun, clock.SunDirection) < 0.99619f ||
                    Mathf.Abs(w.cloudCover - _world.cloudCover) > 0.1f ||
                    Mathf.Abs(w.cloudDensity - _world.cloudDensity) > 0.35f ||
                    Mathf.Abs(w.haze - _world.haze) > 0.5f;
                // Coalesce repeated explicit refreshes. A newer request remains scheduled,
                // but a still-valid completed readback must not starve on a per-frame request.
                if (stale)
                {
                    _ready = false;
                    RequestUpdate();
                }
                else
                {
                    _ready = false;
                    (_target, _incoming) = (_incoming, _target);
                    _goal = _incomingProbe;
                    _hasEnvironment = true;
                    float duration = _snap || !clock.smoothEnvironment ? 0 :
                        _captureInterval * Mathf.Clamp(clock.environmentBlend, 0.1f, 1.5f);
                    _finish = now + duration;
                    _lastStep = now;
                    _blending = true;
                }
            }
            if (!_blending) return;
            bool complete = !clock.smoothEnvironment || now >= _finish;
            if (!complete && now <= _lastStep) return;
            float t = complete ? 1 : Mathf.Clamp01((float)((now - _lastStep) / (_finish - _lastStep)));
            _blending = !complete;
            _lastStep = now;
            _probe = _probe * (1 - t) + _goal * t;
            if (clock.updateReflections)
            {
                if (complete || !_reflectionValid) System.Array.Copy(_target, _shown, Count);
                else for (int i = 0; i < Count; ++i)
                    _shown[i] = Color.LerpUnclamped(_shown[i], _target[i], t);
                _reflectionValid = _upload = true;
            }
            else _reflectionValid = false;
        }

        void Upload()
        {
            if (!_cube)
            {
                _cube = new Cubemap(Side, TextureFormat.RGBAFloat, true)
                {
                    name = "Tsukuyomi Sky Reflection", hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp
                };
            }
            int index = 0;
            for (int size = Side, mip = 0; size > 0; size >>= 1, ++mip)
            for (int face = 0; face < 6; ++face)
            {
                _cube.SetPixelData(_shown, mip, (CubemapFace)face, index);
                index += size * size;
            }
            _cube.Apply(false, false);
            _upload = false;
        }

        public void Apply(TsukuyomiTimeOfDay clock)
        {
            if (!clock.updateAmbient && !clock.updateReflections) return;
            using var marker = Present.Auto();
            Step(clock);
            if (!_hasEnvironment) return;
            if (clock.updateAmbient)
            {
                _originalProbe = RenderSettings.ambientProbe;
                _mode = RenderSettings.ambientMode;
                _ambientApplied = true;
                RenderSettings.ambientMode = AmbientMode.Custom;
                RenderSettings.ambientProbe = _probe * (clock.ambientIntensity * clock.CurrentGrade.ambient);
            }
            if (clock.updateReflections)
            {
                if (!_reflectionValid)
                {
                    System.Array.Copy(_target, _shown, Count);
                    _reflectionValid = _upload = true;
                }
                if (!_cube || _upload) Upload();
                _reflectionMode = RenderSettings.defaultReflectionMode;
                _reflection = RenderSettings.customReflectionTexture;
                _intensity = RenderSettings.reflectionIntensity;
                _reflectionApplied = true;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = _cube;
                RenderSettings.reflectionIntensity = clock.reflectionIntensity;
            }
        }

        public void Restore(bool current)
        {
            if (current && _ambientApplied)
            {
                RenderSettings.ambientProbe = _originalProbe;
                RenderSettings.ambientMode = _mode;
            }
            if (current && _reflectionApplied)
            {
                RenderSettings.customReflectionTexture = _reflection;
                RenderSettings.defaultReflectionMode = _reflectionMode;
                RenderSettings.reflectionIntensity = _intensity;
            }
            _ambientApplied = _reflectionApplied = false;
        }

        public void Dispose()
        {
            _disposed = true;
            CoreUtils.Destroy(_cube);
            _cube = null;
        }
    }
}
