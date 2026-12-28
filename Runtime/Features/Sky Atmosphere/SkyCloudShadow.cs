using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    // URP reads the light cookie before this camera's sky compute pass. Offer the last complete
    // projection to lighting and write the other texture, never an in-flight lighting input.
    internal sealed class SkyCloudShadow
    {
        internal const int Size = 256;
        internal const GraphicsFormat Format = GraphicsFormat.R16_SFloat;
        static readonly int Output = Shader.PropertyToID("_SkyShadowOutput");
        static readonly int AxisX = Shader.PropertyToID("_SkyShadowX");
        static readonly int AxisY = Shader.PropertyToID("_SkyShadowY");
        internal static readonly int Noise = Shader.PropertyToID("_TsSkyNoise");
        RTHandle _current, _applied;
        public RenderTexture Current => _current?.rt;
        // The previous completed projection is the one used by URP lighting in this context.
        internal RTHandle Applied => _applied;
        internal void Projection(Vector3 eye, float kmPerUnit, out Vector4 u, out Vector4 v)
        {
            var transform = _light.transform.worldToLocalMatrix;
            var offset = transform.MultiplyVector(eye - _center) / _spanUnits;
            u = transform.GetRow(0) / (_spanUnits * kmPerUnit);
            v = transform.GetRow(1) / (_spanUnits * kmPerUnit);
            u.w = 0.5f + offset.x;
            v.w = 0.5f + offset.y;
        }
        Vector4 _axisX, _axisY;
        SkyParameters _state;
        Vector3 _center;
        Vector3 _sun;
        float _spanUnits;
        Light _light;
        Texture _bound;
        UniversalAdditionalLightData _additional;
        Vector2 _size, _offset;

        public static bool Eligible(TsukuyomiTimeOfDay clock)
        {
            var key = clock.keyLight;
            return clock.EffectiveCloudShadow > 0 &&
                key && key.isActiveAndEnabled && key.type == LightType.Directional &&
                UniversalRenderPipeline.asset && UniversalRenderPipeline.asset.supportsLightCookies &&
                key.TryGetComponent<UniversalAdditionalLightData>(out _);
        }

        public void Apply(TsukuyomiTimeOfDay clock, Vector3 sun)
        {
            if (!Current || !Current.IsCreated() || sun.y <= 0.04f || Vector3.Dot(_sun, sun) < 0.99619f ||
                clock.keyLight.cookie || !clock.keyLight.TryGetComponent(out _additional)) return;
            var weather = clock.CurrentWeather;
            if (clock.linkWeather && (Mathf.Abs(_state.Wind.z - weather.cloudCover) > 0.1f ||
                Mathf.Abs(_state.Cloud.w - weather.cloudDensity) > 0.35f))
            {
                Invalidate();
                return;
            }
            _light = clock.keyLight;
            _applied = _current;
            _bound = Current;
            _size = _additional.lightCookieSize;
            _offset = _additional.lightCookieOffset;
            _additional.lightCookieSize = Vector2.one * _spanUnits;
            _additional.lightCookieOffset = _light.transform.InverseTransformPoint(_center);
            _light.cookie = _bound;
        }

        public void Restore()
        {
            if (_light && _light.cookie == _bound) _light.cookie = null;
            if (_additional)
            {
                _additional.lightCookieSize = _size;
                _additional.lightCookieOffset = _offset;
            }
            _additional = null;
            _light = null;
            _bound = null;
            _applied = null;
        }

        public void Invalidate() => _current = null;

        sealed class Data
        {
            public ComputeShader Shader;
            public int Kernel;
            public TextureHandle Noise, Target;
            public SkyParameters State;
            public Vector4 X, Y;
            public Vector3 Center;
            public float Span;
            public SkyCloudShadow Owner;
        }

        // The cookie depends on density and projected wind, never the ice veil or history settings.
        bool SameProjection(in SkyParameters b) => _state.Cloud.Equals(b.Cloud) && _state.Shape.Equals(b.Shape)
            && _state.Wind.Equals(b.Wind) && _state.Deck.Equals(b.Deck)
            && _state.DeckStyle.x == b.DeckStyle.x && _state.DeckStyle.z == b.DeckStyle.z
            && _state.Drift.x == b.Drift.x && _state.Drift.y == b.Drift.y;

        public void Record(in FeatureGraphContext graph, TsukuyomiTimeOfDay clock, in SkyParameters state,
            ComputeShader cs, int kernel, TextureHandle noise, bool changed, ref RTHandle a, ref RTHandle b)
        {
            var light = clock.keyLight;
            if (light.cookie && light.cookie != _bound) { Invalidate(); return; }
            float width = Mathf.Max(1, clock.cloudShadowSpanKm);
            Vector3 center = graph.CameraData.camera.transform.position;
            center.y = state.SeaLevel;
            var x = (Vector4)(light.transform.right * width);
            var y = (Vector4)(light.transform.up * width);
            x.w = clock.EffectiveCloudShadow;
            float span = width / state.KmPerUnit;
            if (!changed && Current && Current.IsCreated() && SameProjection(state) &&
                _axisX.Equals(x) && _axisY.Equals(y) &&
                _center.Equals(center) && Mathf.Approximately(_spanUnits, span)) return;

            bool useB = a != null && a.rt && (a.rt == Current || a.rt == _bound);
            var dst = useB
                ? SkyRuntime.Import(graph, "Tsukuyomi Cloud Shadow B", Size, Size, Format, ref b, out _)
                : SkyRuntime.Import(graph, "Tsukuyomi Cloud Shadow A", Size, Size, Format, ref a, out _);
            using var pass = graph.AddCompute<Data>("Tsukuyomi Cloud Shadows");
            var data = pass.Data;
            data.Owner = this;
            data.State = state;
            data.Shader = cs;
            data.Kernel = kernel;
            data.Noise = pass.ReadTexture(noise);
            data.Target = pass.Resources.UseTexture(dst, AccessFlags.WriteAll);
            data.X = x;
            data.Y = y;
            data.Center = center;
            data.Span = span;
            pass.SetRenderFunc(static (d, ctx) =>
            {
                var cmd = ctx.cmd;
                d.State.Bind(cmd, d.Shader);
                cmd.SetComputeVectorParam(d.Shader, AxisX, d.X);
                cmd.SetComputeVectorParam(d.Shader, AxisY, d.Y);
                cmd.SetComputeTextureParam(d.Shader, d.Kernel, Noise, d.Noise);
                cmd.SetComputeTextureParam(d.Shader, d.Kernel, Output, d.Target);
                cmd.DispatchCompute(d.Shader, d.Kernel, Size / 8, Size / 8, 1);
                d.Owner._state = d.State;
                d.Owner._axisX = d.X;
                d.Owner._axisY = d.Y;
                d.Owner._center = d.Center;
                d.Owner._spanUnits = d.Span;
                d.Owner._sun = d.State.Sun;
                d.Owner._current = (RTHandle)d.Target;
            });
        }
    }
}
