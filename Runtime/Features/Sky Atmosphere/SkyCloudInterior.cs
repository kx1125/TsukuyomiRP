using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    // Per-camera incident lighting. Snap the voxel lattice in world coordinates
    // so a slow camera pan does not move the sample points across the cloud.
    internal sealed class SkyCloudInterior
    {
        const int Size = 48, MaxLights = 4;
        internal const float Step = 0.064f;
        const float Span = Size * Step;
        internal static readonly int GridId = Shader.PropertyToID("_SkyLightGrid");
        internal static readonly int LightId = Shader.PropertyToID("_TsCloudIrradiance");
        static readonly int Output = Shader.PropertyToID("_SkyInteriorOutput");
        static readonly int Center = Shader.PropertyToID("_SkyLightCenter");
        static readonly int Lamps = Shader.PropertyToID("_SkyCloudLamps");
        static readonly int Slots = Shader.PropertyToID("_SkyLampSlots");
        static readonly int Receiver = Shader.PropertyToID("_SkyShadowReceiver");
        static readonly int FarId = Shader.PropertyToID("_SkyFarDepth");
        static readonly int FarMapId = Shader.PropertyToID("_SkyFarMatrix");
        static readonly int FarParamsId = Shader.PropertyToID("_SkyFarParams");
        readonly Light[] _emitters = new Light[MaxLights];
        int _shadowInputs;

        internal readonly struct Kernels
        {
            readonly int[] _ids;
            public Kernels(ComputeShader shader)
            {
                _ids = new[] { shader.FindKernel("CloudInterior"), shader.FindKernel("CloudInteriorSun"),
                    shader.FindKernel("CloudInteriorCascades"), shader.FindKernel("CloudInteriorLocal"),
                    shader.FindKernel("CloudInteriorSunLocal"), shader.FindKernel("CloudInteriorCascadesLocal") };
            }
            public int Select(int sun, bool local) => _ids[sun + (local ? 3 : 0)];
        }

        readonly Vector4[] _values = new Vector4[3 * MaxLights];
        RTHandle _volume;
        Vector3 _center;
        bool _valid;
        int _count;
        SkyParameters _state;
        internal void Invalidate() => _valid = false;

        // Store light positions in physical world units. Camera translation must
        // not invalidate history for a stationary light. Distances are kilometres.
        bool Gather(Light[] lights, in SkyParameters s)
        {
            bool changed = false;
            int count = 0;
            if (lights != null)
            foreach (var l in lights)
            {
                if (!l || !l.isActiveAndEnabled || l.intensity <= 0 || l.range <= 0 ||
                    (l.type != LightType.Point && l.type != LightType.Spot)) continue;
                _emitters[count] = l;
                bool spot = l.type == LightType.Spot;
                var p = l.transform.position * s.KmPerUnit;
                var f = spot ? l.transform.forward : Vector3.zero;
                var c = l.color.linear * (l.intensity * s.KmPerUnit * s.KmPerUnit);
                if (l.useColorTemperature) c *= Mathf.CorrelatedColorTemperatureToRGB(l.colorTemperature);
                float outer = spot ? Mathf.Cos(l.spotAngle * (Mathf.Deg2Rad * 0.5f)) : -2;
                float inner = spot ? Mathf.Cos(l.innerSpotAngle * (Mathf.Deg2Rad * 0.5f)) : -1;
                int offset = count * 3;
                changed |= Store(offset, new Vector4(p.x, p.y - s.SeaLevel * s.KmPerUnit, p.z, l.range * s.KmPerUnit));
                changed |= Store(offset + 1, new Vector4(f.x, f.y, f.z, outer));
                changed |= Store(offset + 2, new Vector4(c.r, c.g, c.b, 1 / Mathf.Max(0.0001f, inner - outer)));
                if (++count == MaxLights) break;
            }
            for (int j = count; j < _count; ++j) _emitters[j] = null;
            changed |= _count != count;
            _count = count;
            return changed;
        }

        bool Store(int index, Vector4 v)
        {
            if (_values[index].Equals(v)) return false;
            _values[index] = v;
            return true;
        }

        sealed class Data
        {
            public ComputeShader Shader;
            public int Kernel;
            public SkyParameters State;
            public TextureHandle Sky, Transmission, Noise, Output;
            public Vector4 Grid, Center, Slots, Receiver, FarParams;
            public Matrix4x4 FarMatrix;
            public TextureHandle FarDepth;
            public Vector4[] Lights;
            public SkyCloudInterior Owner;
        }

        internal static bool Near(float eye, Vector4 layer)
            => eye >= layer.x - Span * 0.5f && eye <= layer.x + layer.y + Span * 0.5f;

        // The light index used by URP's shadow atlas is its visible slot minus
        // the main light, not the position in the artist's list of emitters.
        int ShadowSlots(in FeatureGraphContext graph, out Vector4 slots)
        {
            slots = -Vector4.one;
            var lights = graph.LightData;
            var cull = graph.FrameData.Get<UniversalRenderingData>().cullResults;
            int limit = Mathf.Min(UniversalRenderPipeline.maxVisibleAdditionalLights, lights.additionalLightsCount);
            int found = 0;
            for (int i = 0, slot = 0; i < lights.visibleLights.Length && slot < limit; ++i)
            {
                if (i == lights.mainLightIndex) continue;
                var l = lights.visibleLights[i].light;
                if (l && l.shadows != LightShadows.None && l.shadowStrength > 0 && l.cullingMask != 0)
                    for (int j = 0; j < _count; ++j)
                        if (l == _emitters[j] && cull.GetShadowCasterBounds(i, out _))
                        {
                            slots[j] = slot;
                            ++found;
                        }
                ++slot;
            }
            return found;
        }

        internal void Record(in FeatureGraphContext graph, SkyFrame frame, ComputeShader cs, Kernels kernels,
            TextureHandle transmission, TextureHandle noise, bool newNoise, TsukuyomiTimeOfDay clock)
        {
            var s = frame.State;
            float h = s.View.x;
            if (s.Interior.x <= 0 || !(Near(h, s.Cloud) ||
                (s.Deck.w > 0 && s.DeckStyle.x > 0 && Near(h, s.Deck)) ||
                (s.Ice.w > 0 && s.Ice.z > 0 && Near(h, s.Ice))))
            {
                Invalidate();
                return;
            }
            Vector3 eye = graph.CameraData.camera.transform.position * s.KmPerUnit;
            eye.y = h;
            Vector3 center = new(Mathf.Round(eye.x / Step) * Step, Mathf.Round(h / Step) * Step,
                Mathf.Round(eye.z / Step) * Step);
            var delta = center - eye;
            frame.LightGrid = new Vector4(delta.x, delta.y, delta.z, 1 / Span);
            frame.Irradiance = SkyRuntime.Import(graph, "Tsukuyomi Cloud Interior", Size, Size,
                GraphicsFormat.R16G16B16A16_SFloat, ref _volume, out bool replaced, Size);
            bool lampsChanged = Gather(clock ? clock.cloudLights : null, s);
            int main = 0;
            bool additional = false;
            float near = graph.CameraData.maxShadowDistance;
            Vector4 slots = -Vector4.one, farParams = Vector4.zero;
            Matrix4x4 farMatrix = Matrix4x4.identity;
            TextureHandle farDepth = graph.RenderGraph.defaultResources.defaultShadowTexture;
            var resources = graph.FrameData.Get<UniversalResourceData>();
            if (s.SceneShadows > 0 && near > 0)
            {
                var shadows = graph.FrameData.Get<UniversalShadowData>();
                int index = graph.LightData.mainLightIndex;
                if (shadows.supportsMainLightShadows && resources.mainShadowsTexture.IsValid() &&
                    (uint)index < (uint)graph.LightData.visibleLights.Length)
                {
                    var sun = graph.LightData.visibleLights[index].light;
                    Vector3 key = new(s.Interior.y, s.Interior.z, s.Interior.w);
                    if (sun && sun.shadows != LightShadows.None && sun.shadowStrength > 0 &&
                        sun.type == LightType.Directional && Vector3.Dot(-sun.transform.forward, key) > 0.999f)
                    {
                        farDepth = FroxelShadow.Record(graph, s.ShadowReachKm / s.KmPerUnit, 1024, 1, out farMatrix, out farParams);
                        if (farParams.x > 0 || graph.FrameData.Get<UniversalRenderingData>().cullResults.GetShadowCasterBounds(index, out _))
                            main = shadows.mainLightShadowCascadesCount > 1 ? 2 : 1;
                    }
                }
                additional = _count > 0 && shadows.supportsAdditionalLightShadows &&
                    resources.additionalShadowsTexture.IsValid() && ShadowSlots(graph, out slots) > 0;
            }
            int inputs = (main > 0 ? 1 : 0) | (farParams.x > 0 ? 2 : 0) | (additional ? 4 : 0);
            // When the final caster leaves the cull, refresh the old affected
            // region once. Entering or leaving a shadow split is a light change,
            // not a cloud-shape change or a camera cut.
            if ((inputs | _shadowInputs) != 0)
                frame.SceneShadowReach = Mathf.Max(near * s.KmPerUnit,
                    ((inputs | _shadowInputs) & 2) != 0 ? Mathf.Max(s.ShadowReachKm, _state.ShadowReachKm) : 0) + Step;
            // Casters can move without any change to the light transform.
            // The first grid at the edge of a deck has no prior receiver settings.
            // Do not force a full trace simply because the grid came into range.
            frame.LampsChanged = lampsChanged || (_valid && (s.SceneShadows != _state.SceneShadows ||
                s.ShadowReachKm != _state.ShadowReachKm));
            bool changed = frame.LampsChanged || inputs != _shadowInputs;
            if (_valid && !newNoise && !replaced && !changed && inputs == 0 && center.Equals(_center) &&
                _state.SameLighting(s) && _state.Air.Equals(s.Air) && _state.SameClouds(s)) return;
            using var pass = graph.AddCompute<Data>("Tsukuyomi Cloud Interior");
            var d = pass.Data;
            d.Owner = this;
            d.Shader = cs;
            d.Kernel = kernels.Select(main, additional);
            d.Slots = slots;
            d.Receiver = new Vector4(1 / s.KmPerUnit, s.SeaLevel, s.SceneShadows, inputs);
            d.FarDepth = default;
            if (inputs != 0)
            {
                pass.Builder.UseAllGlobalTextures(true);
                pass.Builder.AllowGlobalStateModification(true);
                if (main != 0)
                {
                    pass.ReadTexture(resources.mainShadowsTexture);
                    d.FarDepth = pass.ReadTexture(farDepth);
                    d.FarParams = farParams;
                    d.FarMatrix = farMatrix;
                }
                if (additional) pass.ReadTexture(resources.additionalShadowsTexture);
            }
            d.Grid = frame.LightGrid;
            d.Center = new Vector4(center.x, center.y, center.z, _count);
            d.Lights ??= new Vector4[3 * MaxLights];
            if (_count > 0) System.Array.Copy(_values, d.Lights, _count * 3);
            d.State = s;
            d.Noise = pass.ReadTexture(noise);
            d.Transmission = pass.ReadTexture(transmission);
            d.Sky = pass.ReadTexture(frame.Sky);
            d.Output = pass.Resources.UseTexture(frame.Irradiance, AccessFlags.WriteAll);
            pass.SetRenderFunc(static (data, ctx) =>
            {
                var cmd = ctx.cmd;
                var shader = data.Shader;
                int k = data.Kernel;
                data.State.Bind(cmd, shader);
                cmd.SetComputeVectorParam(shader, GridId, data.Grid);
                cmd.SetComputeVectorParam(shader, Center, data.Center);
                cmd.SetComputeVectorArrayParam(shader, Lamps, data.Lights);
                cmd.SetComputeVectorParam(shader, Slots, data.Slots);
                cmd.SetComputeVectorParam(shader, Receiver, data.Receiver);
                if (data.FarDepth.IsValid())
                {
                    cmd.SetComputeTextureParam(shader, k, FarId, data.FarDepth);
                    cmd.SetComputeMatrixParam(shader, FarMapId, data.FarMatrix);
                    cmd.SetComputeVectorParam(shader, FarParamsId, data.FarParams);
                }
                cmd.SetComputeTextureParam(shader, k, SkyCloudShadow.Noise, data.Noise);
                cmd.SetComputeTextureParam(shader, k, SkyRuntime.TransmissionId, data.Transmission);
                cmd.SetComputeTextureParam(shader, k, SkyRuntime.SkyId, data.Sky);
                cmd.SetComputeTextureParam(shader, k, Output, data.Output);
                cmd.DispatchCompute(shader, k, Size / 4, Size / 4, Size / 4);
                data.Owner._shadowInputs = (int)data.Receiver.w;
                data.Owner._center = data.Center;
                data.Owner._state = data.State;
                data.Owner._valid = true;
            });
        }
    }
}
