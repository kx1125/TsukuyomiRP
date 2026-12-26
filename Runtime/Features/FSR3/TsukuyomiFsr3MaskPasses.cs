#if ENABLE_AMD && ENABLE_AMD_MODULE
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    internal struct RecordedMaskView
    {
        internal RenderObjectView View;
        internal CullingResults Culling;
        internal TextureHandle Depth;
        internal int Mask;
    }

    internal sealed class TsukuyomiFsr3FrameData : ContextItem
    {
        internal readonly List<RecordedMaskView> Contributions = new();
        internal readonly Dictionary<IRecordedMaskViewProvider, RecordedMaskView> Views = new();
        public TextureHandle ColorOpaqueOnly;
        public TextureHandle ReactiveMask;
        public TextureHandle TransparencyAndCompositionMask;

        public override void Reset()
        {
            Contributions.Clear();
            Views.Clear();
            ColorOpaqueOnly = TextureHandle.nullHandle;
            ReactiveMask = TextureHandle.nullHandle;
            TransparencyAndCompositionMask = TextureHandle.nullHandle;
        }
    }

    internal static class TsukuyomiFsr3MaskSupport
    {
        public static bool IsEnabled(UniversalCameraData cameraData, bool requireManual = false)
        {
            if (cameraData?.camera == null || cameraData.cameraType != CameraType.Game ||
                cameraData.camera.stereoEnabled || !TsukuyomiUpscalingBridge.Temporal(cameraData) ||
                TsukuyomiUpscalingBridge.Resolve(cameraData) != EnhancedFsr3Options.Id) return false;
            var api = TsukuyomiUpscalingBridge.Find(EnhancedFsr3Options.Id);
            return TsukuyomiUpscalingBridge.Options(api) is EnhancedFsr3Options options &&
                (requireManual ? options.manualMasks : options.autoReactive || options.manualMasks);
        }
    }

    internal sealed class TsukuyomiFsr3OpaqueOnlyCapturePass : ScriptableRenderPass
    {
        public TsukuyomiFsr3OpaqueOnlyCapturePass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (!TsukuyomiFsr3MaskSupport.IsEnabled(cameraData))
                return;

            UniversalResourceData resources = frameData.Get<UniversalResourceData>();
            TextureHandle source = resources.cameraColor;
            if (!source.IsValid())
                return;

            TextureDesc desc = source.GetDescriptor(renderGraph);
            desc.name = "_TsukuyomiFsr3ColorOpaqueOnly";
            desc.format = GraphicsFormat.B10G11R11_UFloatPack32;
            desc.msaaSamples = MSAASamples.None;
            desc.depthBufferBits = DepthBits.None;
            desc.clearBuffer = false;
            desc.enableRandomWrite = false;
            TextureHandle destination = renderGraph.CreateTexture(desc);
            renderGraph.AddBlitPass(source, destination, Vector2.one, Vector2.zero, passName: "Tsukuyomi FSR3 Capture Opaque Only");
            frameData.GetOrCreate<TsukuyomiFsr3FrameData>().ColorOpaqueOnly = destination;
        }
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed class TsukuyomiFsr3ManualMaskPass : ScriptableRenderPass
    {
        private static readonly List<ShaderTagId> ShaderTags = new() { new ShaderTagId("TsukuyomiFsr3Mask") };
        private IReadOnlyList<IRenderMaskViewProvider> _providers;
        private readonly Plane[] _planes = new Plane[6];

        private sealed class PassData
        {
            internal RendererListHandle List;
            internal RenderObjectState State;
        }

        public TsukuyomiFsr3ManualMaskPass() => renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing - 1;
        public void Configure(IReadOnlyList<IRenderMaskViewProvider> providers) => _providers = providers;

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (!TsukuyomiFsr3MaskSupport.IsEnabled(cameraData, requireManual: true))
                return;

            UniversalResourceData resources = frameData.Get<UniversalResourceData>();
            UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();
            UniversalLightData lightData = frameData.Get<UniversalLightData>();
            TextureHandle cameraColor = resources.cameraColor;
            if (!cameraColor.IsValid())
                return;

            TextureDesc maskDesc = cameraColor.GetDescriptor(renderGraph);
            maskDesc.name = "_TsukuyomiFsr3ReactiveMask";
            maskDesc.format = GraphicsFormat.R8_UNorm;
            maskDesc.msaaSamples = MSAASamples.None;
            maskDesc.depthBufferBits = DepthBits.None;
            maskDesc.clearBuffer = true;
            maskDesc.clearColor = Color.clear;
            maskDesc.enableRandomWrite = false;
            TextureHandle reactive = renderGraph.CreateTexture(maskDesc);
            maskDesc.name = "_TsukuyomiFsr3TransparencyAndCompositionMask";
            TextureHandle composition = renderGraph.CreateTexture(maskDesc);

            var fsr = frameData.GetOrCreate<TsukuyomiFsr3FrameData>();
            TextureHandle worldDepth = resources.activeDepthTexture;
            if (!Compatible(renderGraph, worldDepth, cameraColor)) worldDepth = default;
            var viewport = new Rect(0, 0, maskDesc.width, maskDesc.height);
            var globals = frameData.Get<UniversalGlobalShaderData>();
            var world = new RenderObjectView(cameraData.GetViewMatrix(), cameraData.GetProjectionMatrix(),
                cameraData.worldSpaceCameraPos, viewport);

            // Determine ownership before drawing. Only successful contributions exclude their
            // layers from the default view. The values below are local to the current graph.
            var views = fsr.Contributions;
            views.Clear();
            int customMask = 0;
            if (_providers != null)
            {
                foreach (var provider in _providers)
                {
                    RecordedMaskView item;
                    if (provider is IRecordedMaskViewProvider recorded)
                    {
                        if (!fsr.Views.TryGetValue(recorded, out item) ||
                            !Compatible(renderGraph, item.Depth, cameraColor)) continue;
                    }
                    else
                    {
                        // Legacy providers have no depth attachment. Preserve their original
                        // world depth behavior, but use the custom eye and planes when culling.
                        if (!provider.TryGetMaskView(cameraData, out var description)) continue;
                        var view = new RenderObjectView(description.View, description.Projection,
                            description.View.inverse.GetColumn(3), viewport);
                        if (!view.TryCull(cameraData.camera, frameData.Get<CullContextData>(), description.LayerMask,
                            description.UseOcclusionCulling, _planes, out var culled)) continue;
                        item = new RecordedMaskView { View = view, Depth = worldDepth, Culling = culled, Mask = description.LayerMask };
                    }
                    views.Add(item);
                    customMask |= item.Mask;
                }
            }

            // The first use clears the two R8 targets. Each later pass loads them and blends
            // using the material's mask pass with the corresponding read-only depth attachment.
            Draw(renderGraph, renderingData, cameraData, lightData, globals, world, renderingData.cullResults,
                ~customMask, worldDepth, reactive, composition, viewport, false);
            foreach (var item in views)
                Draw(renderGraph, renderingData, cameraData, lightData, globals, item.View, item.Culling,
                    item.Mask, item.Depth, reactive, composition, viewport, true);

            fsr.ReactiveMask = reactive;
            fsr.TransparencyAndCompositionMask = composition;
        }

        private static bool Compatible(RenderGraph graph, TextureHandle depth, TextureHandle color)
        {
            if (!depth.IsValid()) return false;
            var a = graph.GetRenderTargetInfo(depth);
            var b = graph.GetRenderTargetInfo(color);
            return a.msaaSamples == 1 && a.width == b.width && a.height == b.height && a.volumeDepth == b.volumeDepth;
        }

        private static void Draw(RenderGraph graph, UniversalRenderingData rendering, UniversalCameraData camera,
            UniversalLightData lights, UniversalGlobalShaderData globals, in RenderObjectView view,
            CullingResults culling, int mask, TextureHandle depth, TextureHandle reactive,
            TextureHandle composition, Rect viewport, bool custom)
        {
            var drawing = RenderingUtils.CreateDrawingSettings(ShaderTags, rendering, camera, lights, SortingCriteria.CommonTransparent);
            var sorting = drawing.sortingSettings;
            sorting.worldToCameraMatrix = view.View;
            sorting.cameraPosition = view.Position;
            drawing.sortingSettings = sorting;
            var filter = new FilteringSettings(RenderQueueRange.transparent, mask);
            var list = graph.CreateRendererList(new RendererListParams(culling, drawing, filter));
            using var builder = graph.AddRasterRenderPass<PassData>(
                custom ? "Tsukuyomi FSR3 View Masks" : "Tsukuyomi FSR3 Manual Masks", out var data);
            data.List = list;
            data.State = custom ? new RenderObjectState
            {
                Camera = camera, Globals = globals, View = view, RestoreViewport = viewport, Target = reactive
            } : default;
            var access = custom ? AccessFlags.ReadWrite : AccessFlags.Write;
            builder.SetRenderAttachment(reactive, 0, access);
            builder.SetRenderAttachment(composition, 1, access);
            if (depth.IsValid()) builder.SetRenderAttachmentDepth(depth, AccessFlags.Read);
            builder.UseRendererList(list);
            if (custom) builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) =>
            {
                bool change = pass.State.Camera != null;
                bool flipped = change && pass.State.Begin(context);
                context.cmd.DrawRendererList(pass.List);
                if (change) pass.State.End(context, flipped);
            });
        }
    }
}
#endif
