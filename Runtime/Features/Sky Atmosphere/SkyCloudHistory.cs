using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace Tsukuyomi.Rendering
{
    // The per-camera reconstruction lives on a longitude/elevation grid, not in screen space.
    // Camera rotation and changes in FOV do not move it. Everything is stored before exposure.
    internal sealed class SkyCloudHistory
    {
        const GraphicsFormat ColorFormat = GraphicsFormat.R16G16B16A16_SFloat;
        const GraphicsFormat MomentFormat = GraphicsFormat.R16_SFloat;
        const GraphicsFormatUsage MomentUsage = GraphicsFormatUsage.LoadStore | GraphicsFormatUsage.Linear | GraphicsFormatUsage.Sample;
        readonly string ColorA, ColorB, MomentA, MomentB;
        readonly int _index;
        internal static readonly int LayerId = Shader.PropertyToID("_SkyTraceLayer");

        public SkyCloudHistory(int index = 1)
        {
            _index = index;
            string key = index == 2 ? "Middle" : "Cirrus";
            ColorA = index == 1 ? "Tsukuyomi Volumetric Clouds" : $"Tsukuyomi {key} Clouds";
            ColorB = index == 1 ? "Tsukuyomi Cloud History" : $"Tsukuyomi {key} History";
            MomentA = index == 1 ? "Tsukuyomi Cloud Distance A" : $"Tsukuyomi {key} Distance A";
            MomentB = index == 1 ? "Tsukuyomi Cloud Distance B" : $"Tsukuyomi {key} Distance B";
        }

        static readonly int QualityId = Shader.PropertyToID("_SkyQuality");
        static readonly int NoiseId = Shader.PropertyToID("_TsSkyNoise");
        static readonly int TransmissionId = Shader.PropertyToID("_TsSkyTransmittance");
        static readonly int OutputId = Shader.PropertyToID("_SkyOutput");
        static readonly int MomentOutId = Shader.PropertyToID("_SkyCloudMomentOutput");
        static readonly int ConeId = Shader.PropertyToID("_SkyTraceCone");
        static readonly int RowStepId = Shader.PropertyToID("_SkyCloudRowStep");
        static readonly int PatternId = Shader.PropertyToID("_SkyCloudPattern");
        static readonly int MotionId = Shader.PropertyToID("_SkyCloudMotion");
        static readonly int EvolutionId = Shader.PropertyToID("_SkyCloudEvolution");
        static readonly int AirId = Shader.PropertyToID("_SkyCloudAir");
        static readonly int AirRGBId = Shader.PropertyToID("_SkyCloudAirRGB");
        static readonly int HasAirId = Shader.PropertyToID("_SkyCloudHasAir");
        static readonly int DriftMotionId = Shader.PropertyToID("_SkyDriftMotion");
        static readonly int TraceId = Shader.PropertyToID("_SkyCloudTrace");
        static readonly int TraceMomentId = Shader.PropertyToID("_SkyCloudTraceMoment");
        static readonly int PreviousId = Shader.PropertyToID("_SkyCloudPrevious");
        static readonly int PreviousMomentId = Shader.PropertyToID("_SkyCloudPreviousMoment");

        internal readonly struct Kernels
        {
            public readonly int Full, Samples, Seed, Resolve;
            public Kernels(ComputeShader shader)
            {
                Full = shader.FindKernel("Clouds");
                Samples = shader.FindKernel("CloudSamples");
                Seed = shader.FindKernel("CloudSeed");
                Resolve = shader.FindKernel("CloudResolve");
            }
        }

        // ResourceHub owns all persistent handles. Only advance the front and phase when the graph executes.
        RTHandle _a, _b, _ma, _mb;
        bool _valid, _frontB, _temporal, _tracking, _fullRows;
        int _sequence, _resetRevision;
        SkyParameters _previous;
        Vector4 _quality, _lastCone;

        // Enclose the asymmetric camera frustum and its reflection in a
        // horizontal plane. Off-axis or extremely wide projections can always
        // fall back to the original whole-sphere rate.
        static Vector4 ViewCone(Camera camera)
        {
            var m = camera.projectionMatrix;
            if (Mathf.Abs(m.m00 * m.m11) < 1e-6f || Mathf.Abs(m.m01) + Mathf.Abs(m.m10) > 0.0001f)
                return default;
            float x = (1 + Mathf.Abs(m.m02)) / Mathf.Abs(m.m00);
            float y = (1 + Mathf.Abs(m.m12)) / Mathf.Abs(m.m11);
            float cos = 1 / Mathf.Sqrt(1 + x * x + y * y) - 0.08f;
            if (cos <= 0) return default;
            Vector3 forward = -camera.worldToCameraMatrix.GetRow(2);
            forward.Normalize();
            return new Vector4(forward.x, Mathf.Abs(forward.y), forward.z, cos);
        }
        public void Invalidate() => _valid = false;

        Vector3 Origin(in SkyParameters s)
        {
            Vector3 o = new(s.Wind.x, s.View.x, s.Wind.y);
            if (_index == 2) return o + new Vector3(s.Drift.x, 0, s.Drift.y);
            if (_index == 3) return o + new Vector3(s.Drift.z, 0, s.Drift.w);
            return o;
        }

        // Only invalidate the owner of a shape change. Main cloud relighting
        // additionally depends on the projection of the middle deck.
        bool SameShape(in SkyParameters a, in SkyParameters b)
        {
            if (a.Flight != b.Flight || !a.SameAirLayers(b) || !a.Aerial.Equals(b.Aerial) ||
                !a.CloudTint.Equals(b.CloudTint)) return false;
            if (!a.Flight) return a.Cloud.x == b.Cloud.x && a.Cloud.y == b.Cloud.y &&
                a.Cloud.z == b.Cloud.z && a.Deck.Equals(b.Deck) && a.DeckStyle.Equals(b.DeckStyle) &&
                (a.Drift - b.Drift).sqrMagnitude <= 0.04f && a.Shape.Equals(b.Shape) &&
                a.Lighting.Equals(b.Lighting) && a.ShadowTint.Equals(b.ShadowTint);
            if (a.StableFlight != b.StableFlight || a.EfficientFlight != b.EfficientFlight || a.Interior.x != b.Interior.x) return false;
            if (_index == 3 && a.Ice.w > 0) return a.Fibres == b.Fibres && a.Ice.Equals(b.Ice) && a.ShadowTint.Equals(b.ShadowTint) &&
                a.Lighting.x == b.Lighting.x && a.Lighting.y == b.Lighting.y;
            if (_index == 3) return a.Ice.Equals(b.Ice) &&
                a.Lighting.y == b.Lighting.y && Mathf.Min(0.15f, a.Deck.w) == Mathf.Min(0.15f, b.Deck.w);
            bool common = a.Lighting.x == b.Lighting.x && a.Lighting.y == b.Lighting.y &&
                a.ShadowTint.Equals(b.ShadowTint);
            if (_index == 2) return common && a.Deck.Equals(b.Deck) && a.DeckStyle.x == b.DeckStyle.x &&
                a.DeckStyle.w == b.DeckStyle.w;
            return common && a.Cloud.x == b.Cloud.x && a.Cloud.y == b.Cloud.y && a.Cloud.z == b.Cloud.z &&
                a.Shape.Equals(b.Shape) && a.Lighting.z == b.Lighting.z &&
                Mathf.Min(0.25f, a.Deck.w) == Mathf.Min(0.25f, b.Deck.w);
        }

        bool Unchanged(in SkyParameters a, in SkyParameters b, Vector3 delta)
        {
            if (a.Flight != b.Flight || !a.Air.Equals(b.Air) || !a.SameLighting(b)) return false;
            if (!a.Flight) return a.SameClouds(b);
            if (delta.sqrMagnitude > 1e-12f || a.Wind.z != b.Wind.z || a.Cloud.w != b.Cloud.w ||
                !SameShape(a, b)) return false;
            return _index != 1 || (a.Deck.Equals(b.Deck) && a.DeckStyle.x == b.DeckStyle.x &&
                a.DeckStyle.z == b.DeckStyle.z && a.Drift.x == b.Drift.x && a.Drift.y == b.Drift.y);
        }

        // Avoid accumulating through teleports, time scrubs, profile changes or large weather transitions.
        // A steady wind is already in the origin, in the same kilometre units as the ray distance.
        float Confidence(in SkyParameters a, in SkyParameters b, Vector3 motion, out Vector4 evolution)
        {
            evolution = Vector4.zero;
            float cut = a.StableFlight ? 0.20f : 0.10f;
            if (motion.sqrMagnitude > cut * cut || !SameShape(a, b) ||
                a.KmPerUnit != b.KmPerUnit || a.SeaLevel != b.SeaLevel ||
                a.Air.x != b.Air.x || a.Air.z != b.Air.z || a.Air.w != b.Air.w ||
                a.View.y != b.View.y || a.View.z != b.View.z || a.View.w != b.View.w) return 0;
            if (a.Flight && _index == 1 &&
                (a.DeckStyle.z != b.DeckStyle.z || a.DeckStyle.x != b.DeckStyle.x ||
                 !a.Deck.Equals(b.Deck) || Mathf.Abs(a.Drift.x - b.Drift.x) > 0.1f ||
                 Mathf.Abs(a.Drift.y - b.Drift.y) > 0.1f)) return 0;
            float sun = Vector3.Distance(a.Sun, b.Sun);
            float cover = Mathf.Abs(a.Wind.z - b.Wind.z);
            float density = Mathf.Abs(a.Cloud.w - b.Cloud.w);
            float haze = Mathf.Abs(a.Air.y - b.Air.y);
            float light = Mathf.Max(Mathf.Abs(a.Sun.w - b.Sun.w) * 0.05f, Mathf.Abs(a.Moon.w - b.Moon.w));
            float tint = Mathf.Max(Vector4.Distance(a.Zenith, b.Zenith), Vector4.Distance(a.Horizon, b.Horizon))
                + Mathf.Max(Vector4.Distance(a.NightTop, b.NightTop), Vector4.Distance(a.NightEdge, b.NightEdge));
            float change = Mathf.Max(Mathf.Max(sun * 24, cover * 20), Mathf.Max(density * 6, haze * 4));
            change = Mathf.Max(change, Mathf.Max(light * 6, tint * 4));
            // Rapid changes in solar transmittance near the horizon need a faster response.
            float twilight = 1 - Mathf.Clamp01(Mathf.Abs(a.Sun.y) * 4);
            // A solar shift of ~0.15 degrees at the horizon or a fast opacity change
            // can expose an entirely different rim in one cycle. Refresh the whole map.
            if (sun * twilight > 0.0026f || cover > 0.004f || density > 0.0125f || haze > 0.04f) return 0;
            // Direction changes affect radiance. Weather can also change the silhouette.
            evolution.x = Mathf.Clamp01(sun * (25 + 720 * twilight) + light * 8 + tint * 5 + haze * 28);
            evolution.y = Mathf.Clamp01(cover * 1100 + density * 240);
            if (a.StableFlight)
            {
                // A fast crossing of this layer can coincide with slow motion
                // in the other two. Scale the response by distance to the slab.
                var slab = _index == 1 ? a.Cloud : (_index == 2 ? a.Deck : a.Ice);
                float distance = Mathf.Max(0, Mathf.Abs(a.View.x - (slab.x + 0.5f * slab.y)) - 0.5f * slab.y);
                float travel = motion.magnitude;
                float speed = Mathf.InverseLerp(0.003f, 0.018f, travel / (1 + 0.32f * distance));
                evolution.z = Mathf.SmoothStep(0, 1, speed);
                evolution.w = Mathf.InverseLerp(0.09f, cut, travel);
            }
            float response = sun * 0.35f + cover * 6 + density * 2 + haze * 0.2f + light + tint;
            return 1 - Mathf.Clamp01(Mathf.Max(response, Mathf.SmoothStep(0, 1, change)));
        }

        sealed class TraceData
        {
            public ComputeShader Shader;
            public int Kernel, Width, Height, RowStep, Revision;
            public SkyCloudHistory Owner;
            public SkyParameters State;
            public Vector4 Quality, Pattern, LightGrid, Cone;
            public TextureHandle Sky, Noise, Transmission, Trace, Moment, Air, AirRGB, Irradiance;
        }

        sealed class ResolveData
        {
            public ComputeShader Shader;
            public int Kernel, Revision, Sequence, RowStep;
            public SkyCloudHistory Owner;
            public SkyParameters State;
            public Vector4 Quality, Pattern, Motion, Evolution, DriftMotion, Cone;
            public TextureHandle Trace, Moment, Previous, PreviousMoment, Output, OutputMoment;
            public bool FrontB, Tracking;
        }

        void Commit(in SkyParameters state, Vector4 quality, bool temporal, bool frontB, int sequence, int revision, bool tracking = false, bool fullRows = false)
        {
            _valid = true;
            _previous = state;
            _quality = quality;
            _temporal = temporal;
            _frontB = frontB;
            _sequence = sequence;
            _resetRevision = revision;
            _tracking = tracking;
            _fullRows = fullRows;
            if (!fullRows) _lastCone = default;
        }

        // The stack only needs recompositing when a layer scheduled new samples.
        public bool Record(in FeatureGraphContext graph, SkyFrame frame, ComputeShader shader, Kernels kernels,
            TextureHandle transmission, TextureHandle noise, Vector4 quality, bool temporal, bool sourceRebuilt, bool airUpdated, out TextureHandle output)
        {
            temporal &= SystemInfo.IsFormatSupported(MomentFormat, MomentUsage);
            int width = (int)quality.w, height = width / 2;
            SkyParameters state = frame.State;
            int revision = UpscalingController.Revision(graph.CameraData.camera);
            var a = SkyRuntime.Import(graph, ColorA, width, height, ColorFormat, ref _a, out bool changedA, wrap: true);
            TextureHandle b = default, ma = default, mb = default;
            bool changedB = false;
            if (temporal)
            {
                ma = SkyRuntime.Import(graph, MomentA, width, height, MomentFormat, ref _ma, out bool newMA, wrap: true);
                changedA |= newMA;
                if (_valid && _temporal && _frontB)
                {
                    b = SkyRuntime.Import(graph, ColorB, width, height, ColorFormat, ref _b, out changedB, wrap: true);
                    mb = SkyRuntime.Import(graph, MomentB, width, height, MomentFormat, ref _mb, out bool newMB, wrap: true);
                    changedB |= newMB;
                }
            }
            // A changed emitter affects only slabs that can sample the local field.
            var slab = _index == 1 ? state.Cloud : (_index == 2 ? state.Deck : state.Ice);
            bool relight = frame.LampsChanged && (_index != 3 || state.Ice.w > 0) &&
                SkyCloudInterior.Near(state.View.x, slab);
            bool valid = _valid && !sourceRebuilt && !relight && _resetRevision == revision && _temporal == temporal &&
                _quality.Equals(quality) && !(_frontB ? changedB : changedA);
            Vector3 delta = Origin(state) - Origin(_previous);
            bool refreshAir = airUpdated && state.FarAir.x > 0;
            bool liveShadow = frame.SceneShadowReach > 0 && (_index != 3 || state.Ice.w > 0) &&
                state.View.x >= slab.x - frame.SceneShadowReach &&
                state.View.x <= slab.x + slab.y + frame.SceneShadowReach;
            bool unchanged = valid && !liveShadow && Unchanged(state, _previous, delta);
            Vector4 cone = state.EfficientFlight ? ViewCone(graph.CameraData.camera) : default;
            // If flight stops, the cached back hemisphere must not become a
            // low-resolution foreground on the first pan or FOV expansion.
            if (unchanged && _lastCone.w > 0 &&
                (cone.w < _lastCone.w - 0.035f || ((Vector3)cone - (Vector3)_lastCone).sqrMagnitude > 0.0012f))
            {
                unchanged = false;
                valid = false;
            }
            if (unchanged && !refreshAir)
            {
                output = _frontB ? b : a;
                return false;
            }
            Vector4 evolution = default;
            float confidence = temporal && valid ? Confidence(state, _previous, delta, out evolution) : 0;
            if (refreshAir && unchanged)
                confidence = 0; // Cookie-only change with no subsequent wind or TOD updates.
            // Shadows can change on a stationary sky. Match the illumination
            // lattice and respond promptly without dropping the layer history.
            if (liveShadow && confidence > 0)
            {
                evolution.x = Mathf.Max(evolution.x, 0.48f);
                // The camera may be standing still while a scene object crosses
                // a beam. Do not leave old light in unsampled texels for a cycle.
                if (delta.sqrMagnitude < 1e-10f) confidence = Mathf.Min(0.18f, confidence);
            }
            bool reuse = confidence > 0;
            bool writeB = reuse && !_frontB;
            if (writeB)
            {
                b = SkyRuntime.Import(graph, ColorB, width, height, ColorFormat, ref _b, out _, wrap: true);
                mb = SkyRuntime.Import(graph, MomentB, width, height, MomentFormat, ref _mb, out _, wrap: true);
            }
            output = writeB ? b : a;
            int sampleWidth = reuse ? width / 2 : width;
            int sequence = reuse ? _sequence : 0;
            // Four disjoint lattice positions per cycle. Jitter changes along each ray on the next cycle.
            // In a stationary sky, compare lighting on a fixed lattice. With wind
            // or camera travel, those taps no longer describe the same cloud. Rotate
            // the four subsets to avoid stamping a grid into the moving sunrise rim.
            float response = Mathf.Max(evolution.x, 2 * evolution.y);
            bool track = reuse && delta.sqrMagnitude < 1e-10f && response > (_tracking ? 0.045f : 0.08f);
            int parity = track ? 0 : sequence & 3;
            var pattern = reuse ? new Vector4(parity & 1, (parity ^ (parity >> 1)) & 1, 2,
                track ? 0 : Mathf.Repeat((sequence >> 2) * 0.61803399f, 1)) : new Vector4(0, 0, 1, 0);

            // Temporal reconstruction has little reliable depth at a fast
            // crossing. Keep the horizontal budget and sample every row in
            // this layer only. Hysteresis avoids switching on alternate frames.
            bool fullRows = reuse && evolution.z > (_fullRows ? 0.22f : 0.62f);
            int rowStep = reuse && !fullRows ? 2 : 1;
            int sampleHeight = height / rowStep;
            if (fullRows) pattern = new Vector4(0, 0, 2, 0);
            else cone = default;
            TextureHandle samples = output, moments = default;
            if (temporal)
            {
                samples = graph.RenderGraph.CreateTexture(TextureDescriptors.Color2D(sampleWidth, sampleHeight,
                    ColorFormat, "Tsukuyomi Cloud Samples", randomWrite: true));
                moments = graph.RenderGraph.CreateTexture(TextureDescriptors.Color2D(sampleWidth, sampleHeight,
                    MomentFormat, "Tsukuyomi Cloud Sample Distance", randomWrite: true));
            }
            using (var trace = graph.AddCompute<TraceData>("Tsukuyomi Cloud Trace"))
            {
                var d = trace.Data;
                d.Shader = shader;
                d.Kernel = temporal ? kernels.Samples : kernels.Full;
                d.Width = sampleWidth;
                d.Height = sampleHeight;
                d.RowStep = rowStep;
                d.Owner = this;
                d.State = state;
                d.Revision = revision;
                d.Quality = quality;
                d.Pattern = pattern;
                d.Cone = cone;
                d.Sky = trace.ReadTexture(frame.Sky);
                d.Noise = trace.ReadTexture(noise);
                d.LightGrid = frame.LightGrid;
                d.Irradiance = frame.Irradiance.IsValid() ? trace.ReadTexture(frame.Irradiance) : d.Noise;
                d.Air = state.FarAir.x > 0 && frame.Aerial.IsValid() ? trace.ReadTexture(frame.Aerial) : default;
                d.AirRGB = d.Air.IsValid() && frame.AirRGB.IsValid() ? trace.ReadTexture(frame.AirRGB) : default;
                d.Transmission = trace.ReadTexture(transmission);
                d.Trace = trace.Resources.UseTexture(samples, AccessFlags.WriteAll);
                d.Moment = trace.Resources.UseTexture(moments, AccessFlags.WriteAll);
                trace.SetRenderFunc(static (data, ctx) => Trace(data, ctx.cmd));
            }
            if (!temporal) return true;

            using var resolve = graph.AddCompute<ResolveData>("Tsukuyomi Cloud Reconstruction");
            var r = resolve.Data;
            r.Shader = shader;
            r.Kernel = reuse ? kernels.Resolve : kernels.Seed;
            r.Owner = this;
            r.State = state;
            r.Revision = revision;
            r.Sequence = reuse ? (sequence + 1) & 255 : 0;
            r.Quality = quality;
            r.Pattern = pattern;
            r.Cone = cone;
            r.RowStep = rowStep;
            r.Evolution = evolution;
            r.Motion = new Vector4(delta.x, delta.y, delta.z, confidence);
            r.Trace = resolve.ReadTexture(samples);
            r.Moment = resolve.ReadTexture(moments);
            r.Previous = reuse ? resolve.ReadTexture(_frontB ? b : a) : default;
            r.PreviousMoment = reuse ? resolve.ReadTexture(_frontB ? mb : ma) : default;
            r.Output = resolve.Resources.UseTexture(output, AccessFlags.WriteAll);
            r.OutputMoment = resolve.Resources.UseTexture(writeB ? mb : ma, AccessFlags.WriteAll);
            r.FrontB = writeB;
            r.Tracking = track;
            r.DriftMotion = state.Drift - _previous.Drift;
            resolve.SetRenderFunc(static (data, ctx) => Resolve(data, ctx.cmd));
            return true;
        }

        internal static void BindAir(ComputeCommandBuffer cmd, ComputeShader cs, int k, TextureHandle air,
            TextureHandle rgb, TextureHandle fallback)
        {
            cmd.SetComputeFloatParam(cs, HasAirId, air.IsValid() ? (rgb.IsValid() ? 2 : 1) : 0);
            cmd.SetComputeTextureParam(cs, k, AirId, air.IsValid() ? air : fallback);
            cmd.SetComputeTextureParam(cs, k, AirRGBId, rgb.IsValid() ? rgb : fallback);
        }

        static void Trace(TraceData d, ComputeCommandBuffer cmd)
        {
            var cs = d.Shader;
            int k = d.Kernel;
            d.State.Bind(cmd, cs);
            cmd.SetComputeIntParam(cs, LayerId, d.State.Flight ? d.Owner._index : 0);
            cmd.SetComputeVectorParam(cs, QualityId, d.Quality);
            cmd.SetComputeVectorParam(cs, PatternId, d.Pattern);
            cmd.SetComputeVectorParam(cs, ConeId, d.Cone);
            cmd.SetComputeIntParam(cs, RowStepId, d.RowStep);
            BindAir(cmd, cs, k, d.Air, d.AirRGB, d.Noise);
            cmd.SetComputeVectorParam(cs, SkyCloudInterior.GridId, d.LightGrid);
            cmd.SetComputeTextureParam(cs, k, SkyCloudInterior.LightId, d.Irradiance);
            cmd.SetComputeTextureParam(cs, k, NoiseId, d.Noise);
            cmd.SetComputeTextureParam(cs, k, TransmissionId, d.Transmission);
            cmd.SetComputeTextureParam(cs, k, SkyRuntime.SkyId, d.Sky);
            cmd.SetComputeTextureParam(cs, k, OutputId, d.Trace);
            if (d.Moment.IsValid()) cmd.SetComputeTextureParam(cs, k, MomentOutId, d.Moment);
            cmd.DispatchCompute(cs, k, d.Width / 8, d.Height / 8, 1);
            if (!d.Moment.IsValid()) d.Owner.Commit(d.State, d.Quality, false, false, 0, d.Revision);
        }

        static void Resolve(ResolveData d, ComputeCommandBuffer cmd)
        {
            var cs = d.Shader;
            int k = d.Kernel;
            cmd.SetComputeIntParam(cs, LayerId, d.State.Flight ? d.Owner._index : 0);
            cmd.SetComputeVectorParam(cs, QualityId, d.Quality);
            cmd.SetComputeVectorParam(cs, PatternId, d.Pattern);
            cmd.SetComputeVectorParam(cs, ConeId, d.Cone);
            cmd.SetComputeIntParam(cs, RowStepId, d.RowStep);
            d.State.Bind(cmd, cs);
            cmd.SetComputeVectorParam(cs, DriftMotionId, d.DriftMotion);
            cmd.SetComputeVectorParam(cs, MotionId, d.Motion);
            cmd.SetComputeVectorParam(cs, EvolutionId, d.Evolution);
            cmd.SetComputeTextureParam(cs, k, TraceId, d.Trace);
            cmd.SetComputeTextureParam(cs, k, TraceMomentId, d.Moment);
            if (d.Previous.IsValid())
            {
                cmd.SetComputeTextureParam(cs, k, PreviousId, d.Previous);
                cmd.SetComputeTextureParam(cs, k, PreviousMomentId, d.PreviousMoment);
            }
            cmd.SetComputeTextureParam(cs, k, OutputId, d.Output);
            cmd.SetComputeTextureParam(cs, k, MomentOutId, d.OutputMoment);
            int width = (int)d.Quality.w;
            cmd.DispatchCompute(cs, k, width / 8, width / 16, 1);
            d.Owner._lastCone = d.Cone;
            d.Owner.Commit(d.State, d.Quality, true, d.FrontB, d.Sequence, d.Revision, d.Tracking, d.RowStep == 1 && d.Previous.IsValid());
        }
    }
}
