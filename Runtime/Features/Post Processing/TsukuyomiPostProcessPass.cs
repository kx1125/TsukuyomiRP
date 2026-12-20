using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    [Serializable]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Tsukuyomi.Rendering", "Tsukuyomi.Rendering", "PostProcessPlugin")]
    public abstract class PostProcessPassDefinition : RenderPassBase
    {
        public sealed override bool AllowMultiple => false;
        [NonSerialized] private TsukuyomiPostProcessEffect _effect;
        internal TsukuyomiPostProcessEffect Effect => _effect;
        [field: NonSerialized] internal bool Prepared { get; private set; }
        internal abstract TsukuyomiPostProcessEffect CreateEffect();

        public override void PrepareRecording(in PassCameraContext context, ref RenderingData data)
        {
            // Decide before Configure and before the shared service allocates any intermediates.
            // Do not suppress unrelated effects at the same injection point.
            bool replaced = (this is TonemappingPass && context.Native.Tonemapping != TonemappingMode.None)
                || (this is BloomPass && context.Native.Bloom);
            Prepared = !replaced && context.AllowsPostProcessing
                && TsukuyomiRenderPipelineResourcesProvider.TryGet(out var resources)
                && _effect.Configure(this, context.Volumes, resources);
        }

        public override void Deactivate(Camera camera) => Prepared = false;
        public override void Dispose() { _effect?.Dispose(); _effect = null; }
        public override void Build(PassPlanBuilder plan)
        {
            _effect = CreateEffect();
            plan.Service("post/" + InjectionPoint, () => new TsukuyomiPostProcessPass()).Add(this);
        }
    }

    internal sealed class TsukuyomiPostProcessPass : GraphFeaturePass, IRenderPassService
    {
        [Read(BuiltinTexture.ActiveColor)]
        public TextureSlot color = TextureSlot.Read("Color", BuiltinTexture.ActiveColor);

        private TsukuyomiPostProcessEffect[] _effects = System.Array.Empty<TsukuyomiPostProcessEffect>();
        private readonly List<PostProcessPassDefinition> _definitions = new();

        private readonly List<TsukuyomiPostProcessEffect> _activeEffects = new();
        // Recording scratch only. Every value is copied to a native node before another camera records.
        private TextureHandle[] _effectOutputs;

        internal void Add(PostProcessPassDefinition definition) => _definitions.Add(definition);
        public override void Build(PassPlanBuilder plan)
        {
            _effects = new TsukuyomiPostProcessEffect[_definitions.Count];
            for (int i = 0; i < _effects.Length; i++) _effects[i] = _definitions[i].Effect;
            _effectOutputs = new TextureHandle[_effects.Length];
            // Resolve the final scene color after other Tsukuyomi passes at this injection point.
            var composite = plan.Add(this, PassPlanBuilder.EventFor(_definitions[0].InjectionPoint), () => Prepared);
            composite.Order = int.MaxValue;
        }
        private Material _uberMaterial;
        private Material _packageFallback;
        private const string PackageShader = "Hidden/Tsukuyomi/Post Processing/UberPost";
        private Material _template, _composite;
        private Shader _shader;
        private bool _supportsOrderedComposite, _packageKernels, _supportsBloom;

        [Flags]
        private enum Missing { Uber = 1, Bloom = 2, Diffusion = 4, Ordered = 8 }
        private Missing _reported;

        private void WarnOnce(Missing issue, string message)
        {
            if ((_reported & issue) != 0) return;
            _reported |= issue;
            Debug.LogWarning(message, _shader);
        }

        public override void CollectTextureSlots(System.Collections.Generic.List<TextureSlot> slots)
        {
            slots.Add(color);
        }

        public override string Name => "Tsukuyomi Post Processing";

        internal bool Prepared { get; private set; }
        public override void PrepareRecording(in PassCameraContext context, ref RenderingData data)
            => Prepared = Configure();
        public override void Deactivate(Camera camera) => Prepared = false;
        private bool Configure()
        {
            _activeEffects.Clear();
            _composite = null;
            if (!TsukuyomiRenderPipelineResourcesProvider.TryGet(out var resources))
                return false;

            bool legacyOrder = true;
            int previous = 0;
            for (int i = 0; i < _effects.Length; i++)
            {
                if (!_definitions[i].Prepared) continue;
                if (_activeEffects.Count == 0 && !ResolveUberMaterial(resources)) return false;

                var effect = _effects[i];
                if (effect is TsukuyomiCustomBloomEffect bloom)
                {
                    if (!bloom.SelectLevels(_packageKernels)) continue;
                    if (!_supportsBloom)
                    {
                        WarnOnce(Missing.Bloom, "Tsukuyomi: skipping Bloom. Check Uber passes 1 through 7.");
                        continue;
                    }
                }
                if (effect is TsukuyomiDiffusionEffect diffusion)
                {
                    // Older custom shaders can use the package prefilter with their own blur kernels.
                    if (!diffusion.ResolvePasses(_uberMaterial) ||
                        (!diffusion.ResolvePrefilter(_uberMaterial) && !diffusion.ResolvePrefilter(GetPackageUberMaterial())))
                    {
                        WarnOnce(Missing.Diffusion, "Tsukuyomi: skipping Diffusion. Check Uber prefilter, downsample and upsample passes.");
                        continue;
                    }
                }

                legacyOrder &= previous < (int)effect.Kind;
                previous = (int)effect.Kind;
                _activeEffects.Add(effect);
            }

            if (_activeEffects.Count == 0) return false;
            // Check the filtered order before recording any auxiliary textures.
            _composite = _supportsOrderedComposite || legacyOrder ? _uberMaterial : GetPackageUberMaterial();
            if (_composite != null) return true;
            WarnOnce(Missing.Ordered, "Tsukuyomi: this Profile requires the ordered UberPost shader. Keeping camera color.");
            return false;
        }

        public override bool IsActive(in FrameContext frame)
        {
            return base.IsActive(frame)
                && _composite != null
                && _activeEffects.Count > 0;
        }

        public override void Dispose()
        {
            CoreUtils.Destroy(_uberMaterial);
            CoreUtils.Destroy(_packageFallback);
            _uberMaterial = null;
            _packageFallback = null;
            _composite = _template = null;
            _shader = null;
            _reported = 0;
            _activeEffects.Clear();
        }

        private sealed class RenderData
        {
            public TextureHandle Source;
            public TextureHandle Destination;
            public readonly TsukuyomiPostProcessPlan Plan = new();
            public Material UberMaterial;
        }

        public override void RecordGraph(in FeatureGraphContext context)
        {
            if (_composite == null || context.CameraData.isPreviewCamera || _activeEffects.Count == 0)
                return;

            TextureHandle source = context.GetTexture(color);
            if (!context.CanSample(source))
                return;

            var desc = TextureDescriptors.ColorLike(context.RenderGraph.GetTextureDesc(source), "_TsukuyomiPostProcessColor");
            TextureHandle destination = context.RenderGraph.CreateTexture(desc);
            if (!destination.IsValid())
                return;

            for (int i = 0; i < _activeEffects.Count; i++)
                _effectOutputs[i] = _activeEffects[i].RecordGraph(context, source, _uberMaterial);

            using (var node = context.AddUnsafe<RenderData>(Name))
            {
                var passData = node.Data;
                node.Builder.UseTexture(source, AccessFlags.Read);
                node.Builder.UseTexture(destination, AccessFlags.WriteAll);
                node.Builder.AllowGlobalStateModification(true);

                TsukuyomiPostProcessPlan plan = passData.Plan;
                plan.Clear();
                for (int i = 0; i < _activeEffects.Count; i++)
                {
                    node.ReadTexture(_effectOutputs[i]);
                    var buildContext = new TsukuyomiPostProcessBuildContext(context.RenderGraph, node.Builder,
                        context.CameraData, source, destination, _uberMaterial, plan, _effectOutputs[i]);
                    _activeEffects[i].Record(buildContext);
                    _effectOutputs[i] = TextureHandle.nullHandle;
                }

                passData.UberMaterial = _composite;

                passData.Source = source;
                passData.Destination = destination;

                node.SetRenderFunc(static (state, graphContext) =>
                {
                    state.Plan.SetupUberMaterial(graphContext, state.UberMaterial);

                    graphContext.cmd.SetRenderTarget(state.Destination, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
                    RTHandle dest = state.Destination;
                    if (dest.useScaling)
                    {
                        var size = dest.GetScaledSize(dest.rtHandleProperties.currentViewportSize);
                        graphContext.cmd.SetViewport(new Rect(0, 0, size.x, size.y));
                    }
                    Blitter.BlitTexture(graphContext.cmd, state.Source,
                        TsukuyomiPostProcessEffect.SourceScale(state.Source), state.UberMaterial, 0);
                });
            }

            PassRecorder.SwapActiveColor(context.Resources, destination);
        }

        private bool ResolveUberMaterial(TsukuyomiRenderPipelineResources resources)
        {
            var template = resources.PostProcessUberMaterial;
            var shader = template != null ? template.shader : resources.PostProcessUberShader;
            if (!ReferenceEquals(template, _template) || !ReferenceEquals(shader, _shader))
            {
                CoreUtils.Destroy(_uberMaterial);
                _uberMaterial = null;
                _template = template;
                _shader = shader;
                _reported = 0;
            }
            if (_uberMaterial != null) return true;
            if (!shader || !shader.isSupported || shader.passCount == 0 || shader.name == "Hidden/InternalErrorShader")
            {
                WarnOnce(Missing.Uber, "Tsukuyomi: missing or unsupported post-processing Uber material or shader. Keeping camera color.");
                return false;
            }

            _uberMaterial = template != null
                ? new Material(template) { hideFlags = HideFlags.HideAndDontSave }
                : CoreUtils.CreateEngineMaterial(shader);
            _supportsOrderedComposite = _uberMaterial.HasProperty(TsukuyomiPostProcessPlan.OrderId);
            _packageKernels = shader.name == PackageShader;
            _supportsBloom = _packageKernels || TsukuyomiCustomBloomEffect.HasBloomPasses(_uberMaterial);
            return true;
        }

        private Material GetPackageUberMaterial()
        {
            if (_packageFallback == null)
            {
                var shader = Shader.Find(PackageShader);
                if (shader != null && shader.isSupported)
                    _packageFallback = CoreUtils.CreateEngineMaterial(shader);
            }
            return _packageFallback;
        }
    }
}
