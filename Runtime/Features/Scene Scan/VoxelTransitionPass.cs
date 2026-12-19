using System.Collections.Generic;
using System;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering;
using UnityEngine;

namespace Tsukuyomi.Rendering
{
    [Serializable, InjectionPoint(InjectionPoint.BeforePostProcess)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Tsukuyomi.Rendering", "Tsukuyomi.Rendering", "VoxelTransitionPlugin")]
    public sealed class VoxelTransitionPass : RenderPassBase
    {
        public VoxelTransitionPass() => InjectionPoint = InjectionPoint.BeforePostProcess;
        public override string Name => "VoxelTransition";
        public VoxelTransitionParameters VoxelTransition = VoxelTransitionParameters.Default;

        public override void Build(PassPlanBuilder plan)
            => plan.Service(SceneEffectPass.Key, () => new SceneEffectPass()).Register(this);
    }

    [System.Serializable]
    public sealed class TsukuyomiVoxelTransitionPass : CameraEffectPass<VoxelTransitionParameters>
    {
        private readonly VoxelTransitionPass _defaults;
        public TsukuyomiVoxelTransitionPass() { }
        internal TsukuyomiVoxelTransitionPass(VoxelTransitionPass settings) => _defaults = settings;
        internal bool Prepared { get; private set; }
        public override void PrepareRecording(in PassCameraContext context, ref RenderingData data)
        {
            if (_defaults != null) UpdateSettings(context.Camera, _defaults, context.Volumes);
            Prepared = !context.Frame.CameraData.isPreviewCamera && Configure(context.Camera);
        }
        public override void Deactivate(Camera camera) => Prepared = false;

        private readonly TextureSlot _source = TextureSlot.Read("Voxel Transition Source", BuiltinTexture.ActiveColor);
        private readonly TextureSlot _depth = TextureSlot.Read("Voxel Transition Depth", BuiltinTexture.CameraDepthTexture);
        private Material _material;
        private Shader _shader;
        private bool _missingShaderLogged;
        public override string Name => "Tsukuyomi Voxel Transition";
        protected override VoxelTransitionParameters DefaultParameters => VoxelTransitionParameters.Default;
        protected override bool ResolveSettings(RenderPassBase profile, UnityEngine.Rendering.VolumeStack stack, out VoxelTransitionParameters parameters)
            => SceneEffectSettings.Resolve(profile as VoxelTransitionPass, stack, out parameters);
        protected override void ApplyAnimation(ref VoxelTransitionParameters parameters, in ScanAnimationParameters animation)
        {
            animation.Apply(ref parameters.Coverage);
            parameters.SamplingCompleted = animation.SamplingCompleted;
        }

        public override void CollectTextureSlots(List<TextureSlot> slots) { slots.Add(_source); slots.Add(_depth); }
        public override bool IsActive(in FrameContext frame) => Prepared && TryGetActiveParameters(frame.CameraData.camera, out var p) && p.Coverage.Blend > 0f;

        // If both UVs are unchanged, the composite needs only the screen opening.
        // In particular a completed world scan may still be closing on screen.
        internal bool TryGetScreenOnly(Camera camera, out ScanCoverageParameters coverage)
        {
            coverage = default;
            if (!TryGetActiveParameters(camera, out var p) || p.Coverage.Blend <= 0f || !ScreenOnly(p)) return false;
            coverage = p.Coverage;
            return true;
        }

        private static bool ScreenOnly(in VoxelTransitionParameters p) =>
            (p.SamplingCompleted || p.SamplingStrength <= 0f)
            && (p.DistortionStrength <= 0f || p.Coverage.ScreenProgress >= 1f);

        private bool Configure(Camera camera)
        {
            if (!TryGetActiveParameters(camera, out var p) || p.Coverage.Blend <= 0f || ScreenOnly(p)) return false;
            if (SystemInfo.supportedRenderTargetCount < 3 ||
                !SupportsAttachment(GraphicsFormat.R32G32B32A32_SFloat) || !SupportsAttachment(GraphicsFormat.R32_SFloat))
                return false;
            if (!TsukuyomiRenderPipelineResourcesProvider.TryGet(out var resources)) return false;
            var shader = resources.VoxelTransitionShader;
            if (!shader)
            {
                if (!_missingShaderLogged) Debug.LogError("VoxelTransition requires VoxelTransitionShader in TsukuyomiRenderPipelineResources.");
                _missingShaderLogged = true; return false;
            }
            _missingShaderLogged = false;
            if (_shader != shader || !_material)
            {
                if (_material) CoreUtils.Destroy(_material);
                _shader = shader; _material = CoreUtils.CreateEngineMaterial(shader);
            }
            return _material != null;
        }

        private static bool SupportsAttachment(GraphicsFormat format) =>
            SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Render)
            && SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Sample);

        private sealed class Data
        {
            public Material Material;
            public TextureHandle Source;
            public Vector4 Origin, Range, Curves, Transition;
        }

        public override void RecordGraph(in FeatureGraphContext graph)
        {
            if (!_material || !TryGetActiveParameters(graph.CameraData.camera, out var p)) return;
            var source = graph.GetTexture(_source); var depth = graph.GetTexture(_depth);
            if (!source.IsValid() || !depth.IsValid() || graph.Resources.IsActiveTargetBackBuffer
                || graph.RenderGraph.GetTextureDesc(source).bindTextureMS) return;
            var sampledDesc = ScanEffectShaderData.ColorDesc(graph, source, "VoxelTransitionSampled", GraphicsFormat.R32G32B32A32_SFloat);
            var distortedDesc = ScanEffectShaderData.ColorDesc(graph, source, "VoxelTransitionDistorted", GraphicsFormat.R32G32B32A32_SFloat);
            var maskDesc = ScanEffectShaderData.ColorDesc(graph, source, "VoxelTransitionScreenMask", GraphicsFormat.R32_SFloat);
            TextureHandle sampled, distorted, mask;
            using (var node = graph.AddRaster<Data>(Name))
            {
                node.Data.Source = node.ReadTexture(source); node.ReadTexture(depth);
                sampled = node.ColorAttachment(sampledDesc, 0, AccessFlags.WriteAll);
                distorted = node.ColorAttachment(distortedDesc, 1, AccessFlags.WriteAll);
                mask = node.ColorAttachment(maskDesc, 2, AccessFlags.WriteAll);
                node.Data.Material = _material;
                node.Data.Origin = ScanEffectShaderData.Origin(p.Coverage);
                node.Data.Range = ScanEffectShaderData.Range(p.Coverage, p.CellSize);
                node.Data.Curves = ScanEffectShaderData.Curves(p.Coverage);
                node.Data.Transition = new Vector4(Mathf.Clamp01(p.SamplingStrength), p.SamplingCompleted ? 1f : 0f,
                    Mathf.Clamp01(p.DistortionStrength), 0f);
                node.SetRenderFunc(static (data, context) =>
                {
                    data.Material.SetVector("_ScanOriginProgress", data.Origin);
                    data.Material.SetVector("_ScanGridRange", data.Range);
                    data.Material.SetVector("_ScanCurveParams", data.Curves);
                    data.Material.SetVector("_ScanTransitionParams", data.Transition);
                    Blitter.BlitTexture(context.cmd, data.Source, new Vector4(1, 1, 0, 0), data.Material, 0);
                });
            }
            var frame = graph.FrameData.GetOrCreate<ScanEffectFrameResources>();
            frame.OriginalColor = source; frame.SampledColor = sampled; frame.DistortedColor = distorted;
            frame.ScreenMask = mask; frame.OpeningActive = true; frame.OpeningCoverage = p.Coverage;
        }

        public override void Dispose()
        {
            if (_material) CoreUtils.Destroy(_material);
            _material = null; _shader = null; ClearAllCameras();
        }
    }
}
