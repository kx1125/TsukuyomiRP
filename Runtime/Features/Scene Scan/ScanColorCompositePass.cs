using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace Tsukuyomi.Rendering
{
    // Shared color composition contains no timers, controller discovery or gameplay classification.
    internal sealed class ScanColorCompositePass : GraphFeaturePass, System.IDisposable
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static readonly ProfilingSampler OutlineSampler = new("Tsukuyomi Scene Outline");
#endif
        private readonly TsukuyomiVoxelTransitionPass _opening;
        private readonly TsukuyomiScanPostProcessPass _post;
        private readonly TsukuyomiXrayRenderPass _xray;
        private readonly bool _hasOutline;
        private readonly TextureSlot _source = TextureSlot.Read("Effect Source", BuiltinTexture.ActiveColor);
        private readonly TextureSlot _depth = TextureSlot.Read("Effect Depth", BuiltinTexture.CameraDepthTexture);
        private readonly TextureSlot _normals = TextureSlot.Read("Effect Normals", BuiltinTexture.CameraNormals);
        private readonly TextureSlot _motion = TextureSlot.Read("Outline Motion", BuiltinTexture.MotionVectorColor);
        private readonly SceneOutlineTemporal _temporal = new();
        private Material _material;
        private Shader _shader;
        private bool _requiresNormals, _missingShaderLogged;

        public ScanColorCompositePass(TsukuyomiVoxelTransitionPass opening, TsukuyomiScanPostProcessPass post,
            TsukuyomiXrayRenderPass xray, bool ownsPost = false, bool hasOutline = false)
        { _opening = opening; _post = post; _xray = xray; _ownsPost = ownsPost; _hasOutline = hasOutline; }
        private readonly bool _ownsPost;
        internal bool Prepared { get; private set; }
        public override void PrepareRecording(in PassCameraContext context, ref RenderingData data)
        {
            if (_ownsPost) _post?.PrepareRecording(context, ref data);
            var cameraData = context.Frame.CameraData;
            var outline = _hasOutline ? context.Frame.URPFrameData.Get<ScanEffectFrameResources>().Outline : default;
            Prepared = !cameraData.isPreviewCamera && Configure(context.Camera, outline);
            _temporal.Prepare(cameraData, Prepared && outline.Visible && outline.TemporalStability
                ? TsukuyomiRenderPipelineResourcesProvider.Current.SceneOutlineTemporalShader : null);
        }
        // PassSession also calls Deactivate after a successful camera render.
        // Prepare releases ineligible histories. ReleaseCamera handles camera removal.
        public override void Deactivate(Camera camera)
        { Prepared = false; if (_ownsPost) _post?.Deactivate(camera); }
        public override void ReleaseCamera(Camera camera)
        { _temporal.Release(camera); if (_ownsPost) _post?.ReleaseCamera(camera); }
        public override string Name => "Tsukuyomi Scene Effect Color Composite";

        internal bool HasScan(Camera camera) => _post != null && _post.TryGetActive(camera, out _)
            && _post.IsEffectEnabled(camera, ScanPostEffect.Scan);
        private bool HasXray(Camera camera) => _xray != null && _xray.HasHighlight(camera);
        internal bool HasSceneEffects(Camera camera) => HasScan(camera) || _opening?.Prepared == true || HasXray(camera);
        public override bool IsActive(in FrameContext frame) => Enabled && Prepared
            && ((_hasOutline && frame.URPFrameData.Get<ScanEffectFrameResources>().Outline.Visible) || HasSceneEffects(frame.CameraData.camera));

        public override void CollectTextureSlots(List<TextureSlot> slots)
        {
            slots.Add(_source); slots.Add(_depth);
            if (_requiresNormals) slots.Add(_normals);
            if (_temporal.Active) slots.Add(_motion.AsOptional());
        }

        private bool Configure(Camera camera, in SceneOutlineSettings outline)
        {
            _requiresNormals = HasScan(camera) || (outline.Visible && outline.UseNormals);
            if (!outline.Visible && !HasSceneEffects(camera)) return false;
            if (!TsukuyomiRenderPipelineResourcesProvider.TryGet(out var resources)) return false;
            var shader = resources.ScanMainShader;
            if (!shader)
            {
                if (!_missingShaderLogged) Debug.LogError("Scene effect composition requires ScanMainShader.");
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

        private sealed class Data
        {
            public Material Material;
            public TextureHandle Original, Sampled, Distorted, ScreenMask, TargetMask, Excluded, Contribution;
            public Vector4 Origin, Range, Curves, Accent, Tint, Style, GridFlash, GridSettings, Modules;
            public bool DrawOutline;
            public TextureHandle OutlineMask;
            public TextureHandle StableCoverage;
            public Vector4 OutlineParams, OutlineColor, OutlineJitter;
            public float CoverageMode;
        }

        public override void RecordGraph(in FeatureGraphContext graph)
        {
            Camera camera = graph.CameraData.camera;
            var source = graph.GetTexture(_source); var depth = graph.GetTexture(_depth);
            if (!_material || graph.Resources.IsActiveTargetBackBuffer || !source.IsValid() || !depth.IsValid())
            {
                _temporal.Release(camera);
                return;
            }
            var sourceDesc = graph.RenderGraph.GetTextureDesc(source);
            // The fullscreen material reads resolved color, never a raw multisample texture.
            if (sourceDesc.bindTextureMS)
            {
                _temporal.Release(camera);
                return;
            }
            bool scan = HasScan(camera);
            TextureHandle normals = graph.GetTexture(_normals);
            if (_requiresNormals && !normals.IsValid())
            {
                _temporal.Release(camera);
                return;
            }
            var frame = graph.FrameData.GetOrCreate<ScanEffectFrameResources>();
            bool opening = frame.OpeningActive;
            ScanCoverageParameters inlineCoverage = default;
            bool screenOnly = !opening && _opening != null && _opening.TryGetScreenOnly(camera, out inlineCoverage);
            var original = opening ? frame.OriginalColor : source;
            var parameters = ScanPostProcessParameters.Default;
            if (scan) _post.TryGetActive(camera, out parameters);
            var coverage = scan ? parameters.Coverage : opening ? frame.OpeningCoverage
                : screenOnly ? inlineCoverage : frame.XrayCoverage;
            Vector4 outlineParams = default;
            TextureHandle stable = TextureHandle.nullHandle;
            Vector2 compositeJitter = Vector2.zero;
            var outline = _hasOutline ? frame.Outline : default;
            bool drawOutline = outline.Visible;
            // The only Xray target may have been culled while building the draw list.
            if (!drawOutline && !scan && !opening && !frame.TargetContribution.IsValid()) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Scope markers break native render-pass merging, so only record them during a frame capture.
            using var outlineScope = new RenderGraphProfilingScope(graph.RenderGraph,
                drawOutline && FrameDebugger.enabled ? OutlineSampler : null);
#endif
            if (drawOutline)
            {
                float width = Mathf.Clamp(outline.Width, 1f, 8f);
                outlineParams = new Vector4(width / Mathf.Max(1, camera.pixelWidth), width / Mathf.Max(1, camera.pixelHeight),
                    Mathf.Max(.001f, outline.DepthThreshold), outline.UseNormals ? Mathf.Max(.01f, outline.NormalThreshold) : -1f);
                if (_temporal.Active)
                    stable = _temporal.Record(graph, depth, normals, graph.GetTexture(_motion), frame.OutlineExclusion,
                        outlineParams, _requiresNormals, scan, out compositeJitter);
            }
            var outputDesc = TextureDescriptors.ColorLike(sourceDesc, "SceneEffectComposite");
            // Transparent draws will bind this color with the existing camera depth attachment.
            outputDesc.msaaSamples = sourceDesc.msaaSamples;
            TextureHandle output;
            using (var node = graph.AddRaster<Data>(Name))
            {
                node.ReadTexture(depth); if (_requiresNormals) node.ReadTexture(normals);
                node.Data.Original = node.ReadTexture(original);
                node.Data.Sampled = node.ReadTexture(ScanEffectShaderData.Optional(graph, frame.SampledColor));
                node.Data.Distorted = node.ReadTexture(ScanEffectShaderData.Optional(graph, frame.DistortedColor));
                node.Data.ScreenMask = node.ReadTexture(ScanEffectShaderData.Optional(graph, frame.ScreenMask));
                node.Data.TargetMask = node.ReadTexture(ScanEffectShaderData.Optional(graph, graph.Resources.GetTexture(TsukuyomiXrayRenderPass.TargetMaskName)));
                node.Data.Excluded = node.ReadTexture(ScanEffectShaderData.Optional(graph, graph.Resources.GetTexture(TsukuyomiXrayRenderPass.ExcludedMaskName)));
                // Original diagnostic views returned before the target contribution and final blend.
                var contribution = scan && parameters.DebugView >= 2 ? TextureHandle.nullHandle : frame.TargetContribution;
                node.Data.Contribution = node.ReadTexture(ScanEffectShaderData.Optional(graph, contribution));
                output = node.ColorAttachment(outputDesc, access: AccessFlags.WriteAll);
                node.Data.Material = _material;
                node.Data.Origin = ScanEffectShaderData.Origin(coverage);
                node.Data.Range = ScanEffectShaderData.Range(coverage, parameters.CellSize);
                node.Data.Curves = ScanEffectShaderData.Curves(coverage, scan ? parameters.Flash : 0f);
                node.Data.Accent = parameters.AccentColor; node.Data.Tint = parameters.TintColor;
                node.Data.Style = new Vector4(Mathf.Clamp01(parameters.Desaturation), Mathf.Clamp01(parameters.TintStrength),
                    Mathf.Max(0f, parameters.OutlineStrength), Mathf.Max(0f, parameters.FresnelStrength));
                node.Data.GridFlash = new Vector4(Mathf.Max(0f, parameters.SurfaceGridStrength), scan ? Mathf.Max(0f, parameters.FlashStrength) : 0f,
                    scan ? Mathf.Clamp(parameters.DebugView, 0, 6) : 0f, Mathf.Max(0f, parameters.PulseSpeed));
                node.Data.GridSettings = new Vector4(Mathf.Max(1f, parameters.GridSubdivisions), Mathf.Clamp01(parameters.BasicIntensity), parameters.Reveal, parameters.Random01);
                node.Data.Modules = new Vector4(scan ? 1f : 0f, opening ? 1f : screenOnly ? 2f : 0f,
                    contribution.IsValid() ? 1f : 0f, inlineCoverage.ScreenProgress);
                node.Data.DrawOutline = drawOutline;
                node.Data.StableCoverage = node.ReadTexture(stable);
                node.Data.OutlineJitter = compositeJitter;
                node.Data.OutlineMask = node.ReadTexture(frame.OutlineExclusion);
                if (node.Data.DrawOutline)
                {
                    node.Data.OutlineParams = outlineParams;
                    node.Data.OutlineColor = outline.LineColor;
                    node.Data.OutlineColor.w = Mathf.Clamp01(outline.Opacity);
                }
                node.Data.CoverageMode = (float)coverage.Mode;
                node.SetRenderFunc(static (data, context) =>
                {
                    var m = data.Material;
                    bool masked = data.DrawOutline && data.OutlineMask.IsValid();
                    bool temporal = data.StableCoverage.IsValid();
                    CoreUtils.SetKeyword(m, "_SCENE_OUTLINE", data.DrawOutline && !masked && !temporal);
                    CoreUtils.SetKeyword(m, "_SCENE_OUTLINE_MASKED", masked && !temporal);
                    CoreUtils.SetKeyword(m, "_SCENE_OUTLINE_TEMPORAL", temporal);
                    if (!temporal) m.SetTexture("_SceneOutlineCoverage", null);
                    if (!masked || temporal) m.SetTexture("_SceneOutlineExcludedMask", null);
                    if (temporal)
                    {
                        m.SetTexture("_SceneOutlineCoverage", data.StableCoverage);
                        m.SetVector("_SceneOutlineJitter", data.OutlineJitter);
                    }
                    if (data.DrawOutline)
                    {
                        m.SetVector("_SceneOutlineParams", data.OutlineParams);
                        m.SetVector("_SceneOutlineColor", data.OutlineColor);
                        if (masked && !temporal) m.SetTexture("_SceneOutlineExcludedMask", data.OutlineMask);
                    }
                    m.SetTexture("_TransitionSampled", data.Sampled); m.SetTexture("_TransitionDistorted", data.Distorted);
                    m.SetTexture("_TransitionScreenMask", data.ScreenMask); m.SetTexture("_ScanTargetMask", data.TargetMask);
                    m.SetTexture("_ScanExcludedMask", data.Excluded); m.SetTexture("_XrayContribution", data.Contribution);
                    m.SetVector("_ScanOriginProgress", data.Origin); m.SetVector("_ScanGridRange", data.Range);
                    m.SetVector("_ScanCurveParams", data.Curves); m.SetVector("_ScanDebugColor", data.Accent);
                    m.SetVector("_ScanTintColor", data.Tint); m.SetVector("_ScanStyleParams", data.Style);
                    m.SetVector("_ScanGridFlash", data.GridFlash); m.SetVector("_ScanGridSettings", data.GridSettings);
                    m.SetVector("_ScanModuleFlags", data.Modules); m.SetFloat("_ScanCoverageMode", data.CoverageMode);
                    Blitter.BlitTexture(context.cmd, data.Original, new Vector4(1, 1, 0, 0), m, 0);
                });
            }
            graph.SetActiveColor(output);
        }

        public override void Dispose() { _temporal.Dispose(); if (_ownsPost) _post?.Dispose(); if (_material) CoreUtils.Destroy(_material); _material = null; _shader = null; }
    }
}
