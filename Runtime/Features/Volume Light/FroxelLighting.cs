using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    internal sealed class FroxelLighting
    {
        static readonly int SkyId = Shader.PropertyToID("_FogSky");
        static readonly int CloudsId = Shader.PropertyToID("_FogClouds");
        static readonly int AmbientId = Shader.PropertyToID("_FogAmbient");
        static readonly int SkyOutputId = Shader.PropertyToID("_FogSkyOutput");
        static readonly int IrradianceId = Shader.PropertyToID("_FogIrradiance");
        static readonly int HistoryId = Shader.PropertyToID("_FogHistory");
        static readonly int OutputId = Shader.PropertyToID("_FogOutput");
        static readonly int GridId = Shader.PropertyToID("_TsFroxelGrid");
        static readonly int PartitionId = Shader.PropertyToID("_TsFroxelPartition");
        static readonly int VolumesId = Shader.PropertyToID("_FogVolumes");
        static readonly int PatternId = Shader.PropertyToID("_FogPattern");
        static readonly int FieldId = Shader.PropertyToID("_FogField");
        static readonly int WindId = Shader.PropertyToID("_FogWind");
        static readonly int FarShadowId = Shader.PropertyToID("_FogShadow");
        static readonly int FarMapId = Shader.PropertyToID("_FogShadowMatrix");
        static readonly int FarSettingsId = Shader.PropertyToID("_FogShadowParams");
        static readonly int RaysId = Shader.PropertyToID("_FogRays");
        static readonly int EyeId = Shader.PropertyToID("_FogEye");
        static readonly int HeightId = Shader.PropertyToID("_FogHeight");
        static readonly int LayersId = Shader.PropertyToID("_FogLayers");
        static readonly int MediumId = Shader.PropertyToID("_FogMedium");
        static readonly int MainId = Shader.PropertyToID("_FogMain");
        static readonly int TintId = Shader.PropertyToID("_FogTint");
        static readonly int LightsId = Shader.PropertyToID("_FogLights");
        static readonly int PreviousId = Shader.PropertyToID("_FogPreviousProjection");
        static readonly int OffsetId = Shader.PropertyToID("_FogEyeOffset");
        static readonly int TemporalId = Shader.PropertyToID("_FogTemporal");

        readonly ComputeShader _shader;
        readonly int _scatter, _ambient;
        readonly LocalKeyword _single, _cascades, _additional, _mainCookie, _additionalCookies;
        public bool Supported => _shader.IsSupported(_scatter) && _shader.IsSupported(_ambient);

        public FroxelLighting(ComputeShader shader)
        {
            _shader = shader;
            _scatter = shader.FindKernel("ScatterFog");
            _ambient = shader.FindKernel("FogSkyLight");
            _single = new LocalKeyword(shader, "FOG_MAIN_SINGLE");
            _cascades = new LocalKeyword(shader, "FOG_MAIN_CASCADE");
            _additional = new LocalKeyword(shader, "FOG_ADD_SHADOWS");
            _mainCookie = new LocalKeyword(shader, "FOG_MAIN_COOKIE");
            _additionalCookies = new LocalKeyword(shader, "FOG_ADD_COOKIE");
        }

        internal struct Sample
        {
            public Matrix4x4 Projection;
            public Vector3 Eye, Sun, Color;
            public float Density, Range, Near, ShadowStrength;
            public int Sequence, LightSet, LocalState;
            public Light Main;
            public Texture Cookie;
            public bool CloudCookie;
            public Light TwilightKey;
            public Vector3 Solar;

            // Return a cap, not a new history weight. The usual ramp, density test,
            // disocclusion bounds and per-cell lighting rejection still apply.
            public float HistoryLimit(in Sample previous)
            {
                if (previous.Sequence <= 0 || LightSet != previous.LightSet ||
                    !Mathf.Approximately(Range, previous.Range) || !Mathf.Approximately(Near, previous.Near) ||
                    Mathf.Abs(Density - previous.Density) > 0.2f * Density)
                    return 0;

                bool continuous = TwilightKey && TwilightKey == previous.TwilightKey &&
                    Vector3.Dot(previous.Solar, Solar) >= 0.99984f;
                if (continuous && (Solar.y < 0) != (previous.Solar.y < 0))
                    return 0;

                // At near-zero intensity URP may omit the driven key for a few frames.
                // The medium and the ambient probe are still continuous on the same side
                // of the horizon. Retain a short history only for this dark interval.
                if (Main != previous.Main || Mathf.Abs(ShadowStrength - previous.ShadowStrength) >= 0.25f)
                {
                    bool dark = continuous && !Cookie && !previous.Cookie &&
                        Mathf.Max(Mathf.Abs(Solar.y), Mathf.Abs(previous.Solar.y)) < 0.018f &&
                        Mathf.Max(Color.sqrMagnitude, previous.Color.sqrMagnitude) < 0.001f;
                    return dark ? 0.38f : 0;
                }

                bool sameCookie = Cookie == previous.Cookie || (CloudCookie && previous.CloudCookie);
                if (!Main)
                    return sameCookie ? 1 : 0;

                float cosine = Vector3.Dot(previous.Sun, Sun);
                if (cosine <= 0.996f)
                    return 0; // Also rejects the actual sun/moon reversal.

                float delta2 = (previous.Color - Color).sqrMagnitude;
                if (!continuous || cosine < 0.99984f)
                    return sameCookie && delta2 < 0.0625f * Color.sqrMagnitude + 0.000001f ? 1 : 0;

                // Only the projected cloud cookie is faded to zero at the horizon.
                // Never carry an artist cookie across a swap or a large lighting cut.
                if (!sameCookie && ((Cookie && !CloudCookie) || (previous.Cookie && !previous.CloudCookie)))
                    return 0;

                float scale = Mathf.Max(0.065f, Mathf.Max(Color.magnitude, previous.Color.magnitude));
                float relative = Mathf.Sqrt(delta2) / scale;
                if (relative >= 0.85f)
                    return 0;

                float limit = Mathf.Lerp(1, 0.16f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.025f, 0.58f, relative)));
                return sameCookie ? limit : Mathf.Min(0.52f, limit);
            }
        }

        internal sealed class History
        {
            internal bool FrontB;
            internal Sample Previous;
        }

        sealed class AmbientData
        {
            public ComputeShader Shader;
            public int Kernel;
            public Vector4 Ambient;
            public TextureHandle Sky, Clouds, Target;
        }

        // One cosine-weighted hemisphere per camera. Keep the result on the GPU so a change of
        // weather is visible immediately, even between the environment cubemap's readbacks.
        TextureHandle Irradiance(in FeatureGraphContext graph, SkyFrame sky)
        {
            using var node = graph.AddCompute<AmbientData>("Tsukuyomi Froxel Sky Light");
            var d = node.Data;
            d.Shader = _shader;
            d.Kernel = _ambient;
            bool hasSky = sky != null && sky.Sky.IsValid();
            bool clouds = hasSky && sky.Clouds.IsValid();
            var black = graph.RenderGraph.defaultResources.blackTexture;
            d.Sky = node.ReadTexture(hasSky ? sky.Sky : black);
            d.Clouds = node.ReadTexture(clouds ? sky.Clouds : black);
            d.Ambient = new Vector4(0, 0, 0, clouds ? (sky.State.Flight ? 3 : 2) : 1);
            if (!hasSky)
            {
                var sh = RenderSettings.ambientProbe;
                d.Ambient = new Vector4(sh[0, 0], sh[1, 0], sh[2, 0], 0) * 0.282095f;
            }
            var desc = new TextureDesc(1, 1)
            {
                name = "Tsukuyomi Fog Irradiance", enableRandomWrite = true,
                colorFormat = GraphicsFormat.R16G16B16A16_SFloat
            };
            d.Target = node.Resources.CreateTexture(desc, AccessFlags.WriteAll);
            node.SetRenderFunc(static (data, ctx) =>
            {
                var cmd = ctx.cmd;
                int k = data.Kernel;
                var cs = data.Shader;
                cmd.SetComputeVectorParam(cs, AmbientId, data.Ambient);
                cmd.SetComputeTextureParam(cs, k, SkyId, data.Sky);
                cmd.SetComputeTextureParam(cs, k, CloudsId, data.Clouds);
                cmd.SetComputeTextureParam(cs, k, SkyOutputId, data.Target);
                cmd.DispatchCompute(cs, k, 1, 1, 1);
            });
            return d.Target;
        }

        sealed class ScatterData
        {
            public FroxelLighting Owner;
            public TextureHandle Sky, Previous, Local;
            public TextureHandle Field, FarShadow;
            public Vector4 Partition, Wind, Pattern, FarSettings;
            public Vector4[] Volumes;
            public Matrix4x4 FarMap;
            public Matrix4x4 Rays, PreviousProjection;
            public Vector4 Grid, Height, Layers, Medium, Main, Tint, Offset, Temporal;
            public History History;
            public Sample Current;
            public int Cascades, Count;
            public bool AdditionalShadows, AdditionalCookies;
            public Vector4[] Lights;
        }

        // Pack only tagged lights, retaining each URP slot for its attenuation, cookie and atlas.
        static void CaptureLights(ScatterData d, UniversalLightData data, in TsukuyomiVolumeLightResolvedSettings s)
        {
            var lights = data.visibleLights;
            bool cookies = UniversalRenderPipeline.asset && UniversalRenderPipeline.asset.supportsLightCookies;
            int main = data.mainLightIndex;
            if (s.EnableMainLightContribution && s.Scattering > 0 && (uint)main < (uint)lights.Length)
            {
                var sun = lights[main];
                d.Current.Main = sun.light;
                d.Current.Sun = sun.localToWorldMatrix.GetColumn(2);
                d.Current.Cookie = cookies && sun.light ? sun.light.cookie : null;
                d.Current.CloudCookie = d.Current.Cookie && TsukuyomiTimeOfDay.Active is { } clock &&
                    clock.CloudShadow.Current == d.Current.Cookie;
                d.Current.Color = (Vector4)sun.finalColor;
            }

            d.Count = 0;
            d.AdditionalShadows = false;
            d.AdditionalCookies = false;
            if (!s.EnableAdditionalLightsContribution || data.additionalLightsCount == 0) return;
            int limit = Mathf.Min(256, Mathf.Min(UniversalRenderPipeline.maxVisibleAdditionalLights, data.additionalLightsCount));
            for (int i = 0, slot = 0; i < lights.Length && slot < limit; ++i)
            {
                if (i == main) continue;
                var visible = lights[i];
                var light = visible.light;
                int index = slot++;
                float reach = d.Current.Range + visible.range;
                Vector3 position = visible.localToWorldMatrix.GetColumn(3);
                if (visible.lightType != LightType.Directional && (position - d.Current.Eye).sqrMagnitude > reach * reach)
                    continue;
                if (TsukuyomiVolumetricLightManager.TryGet(light, out var fog) && fog.Scattering > 0)
                {
                    d.Lights ??= new Vector4[256];
                    d.Lights[d.Count++] = new Vector4(index, Mathf.Clamp(fog.Anisotropy, -0.98f, 0.98f),
                        fog.Scattering, fog.Radius * fog.Radius);
                    d.AdditionalShadows |= light.shadows != LightShadows.None && light.shadowStrength > 0;
                    d.AdditionalCookies |= cookies && light.cookie;
                    unchecked
                    {
                        d.Current.LightSet = 31 * d.Current.LightSet + light.GetHashCode();
                        d.Current.LocalState = 31 * d.Current.LocalState + visible.localToWorldMatrix.GetHashCode()
                            + visible.finalColor.GetHashCode() + visible.spotAngle.GetHashCode() + visible.range.GetHashCode()
                            + d.Lights[d.Count - 1].GetHashCode();
                    }
                }
            }
        }

        public void Record(in FeatureGraphContext graph, SkyFrame sky, FroxelFrame frame, Matrix4x4 rays,
            History history, in TsukuyomiVolumeLightResolvedSettings s, TextureHandle previous, TextureHandle local,
            bool reset, FroxelMedia media, RTHandle neutral)
        {
            var farShadow = FroxelShadow.Record(graph, s, frame.Grid.w, out var farMap, out var farSettings);
            var field = media.Field(graph, neutral, out bool hasNoise);
            var ambient = s.FroxelSkyScattering > 0 ? Irradiance(graph, sky) : graph.RenderGraph.defaultResources.blackTexture;
            using var pass = graph.AddCompute<ScatterData>("Tsukuyomi Froxel Scattering");
            var d = pass.Data;
            d.Owner = this;
            d.History = history;
            d.Rays = rays;
            d.Grid = frame.Grid;
            d.Partition = frame.Partition;
            d.FarShadow = pass.ReadTexture(farShadow);
            d.FarMap = farMap;
            d.FarSettings = farSettings;
            d.Field = pass.ReadTexture(field);
            d.Wind = s.WindOffset;
            d.Wind.w = hasNoise ? s.Turbulence : -1;
            d.Pattern = new Vector4(s.Noise, 1 / s.NoiseScale, media.Count, media.ClearCount);
            d.Current = new Sample
            {
                Eye = graph.CameraData.worldSpaceCameraPos, Projection = frame.DirectionToClip,
                Near = frame.Partition.x, ShadowStrength = farSettings.x,
                Density = Mathf.Clamp01(s.Density), Range = frame.Grid.w
            };
            media.Pack(ref d.Volumes, d.Current.Eye, s);
            CaptureLights(d, graph.LightData, s);
            d.Height = new Vector4(s.BaseHeight, s.MaximumHeight, s.EnableGround ? s.GroundHeight : float.MinValue, d.Current.Density);
            d.Layers = new Vector4(s.FroxelHeightFalloff, s.FroxelGroundMist, 1f / Mathf.Max(0.1f, s.FroxelMistHeight), 0);
            d.Medium = new Vector4(1f / Mathf.Max(0.05f, s.AttenuationDistance), s.FroxelSkyScattering,
                s.EnableProbeVolumeContribution ? s.ProbeVolumeContributionWeight : 0, d.Count);
            d.Main = new Vector4(Mathf.Clamp(s.Anisotropy, -0.98f, 0.98f), d.Current.Main ? s.Scattering : 0, 0, 0);
            d.Tint = s.Tint;

            var last = history.Previous;
            bool temporal = s.TemporalFroxels && s.FroxelHistoryWeight > 0;
            var clock = TsukuyomiTimeOfDay.Active;
            if (clock && clock.stabilizeTwilight && clock.keyLight &&
                (!d.Current.Main || clock.keyLight == d.Current.Main))
            {
                d.Current.Solar = clock.SunDirection;
                if (Mathf.Abs(d.Current.Solar.y) < 0.12f)
                    d.Current.TwilightKey = clock.keyLight;
            }
            float limit = temporal && !reset ? d.Current.HistoryLimit(last) : 0;
            bool valid = limit > 0;
            d.PreviousProjection = valid ? last.Projection : Matrix4x4.identity;
            d.Offset = d.Current.Eye - last.Eye;
            float weight = valid ? Mathf.Min(limit, Mathf.Min(s.FroxelHistoryWeight, last.Sequence / (1f + last.Sequence))) : 0;
            d.Current.Sequence = temporal ? (valid ? Mathf.Min(128, last.Sequence + 1) : 1) : 0;
            d.Temporal = new Vector4(weight, (Time.renderedFrameCount & 63) / 64f, last.LocalState == d.Current.LocalState ? 0 : 1, 0);

            d.Sky = pass.ReadTexture(ambient);
            d.Previous = pass.ReadTexture(previous);
            d.Local = pass.Resources.UseTexture(local, AccessFlags.WriteAll);
            pass.Builder.UseAllGlobalTextures(true);
            pass.Builder.AllowGlobalStateModification(true);
            var shadows = graph.FrameData.Get<UniversalShadowData>();
            var resources = graph.FrameData.Get<UniversalResourceData>();
            d.Cascades = 0;
            if (d.Current.Main && d.Current.Main.shadows != LightShadows.None &&
                shadows.supportsMainLightShadows && resources.mainShadowsTexture.IsValid())
            {
                d.Cascades = shadows.mainLightShadowCascadesCount;
                pass.ReadTexture(resources.mainShadowsTexture);
            }
            d.AdditionalShadows &= shadows.supportsAdditionalLightShadows && resources.additionalShadowsTexture.IsValid();
            if (d.AdditionalShadows) pass.ReadTexture(resources.additionalShadowsTexture);
            pass.SetRenderFunc(static (data, ctx) => data.Owner.Dispatch(data, ctx.cmd));
        }

        void Dispatch(ScatterData d, ComputeCommandBuffer cmd)
        {
            var cs = _shader;
            int k = _scatter;
            cmd.SetKeyword(cs, _single, d.Cascades == 1);
            cmd.SetKeyword(cs, _cascades, d.Cascades > 1);
            cmd.SetKeyword(cs, _additional, d.AdditionalShadows);
            // URP can enable cookies with only the sun bound. A compute kernel cannot reference
            // the additional atlas until a tagged light actually uses it (and vice versa).
            cmd.SetKeyword(cs, _mainCookie, d.Current.Cookie);
            cmd.SetKeyword(cs, _additionalCookies, d.AdditionalCookies);
            cmd.SetComputeVectorParam(cs, GridId, d.Grid);
            cmd.SetComputeVectorParam(cs, PartitionId, d.Partition);
            cmd.SetComputeVectorParam(cs, WindId, d.Wind);
            cmd.SetComputeVectorParam(cs, PatternId, d.Pattern);
            if (d.Pattern.z > 0) cmd.SetComputeVectorArrayParam(cs, VolumesId, d.Volumes);
            cmd.SetComputeTextureParam(cs, k, FieldId, d.Field);
            cmd.SetComputeTextureParam(cs, k, FarShadowId, d.FarShadow);
            cmd.SetComputeMatrixParam(cs, FarMapId, d.FarMap);
            cmd.SetComputeVectorParam(cs, FarSettingsId, d.FarSettings);
            cmd.SetComputeMatrixParam(cs, RaysId, d.Rays);
            cmd.SetComputeVectorParam(cs, EyeId, d.Current.Eye);
            cmd.SetComputeVectorParam(cs, HeightId, d.Height);
            cmd.SetComputeVectorParam(cs, LayersId, d.Layers);
            cmd.SetComputeVectorParam(cs, MediumId, d.Medium);
            cmd.SetComputeVectorParam(cs, MainId, d.Main);
            cmd.SetComputeVectorParam(cs, TintId, d.Tint);
            if (d.Count > 0) cmd.SetComputeVectorArrayParam(cs, LightsId, d.Lights);
            cmd.SetComputeMatrixParam(cs, PreviousId, d.PreviousProjection);
            cmd.SetComputeVectorParam(cs, OffsetId, d.Offset);
            cmd.SetComputeVectorParam(cs, TemporalId, d.Temporal);
            cmd.SetComputeTextureParam(cs, k, IrradianceId, d.Sky);
            cmd.SetComputeTextureParam(cs, k, HistoryId, d.Previous);
            cmd.SetComputeTextureParam(cs, k, OutputId, d.Local);
            cmd.DispatchCompute(cs, k, ((int)d.Grid.x + 7) / 8, ((int)d.Grid.y + 7) / 8, (int)d.Grid.z / 4);
            d.History.Previous = d.Current;
            d.History.FrontB = !d.History.FrontB;
        }
    }
}
