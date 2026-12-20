using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    internal abstract class TsukuyomiPostProcessEffect
    {
        public abstract string Name { get; }

        public abstract bool Configure(
            PostProcessPassDefinition profile,
            VolumeStack volumeStack,
            TsukuyomiRenderPipelineResources resources);

        // Called before the Uber builder is opened. Returned resources are copied into its pooled snapshot.
        public virtual TextureHandle RecordGraph(in FeatureGraphContext graph, TextureHandle source, Material material)
            => TextureHandle.nullHandle;

        public abstract void Record(in TsukuyomiPostProcessBuildContext context);

        public abstract PostBlendKind Kind { get; }

        protected static Vector2Int ViewportSize(in TextureDesc desc)
        {
            var viewport = RTHandles.rtHandleProperties.currentViewportSize;
            return desc.sizeMode switch
            {
                TextureSizeMode.Scale => Vector2Int.RoundToInt(Vector2.Scale(viewport, desc.scale)),
                TextureSizeMode.Functor => desc.func(viewport),
                _ => new Vector2Int(desc.width, desc.height)
            };
        }

        internal static Vector4 SourceScale(RTHandle input)
        {
            var scale = input.useScaling ? input.rtHandleProperties.rtHandleScale : Vector4.one;
            return new Vector4(scale.x, scale.y, 0f, 0f);
        }

        public virtual void Dispose()
        {
        }
    }

    // The stack already contains the weighted value. Only unoverridden fields use the Profile.
    internal static class PostParameters
    {
        internal static T Value<T>(VolumeParameter<T> field, T fallback)
            => field?.overrideState == true ? field.value : fallback;

        internal static float Range(VolumeParameter<float> field, float fallback, float min, float max, float invalid)
        {
            float value = Value(field, fallback);
            return float.IsFinite(value) ? Mathf.Clamp(value, min, max) : invalid;
        }
    }

    // Values are shared with the Uber shader.
    internal enum PostBlendKind
    {
        Bloom = 1,
        Diffusion = 2,
        Tonemapping = 3
    }

    internal abstract class TsukuyomiPostProcessData
    {
        public abstract void SetupUber(UnsafeGraphContext context, Material material);
    }

    internal sealed class TsukuyomiPostProcessPlan
    {
        internal static readonly int OrderId = Shader.PropertyToID("_TsukuyomiPostOrder");

        private readonly TsukuyomiPassData _effectData = new();
        private readonly List<TsukuyomiPostProcessData> _steps = new();
        private Vector4 _order;

        public T GetOrCreateData<T>() where T : class, new()
        {
            return _effectData.GetOrCreateData<T>();
        }

        public void Clear()
        {
            _steps.Clear();
            _order = Vector4.zero;
        }

        public void AddUberSetup(PostBlendKind kind, TsukuyomiPostProcessData data)
        {
            _order[_steps.Count] = (int)kind;
            _steps.Add(data);
        }

        public void SetupUberMaterial(UnsafeGraphContext context, Material material)
        {
            // A cloned material may have a keyword enabled even when its node is absent.
            TsukuyomiCustomBloomEffect.ResetKeyword(material);
            TsukuyomiDiffusionEffect.ResetKeyword(material);
            TsukuyomiTonemappingEffect.ResetKeywords(material);
            material.SetVector(OrderId, _order);
            for (int i = 0; i < _steps.Count; i++)
                _steps[i].SetupUber(context, material);
        }
    }

    internal readonly ref struct TsukuyomiPostProcessBuildContext
    {
        private readonly TsukuyomiPostProcessPlan _plan;

        public readonly RenderGraph RenderGraph;
        public readonly IUnsafeRenderGraphBuilder Builder;
        public readonly UniversalCameraData CameraData;
        public readonly TextureHandle SourceColor;
        public readonly TextureHandle DestinationColor;
        public readonly Material UberMaterial;
        public readonly TextureHandle EffectOutput;

        public PassResourceBuilder GraphResources => new(RenderGraph, Builder);

        public TsukuyomiPostProcessBuildContext(
            RenderGraph renderGraph,
            IUnsafeRenderGraphBuilder builder,
            UniversalCameraData cameraData,
            TextureHandle sourceColor,
            TextureHandle destinationColor,
            Material uberMaterial,
            TsukuyomiPostProcessPlan plan,
            TextureHandle effectOutput)
        {
            RenderGraph = renderGraph;
            Builder = builder;
            CameraData = cameraData;
            SourceColor = sourceColor;
            DestinationColor = destinationColor;
            UberMaterial = uberMaterial;
            _plan = plan;
            EffectOutput = effectOutput;
        }

        public T GetOrCreateData<T>() where T : class, new() => _plan.GetOrCreateData<T>();

        public TextureHandle CreateTexture(TextureDesc desc)
        {
            return RenderGraph.CreateTexture(desc);
        }

        public TextureHandle CreateTexture(TextureDesc desc, AccessFlags access)
        {
            return GraphResources.CreateTexture(desc, access);
        }

        public TextureDesc CreateColorDesc(int width, int height, string name, bool clearBuffer = false)
        {
            RenderTextureDescriptor cameraDescriptor = CameraData.cameraTargetDescriptor;
            GraphicsFormat colorFormat = cameraDescriptor.graphicsFormat == GraphicsFormat.None
                ? GraphicsFormat.R16G16B16A16_SFloat
                : cameraDescriptor.graphicsFormat;

            return TextureDescriptors.Color2D(Mathf.Max(1, width), Mathf.Max(1, height),
                colorFormat, name, FilterMode.Bilinear, clearBuffer: clearBuffer);
        }

        public void UseTexture(TextureHandle handle, AccessFlags access)
        {
            GraphResources.UseTexture(handle, access);
        }

        public void AddUberSetup(PostBlendKind kind, TsukuyomiPostProcessData data)
        {
            _plan.AddUberSetup(kind, data);
        }
    }
}
