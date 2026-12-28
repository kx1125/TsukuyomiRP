using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    // Stored only in the current graph. The handles alternate roles on the next camera invocation.
    internal sealed class FroxelFrame : ContextItem
    {
        public TextureHandle Integrated;
        public Matrix4x4 DirectionToClip;
        public Vector4 Grid;
        public Vector4 Partition;
        public override void Reset() => Integrated = default;
    }

    internal sealed class FroxelFogPass : GraphFeaturePass
    {
        const GraphicsFormat Format = GraphicsFormat.R16G16B16A16_SFloat;
        const GraphicsFormatUsage Usage = GraphicsFormatUsage.Sample | GraphicsFormatUsage.Linear | GraphicsFormatUsage.LoadStore;
        const string A = "Tsukuyomi Froxel A", B = "Tsukuyomi Froxel B";
        static readonly int GridId = Shader.PropertyToID("_TsFroxelGrid");
        static readonly int PartitionId = Shader.PropertyToID("_TsFroxelPartition");
        static readonly int DirectionToClipId = Shader.PropertyToID("_TsFroxelDirectionToClip");
        static readonly int IntegratedId = Shader.PropertyToID("_TsFroxelIntegrated");
        static readonly int RaysId = Shader.PropertyToID("_FogRays");
        static readonly int LocalId = Shader.PropertyToID("_FogLocal");
        static readonly int OutputId = Shader.PropertyToID("_FogOutput");
        static readonly int AerialId = Shader.PropertyToID("_FogAir");
        static readonly int AirRGBId = Shader.PropertyToID("_FogAirRGB");
        static readonly int AerialParamsId = Shader.PropertyToID("_FogAirParams");
        static readonly int DepthId = Shader.PropertyToID("_CameraDepthTexture");

        readonly VolumeLightPass.FroxelResolution _quality;
        readonly Dictionary<Camera, FroxelLighting.History> _cameras = new();
        ComputeShader _shader;
        FroxelLighting _lighting;
        readonly FroxelMedia _media = new();
        Material _composite;
        RTHandle _blackVolume;
        int _integrate;
        bool _active;
        TsukuyomiVolumeLightResolvedSettings _settings;
        public override string Name => "Froxel Lighting";

        internal FroxelFogPass(VolumeLightPass.FroxelResolution quality) => _quality = quality;

        public override void Build(PassPlanBuilder plan)
        {
            var light = plan.Add(this, RenderPassEvent.BeforeRenderingPrePasses, () => _active);
            plan.Requires(light, SkyRuntime.Capability, optional: true);
            var compose = plan.Add(new Composite(this), RenderPassEvent.AfterRenderingSkybox, () => _active);
            plan.After(compose, light);
            plan.Requires(compose, SkyRuntime.AerialCapability, optional: true);
            plan.After(plan.Add(new Clear(this), RenderPassEvent.AfterRenderingTransparents, () => _active), compose);
        }

        public override void Initialize()
        {
            if (!SystemInfo.supportsComputeShaders || !SystemInfo.supports3DTextures ||
                !SystemInfo.IsFormatSupported(Format, Usage)) return;
            _shader = Resources.Load<ComputeShader>("TsukuyomiSky/FroxelFog");
            var shader = Resources.Load<Shader>("TsukuyomiSky/SkyComposite");
            if (!_shader || !shader || !shader.isSupported || !_shader.HasKernel("IntegrateFog") ||
                !_shader.HasKernel("ScatterFog") || !_shader.HasKernel("FogSkyLight")) return;
            _integrate = _shader.FindKernel("IntegrateFog");
            _lighting = new FroxelLighting(_shader);
            if (!_shader.IsSupported(_integrate) || !_lighting.Supported) return;
            _blackVolume = RTHandles.Alloc(CoreUtils.blackVolumeTexture);
            _composite = CoreUtils.CreateEngineMaterial(shader);
        }

        public bool PrepareCamera(in PassCameraContext context, in TsukuyomiVolumeLightResolvedSettings settings)
        {
            var camera = context.Camera;
            var data = context.Frame.CameraData;
            var desc = data.cameraTargetDescriptor;
            _settings = settings;
            _active = _composite && settings.Enabled && camera && !camera.orthographic &&
                !camera.stereoEnabled && !data.isPreviewCamera && camera.cameraType != CameraType.Reflection &&
                data.renderType == CameraRenderType.Base && desc.width > 0 && desc.height > 0 &&
                desc.dimension == TextureDimension.Tex2D && settings.Distance > camera.nearClipPlane;
            if (_active)
            {
                float range = Mathf.Min(camera.farClipPlane, Mathf.Max(settings.Distance, settings.FarDistance));
                _media.Collect(camera, data.worldSpaceCameraPos, range, settings);
                _active = settings.IsActive || _media.HasAdditions;
            }
            if (!_active && camera && _cameras.Remove(camera))
                context.Frame.Resources.ResetHistory();
            return _active;
        }

        public override bool IsActive(in FrameContext frame) => _active;
        public override void ReleaseCamera(Camera camera) => _cameras.Remove(camera);
        public override void Dispose()
        {
            _cameras.Clear();
            _media.Dispose();
            _blackVolume?.Release();
            _blackVolume = null;
            CoreUtils.Destroy(_composite);
            _composite = null;
        }

        static TextureHandle Import(in FeatureGraphContext graph, string key, in RenderTextureDescriptor desc,
            out bool reset)
        {
            var handle = graph.ResourceHub.GetOrCreateHistoryTexture(key, desc, out reset, allowGradualZoom: true);
            if (reset)
            {
                handle.rt.wrapMode = TextureWrapMode.Clamp;
                handle.rt.filterMode = FilterMode.Bilinear;
            }
            return graph.RenderGraph.ImportTexture(handle);
        }

        sealed class IntegrateData
        {
            internal ComputeShader Shader;
            internal int Kernel;
            internal Vector4 Grid, Partition, Air;
            internal Matrix4x4 Rays;
            internal TextureHandle Aerial, AirRGB, Local, Output;
        }

        public override void RecordGraph(in FeatureGraphContext graph)
        {
            var camera = graph.CameraData.camera;
            if (!_cameras.TryGetValue(camera, out var history)) _cameras.Add(camera, history = new FroxelLighting.History());
            var desc = graph.CameraData.cameraTargetDescriptor;
            int tile = _quality == VolumeLightPass.FroxelResolution.Medium ? 12 : 8;
            int nearSlices = _quality == VolumeLightPass.FroxelResolution.Ultra ? 128 : 64;
            float near = Mathf.Min(camera.farClipPlane, _settings.Distance);
            float range = Mathf.Min(camera.farClipPlane, Mathf.Max(near, _settings.FarDistance));
            int extra = range > near + 0.01f ? nearSlices / 2 : 0;
            if (extra == 0) range = near;
            int slices = nearSlices + extra;
            // Bound persistent memory even on very large/offline targets. Keep square tiles.
            tile = Mathf.Max(tile, Mathf.Max((desc.width + 319) / 320, (desc.height + 179) / 180));
            int width = (desc.width + tile - 1) / tile, height = (desc.height + tile - 1) / tile;
            var volume = new RenderTextureDescriptor(width, height, Format, 0)
            {
                enableRandomWrite = true, msaaSamples = 1, dimension = TextureDimension.Tex3D, volumeDepth = slices
            };
            var previous = Import(graph, history.FrontB ? B : A, volume, out bool changed);
            var local = Import(graph, history.FrontB ? A : B, volume, out bool replaced);
            var frame = graph.FrameData.GetOrCreate<FroxelFrame>();
            var sky = graph.FrameData.Contains<SkyFrame>() ? graph.FrameData.Get<SkyFrame>() : null;
            // Use CPU projection space (+Y up) for both generation and sampling. Jitter only affects
            // the reconstructed surface ray, never the world-space positions of the history cells.
            var view = graph.CameraData.GetViewMatrix();
            view.SetColumn(3, new Vector4(0, 0, 0, 1));
            var projection = TsukuyomiUpscalingBridge.Projection(graph.CameraData);
            frame.DirectionToClip = projection * view;
            var rays = frame.DirectionToClip.inverse;
            frame.Grid = new Vector4(width, height, slices, range);
            // Match the last near slice's derivative when there is room for a quadratic tail.
            float slope = extra == 0 ? 1 : Mathf.Min(1, (1.6f * near * extra) / (nearSlices * (range - near)));
            frame.Partition = new Vector4(near, nearSlices, slope, extra > 0 ? _settings.FarMultiplier : 0);
            _lighting.Record(graph, sky, frame, rays, history, _settings, previous, local, changed || replaced,
                _media, _blackVolume);

            // Once reprojection has consumed last frame's local scattering, reuse its allocation for
            // this frame's prefix integrals. Only the new local scattering survives as history.
            var air = sky != null && sky.Aerial.IsValid();
            var aerial = air ? sky.Aerial : graph.RenderGraph.ImportTexture(_blackVolume);
            using var pass = graph.AddCompute<IntegrateData>("Tsukuyomi Froxel Integration");
            var data = pass.Data;
            data.Shader = _shader;
            data.Kernel = _integrate;
            data.Grid = frame.Grid;
            data.Partition = frame.Partition;
            data.Rays = rays;
            data.Air = air ? sky.State.Aerial : Vector4.zero;
            data.Aerial = pass.ReadTexture(aerial);
            data.AirRGB = air && sky.AirRGB.IsValid() ? pass.ReadTexture(sky.AirRGB) : data.Aerial;
            data.Local = pass.ReadTexture(local);
            frame.Integrated = data.Output = pass.Resources.UseTexture(previous, AccessFlags.WriteAll);
            pass.SetRenderFunc(static (d, ctx) =>
            {
                var cmd = ctx.cmd;
                var cs = d.Shader;
                int k = d.Kernel;
                cmd.SetComputeVectorParam(cs, GridId, d.Grid);
                cmd.SetComputeVectorParam(cs, PartitionId, d.Partition);
                cmd.SetComputeMatrixParam(cs, RaysId, d.Rays);
                cmd.SetComputeVectorParam(cs, AerialParamsId, d.Air);
                cmd.SetComputeTextureParam(cs, k, AerialId, d.Aerial);
                cmd.SetComputeTextureParam(cs, k, AirRGBId, d.AirRGB);
                cmd.SetComputeTextureParam(cs, k, LocalId, d.Local);
                cmd.SetComputeTextureParam(cs, k, OutputId, d.Output);
                cmd.DispatchCompute(cs, k, ((int)d.Grid.x + 7) / 8, ((int)d.Grid.y + 7) / 8, 1);
            });
        }

        sealed class Composite : GraphFeaturePass
        {
            readonly TextureSlot _depth = TextureSlot.Read("Depth", BuiltinTexture.CameraDepthTexture);
            readonly FroxelFogPass _owner;
            public Composite(FroxelFogPass owner) => _owner = owner;
            public override string Name => "Froxel Composite";
            public override void CollectTextureSlots(List<TextureSlot> slots) => slots.Add(_depth);
            sealed class Data
            {
                internal Material Material;
                internal TextureHandle Depth, Volume;
                internal Vector4 Grid, Partition;
                internal Matrix4x4 Projection;
                internal readonly MaterialPropertyBlock Block = new();
            }
            public override void RecordGraph(in FeatureGraphContext graph)
            {
                var frame = graph.FrameData.Get<FroxelFrame>();
                using var pass = graph.AddRaster<Data>("Tsukuyomi Froxel Composite");
                var d = pass.Data;
                d.Material = _owner._composite;
                d.Grid = frame.Grid;
                d.Partition = frame.Partition;
                d.Projection = frame.DirectionToClip;
                d.Depth = pass.ReadTexture(_depth);
                d.Volume = pass.ReadTexture(frame.Integrated);
                pass.Builder.UseAllGlobalTextures(true);
                pass.Builder.AllowGlobalStateModification(true);
                pass.Builder.SetGlobalTextureAfterPass(frame.Integrated, IntegratedId);
                pass.ColorAttachment(graph.Resources.ActiveColor, access: AccessFlags.ReadWrite);
                pass.SetRenderFunc(static (data, ctx) =>
                {
                    ctx.cmd.SetGlobalVector(GridId, data.Grid);
                    ctx.cmd.SetGlobalVector(PartitionId, data.Partition);
                    ctx.cmd.SetGlobalMatrix(DirectionToClipId, data.Projection);
                    data.Block.Clear();
                    data.Block.SetTexture(DepthId, data.Depth);
                    data.Block.SetTexture(IntegratedId, data.Volume);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, data.Material, 2, MeshTopology.Triangles, 3, 1, data.Block);
                });
            }
        }

        sealed class Clear : GraphFeaturePass
        {
            readonly FroxelFogPass _owner;
            public Clear(FroxelFogPass owner) => _owner = owner;
            public override string Name => "Clear Froxel Fog";
            sealed class Data { }
            public override void RecordGraph(in FeatureGraphContext graph)
            {
                var neutral = graph.RenderGraph.ImportTexture(_owner._blackVolume);
                using var pass = graph.AddRaster<Data>("Tsukuyomi Clear Froxel Fog");
                pass.Builder.AllowGlobalStateModification(true);
                pass.Builder.SetGlobalTextureAfterPass(neutral, IntegratedId);
                pass.SetRenderFunc(static (_, ctx) =>
                {
                    ctx.cmd.SetGlobalVector(GridId, Vector4.zero);
                    ctx.cmd.SetGlobalVector(PartitionId, Vector4.zero);
                });
            }
        }
    }
}
