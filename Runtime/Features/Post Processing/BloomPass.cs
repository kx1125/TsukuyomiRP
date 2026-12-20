using System;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering;
using UnityEngine;

namespace Tsukuyomi.Rendering
{
    [Serializable, InjectionPoint(InjectionPoint.BeforePostProcess)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Tsukuyomi.Rendering", "Tsukuyomi.Rendering", "BloomPlugin")]
    public sealed class BloomPass : PostProcessPassDefinition
    {
        public BloomPass() => InjectionPoint = InjectionPoint.BeforePostProcess;
        public override string Name => "Bloom";

        [Min(0.0f)]
        public float CustomBloomThreshold = 0.7f;

        [Min(0.0f)]
        public float CustomBloomIntensity = 0.75f;

        [Range(0.0f, 1.0f)]
        public float CustomBloomLumRangeScale = 0.2f;

        [Range(0.0f, 5.0f)]
        public float CustomBloomPreFilterScale = 2.5f;

        public Vector4 CustomBloomBlurCompositeWeight = new(0.3f, 0.3f, 0.26f, 0.15f);

        public Color CustomBloomTint = new(1.0f, 1.0f, 1.0f, 0.0f);

        internal override TsukuyomiPostProcessEffect CreateEffect() => new TsukuyomiCustomBloomEffect();
    }

    internal sealed class TsukuyomiCustomBloomEffect : TsukuyomiPostProcessEffect
    {
        private const int Iterations = 3;
        private const int PrefilterPass = 1;
        private const int DownsamplePass = 2;
        private const int PreBlurPass = 3;
        private const int FirstMipBlurPass = 4;
        private const int CombinePass = 7;
        private static readonly string[] PassNames =
        {
            "Custom Bloom Prefilter", "Custom Bloom Downsample", "Custom Bloom Pre Blur",
            "Custom Bloom Mip Blur 0", "Custom Bloom Mip Blur 1", "Custom Bloom Mip Blur 2", "Custom Bloom Combine"
        };

        internal static bool HasBloomPasses(Material material)
        {
            if (material.passCount <= CombinePass) return false;
            // Legacy shaders may expose only indices. If they advertise our names, require the full layout.
            int named = 0;
            for (int i = 0; i < PassNames.Length; i++)
            {
                int index = material.FindPass(PassNames[i]);
                if (index < 0) continue;
                if (index != i + PrefilterPass) return false;
                ++named;
            }
            return named == 0 || named == PassNames.Length;
        }

        private const string BloomKeyword = "_TSUKUYOMI_CUSTOM_BLOOM";

        private static readonly int BlitTextureId = Shader.PropertyToID("_BlitTexture");
        private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
        private static readonly int BloomParamsId = Shader.PropertyToID("_TsukuyomiBloomParams");
        private static readonly int BloomColorTintId = Shader.PropertyToID("_TsukuyomiBloomColorTint");
        private static readonly int BloomBlurScalerId = Shader.PropertyToID("_TsukuyomiBloomBlurScaler");
        private static readonly int BloomBlurCompositeWeightId = Shader.PropertyToID("_TsukuyomiBloomBlurCompositeWeight");
        private static readonly int BloomTextureId = Shader.PropertyToID("_TsukuyomiBloomTexture");
        private static readonly int[] BloomMipDownIds =
        {
            Shader.PropertyToID("_TsukuyomiBloomMipDown0"),
            Shader.PropertyToID("_TsukuyomiBloomMipDown1"),
            Shader.PropertyToID("_TsukuyomiBloomMipDown2")
        };

        private readonly ProfilingSampler _sampler = new("Custom Bloom");
        private TsukuyomiCustomBloomResolvedSettings _settings;

        public override string Name => "Custom Bloom";

        public override PostBlendKind Kind => PostBlendKind.Bloom;

        public override bool Configure(
            PostProcessPassDefinition profile,
            VolumeStack volumeStack,
            TsukuyomiRenderPipelineResources resources)
        {
            TsukuyomiCustomBloomVolume volume = volumeStack?.GetComponent<TsukuyomiCustomBloomVolume>();
            _settings = TsukuyomiCustomBloomResolvedSettings.From((BloomPass)profile, volume);
            return _settings.IsActive;
        }

        // Only the package kernels guarantee that zero weights have no other side effects.
        private int _levels;
        private bool _prune;

        internal bool SelectLevels(bool packageKernels)
        {
            _prune = packageKernels;
            var w = _settings.BlurCompositeWeight;
            _levels = !_prune || w.w > 0f ? Iterations : w.z > 0f ? 2 : w.y > 0f ? 1 : 0;
            return _levels > 0 || w.x > 0f;
        }

        internal static void ResetKeyword(Material material)
        {
            material.DisableKeyword(BloomKeyword);
        }

        // One instance per pending graph pass; mip arrays are allocated once.
        private sealed class RenderData
        {
            public TextureHandle Source, Prefilter, PrefilterBlur;
            public int Levels;
            public Material Material;
            public TsukuyomiCustomBloomResolvedSettings Settings;
            public readonly TextureHandle[] MipUp = new TextureHandle[Iterations];
            public readonly TextureHandle[] MipDown = new TextureHandle[Iterations];

            private void Draw(UnsafeGraphContext context, MaterialPropertyBlock properties,
                TextureHandle source, TextureHandle destination, int shaderPass)
            {
                properties.SetTexture(BlitTextureId, source);
                context.cmd.SetRenderTarget(destination, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
                context.cmd.DrawProcedural(Matrix4x4.identity, Material, shaderPass, MeshTopology.Triangles, 3, 1, properties);
            }

            public void Execute(UnsafeGraphContext graphContext)
            {
                var properties = graphContext.renderGraphPool.GetTempMaterialPropertyBlock();
                var horizontal = new Vector4(1f, 0f, 0f, 0f);
                var vertical = new Vector4(0f, 1f, 0f, 0f);
                properties.SetVector(BlitScaleBiasId, SourceScale(Source));
                properties.SetVector(BloomParamsId, Settings.Params);
                properties.SetVector(BloomBlurCompositeWeightId, Settings.BlurCompositeWeight);
                properties.SetColor(BloomColorTintId, Settings.Tint);
                Draw(graphContext, properties, Source, Prefilter, PrefilterPass);
                properties.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));

                properties.SetVector(BloomBlurScalerId, horizontal);
                Draw(graphContext, properties, Prefilter, PrefilterBlur, PreBlurPass);
                properties.SetVector(BloomBlurScalerId, vertical);
                Draw(graphContext, properties, PrefilterBlur, Prefilter, PreBlurPass);

                TextureHandle last = Prefilter;
                for (int level = 0; level < Levels; level++)
                {
                    Draw(graphContext, properties, last, MipDown[level], DownsamplePass);
                    last = MipDown[level];
                }

                for (int level = 0; level < Levels; level++)
                {
                    if (!MipUp[level].IsValid()) continue;
                    int passIndex = FirstMipBlurPass + level;
                    properties.SetVector(BloomBlurScalerId, horizontal);
                    Draw(graphContext, properties, MipDown[level], MipUp[level], passIndex);
                    properties.SetVector(BloomBlurScalerId, vertical);
                    Draw(graphContext, properties, MipUp[level], MipDown[level], passIndex);
                }

                for (int level = 0; level < Iterations; level++)
                    // Combine samples every slot. Never bind an absent mip or reuse the last camera's handle.
                    properties.SetTexture(BloomMipDownIds[level], level < Levels ? MipDown[level] : Prefilter);

                Draw(graphContext, properties, Prefilter, PrefilterBlur, CombinePass);
            }
        }

        private sealed class UberData : TsukuyomiPostProcessData
        {
            public TextureHandle Output;
            public TsukuyomiCustomBloomResolvedSettings Settings;
            public override void SetupUber(UnsafeGraphContext graphContext, Material material)
            {
                graphContext.cmd.SetGlobalTexture(BloomTextureId, Output);
                material.SetVector(BloomParamsId, Settings.Params);
                material.EnableKeyword(BloomKeyword);
            }
        }

        private static readonly string[] MipUpNames =
            { "_TsukuyomiBloomMipUp0", "_TsukuyomiBloomMipUp1", "_TsukuyomiBloomMipUp2" };
        private static readonly string[] MipDownNames =
            { "_TsukuyomiBloomMipDown0", "_TsukuyomiBloomMipDown1", "_TsukuyomiBloomMipDown2" };

        public override void Record(in TsukuyomiPostProcessBuildContext context)
        {
            if (!context.EffectOutput.IsValid()) return;
            var data = context.GetOrCreateData<UberData>();
            data.Output = context.EffectOutput;
            data.Settings = _settings;
            context.AddUberSetup(Kind, data);
        }

        public override TextureHandle RecordGraph(in FeatureGraphContext graph, TextureHandle source, Material material)
        {
            if (!source.IsValid() || material == null) return TextureHandle.nullHandle;
            using var node = graph.AddUnsafe<RenderData>(Name, _sampler);
            var data = node.Data;
            node.ReadTexture(source);
            var desc = TextureDescriptors.ColorLike(graph.RenderGraph.GetTextureDesc(source), "_TsukuyomiBloomPrefilter");
            var size = ViewportSize(desc);
            desc.sizeMode = TextureSizeMode.Explicit;
            desc.width = Mathf.Max(1, size.x / 4);
            desc.height = Mathf.Max(1, size.y / 4);
            desc.filterMode = FilterMode.Bilinear;
            desc.wrapMode = TextureWrapMode.Clamp;

            var prefilter = node.Builder.CreateTransientTexture(desc);
            desc.name = "_TsukuyomiBloomPrefilterBlur";
            var prefilterBlur = node.Resources.CreateTexture(desc, AccessFlags.WriteAll);
            data.Levels = _levels;
            for (int level = 0; level < Iterations; level++)
            {
                data.MipUp[level] = data.MipDown[level] = TextureHandle.nullHandle;
                if (level >= _levels) continue;

                // Downsample all the way to the last contributing mip before blurring any mip.
                desc.width = Mathf.Max(1, desc.width / 2);
                desc.height = Mathf.Max(1, desc.height / 2);
                desc.name = MipDownNames[level];
                data.MipDown[level] = node.Builder.CreateTransientTexture(desc);
                if (_prune && _settings.BlurCompositeWeight[level + 1] == 0f) continue;
                desc.name = MipUpNames[level];
                data.MipUp[level] = node.Builder.CreateTransientTexture(desc);
            }

            data.Source = source;
            data.Material = material;
            data.Settings = _settings;
            data.Prefilter = prefilter;
            data.PrefilterBlur = prefilterBlur;
            node.SetRenderFunc(static (state, context) => state.Execute(context));
            return prefilterBlur;
        }
    }
}
