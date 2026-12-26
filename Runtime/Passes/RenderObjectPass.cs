using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    [System.Serializable, Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public abstract class RenderObjectPass : RasterPass
    {
        private readonly Plane[] _planes = new Plane[6];
        [System.NonSerialized] private bool _warnedDepth;

        private readonly List<ShaderTagId> _shaderTagIds = new();
        [System.NonSerialized]
        private RenderObjectContext _renderObjectContext;

        [Tooltip("Layers rendered by this pass.")]
        public LayerMask CullingMask = 1 << 6;

        public bool RenderOpaque = true;
        public bool RenderTransparent = true;
        public bool UseOcclusionCulling = true;

        protected virtual string DepthTextureName => $"_{GetType().Name}Depth";

        public override bool IsActive(in FrameContext frame)
        {
            return base.IsActive(frame)
                && CullingMask.value != 0
                && (RenderOpaque || RenderTransparent)
                && frame.CameraData != null
                && frame.CameraData.camera
                && IsCameraSupported(frame);
        }

        public sealed override void Record(in RasterPassContext context)
        {
            TextureHandle activeColor = context.Resources.ActiveColor;
            Camera camera = context.CameraData.camera;
            if (!activeColor.IsValid() || !camera)
            {
                return;
            }

            ValidateSettings();
            EnsureShaderTags();

            RenderTextureDescriptor cameraDescriptor = context.CameraData.cameraTargetDescriptor;
            var target = context.RenderGraph.GetRenderTargetInfo(activeColor);
            bool backBuffer = context.Resources.IsActiveTargetBackBuffer;
            Rect viewport = backBuffer ? TsukuyomiCameraBridge.PixelRect(context.CameraData)
                : new Rect(0, 0, target.width, target.height);
            _renderObjectContext ??= new RenderObjectContext();
            _renderObjectContext.Reset(context.CameraData, viewport);
            if (!Render(_renderObjectContext) || !_renderObjectContext.HasView)
                return;

            var view = _renderObjectContext.DrawView;
            UniversalRenderingData renderingData = context.FrameData.Get<UniversalRenderingData>();
            bool usesCameraView = _renderObjectContext.UsesCameraView;
            CullingResults cullingResults = renderingData.cullResults;
            TextureHandle depthTexture = context.Resources.ActiveDepth;
            if (usesCameraView)
            {
                if (!depthTexture.IsValid()) return;
            }
            else
            {
                if (!view.IsValid) return;
                var viewCamera = context.ResourceHub?.GetObjectCullCamera(this);
                if (!view.TryCull(camera, context.FrameData.Get<CullContextData>(), CullingMask.value,
                    UseOcclusionCulling, _planes, out cullingResults, viewCamera)) return;
                if (!TryDepthDesc(cameraDescriptor, target, out TextureDesc depthDesc))
                {
                    if (!_warnedDepth) Debug.LogWarning($"Tsukuyomi: {Name} has no compatible private depth format. Skipping view.");
                    _warnedDepth = true;
                    return;
                }
                depthTexture = context.RenderGraph.CreateTexture(depthDesc);
            }

            RendererListHandle opaqueRendererList = default;
            RendererListHandle transparentRendererList = default;
            if (RenderOpaque)
            {
                opaqueRendererList = CreateRendererList(
                    context,
                    renderingData,
                    cullingResults,
                    view.View,
                    view.Position,
                    RenderQueueRange.opaque,
                    SortingCriteria.CommonOpaque);
            }

            if (RenderTransparent)
            {
                transparentRendererList = CreateRendererList(
                    context,
                    renderingData,
                    cullingResults,
                    view.View,
                    view.Position,
                    RenderQueueRange.transparent,
                    SortingCriteria.CommonTransparent);
            }

            context.Builder.SetRenderAttachment(activeColor, 0, AccessFlags.ReadWrite);
            context.Builder.SetRenderAttachmentDepth(depthTexture, usesCameraView ? AccessFlags.ReadWrite : AccessFlags.Write);
            if (RenderOpaque)
                context.Builder.UseRendererList(opaqueRendererList);
            if (RenderTransparent)
                context.Builder.UseRendererList(transparentRendererList);

            if (usesCameraView)
            {
                RecordCameraDraw(context, opaqueRendererList, transparentRendererList);
                return;
            }

            context.Builder.UseAllGlobalTextures(true);
            UniversalResourceData resourceData = context.FrameData.Get<UniversalResourceData>();
            if (resourceData.mainShadowsTexture.IsValid())
                context.Builder.UseTexture(resourceData.mainShadowsTexture, AccessFlags.Read);
            if (resourceData.additionalShadowsTexture.IsValid())
                context.Builder.UseTexture(resourceData.additionalShadowsTexture, AccessFlags.Read);

            context.Builder.AllowGlobalStateModification(true);
            context.Builder.AllowPassCulling(false);

            var data = context.GetOrCreateData<DrawData>();
            data.Opaque = opaqueRendererList;
            data.Transparent = transparentRendererList;
            data.State = new RenderObjectState
            {
                View = view, RestoreViewport = viewport, Target = activeColor,
                Camera = context.CameraData, Globals = context.FrameData.Get<UniversalGlobalShaderData>()
            };
            context.SetRenderFunc(data, static (draw, graph) =>
            {
                bool flipped = draw.State.Begin(graph);
                DrawRendererLists(graph, draw.Opaque, draw.Transparent);
                draw.State.End(graph, flipped);
            });

            if (RenderTransparent && this is IRecordedMaskViewProvider provider)
                provider.Publish(context.FrameData, view, cullingResults, depthTexture, CullingMask.value);
        }

        private sealed class DrawData
        {
            internal RenderObjectState State;
            internal RendererListHandle Opaque, Transparent;
        }

        protected abstract bool Render(RenderObjectContext ctx);

        protected virtual void RecordCameraDraw(in RasterPassContext context, RendererListHandle opaque, RendererListHandle transparent)
        {
            var data = context.GetOrCreateData<DrawData>();
            data.State = default;
            data.Opaque = opaque;
            data.Transparent = transparent;
            context.SetRenderFunc(data, static (draw, graph) => DrawRendererLists(graph, draw.Opaque, draw.Transparent));
        }

        protected static void DrawRendererLists(RasterGraphContext context, RendererListHandle opaque, RendererListHandle transparent)
        {
            if (opaque.IsValid())
                context.cmd.DrawRendererList(opaque);
            if (transparent.IsValid())
                context.cmd.DrawRendererList(transparent);
        }

        protected virtual bool IsCameraSupported(in FrameContext frame) => true;

        protected virtual void PopulateShaderTagIds(List<ShaderTagId> shaderTagIds)
        {
            shaderTagIds.Add(new ShaderTagId("UniversalForward"));
            shaderTagIds.Add(new ShaderTagId("UniversalForwardOnly"));
            shaderTagIds.Add(new ShaderTagId("SRPDefaultUnlit"));
        }

        private RendererListHandle CreateRendererList(
            in RasterPassContext context,
            UniversalRenderingData renderingData,
            CullingResults cullingResults,
            Matrix4x4 viewMatrix,
            Vector3 cameraPosition,
            RenderQueueRange renderQueueRange,
            SortingCriteria sortingCriteria)
        {
            DrawingSettings drawingSettings = RenderingUtils.CreateDrawingSettings(
                _shaderTagIds,
                renderingData,
                context.CameraData,
                context.LightData,
                sortingCriteria);

            SortingSettings sortingSettings = drawingSettings.sortingSettings;
            sortingSettings.criteria = sortingCriteria;
            sortingSettings.worldToCameraMatrix = viewMatrix;
            sortingSettings.cameraPosition = cameraPosition;
            drawingSettings.sortingSettings = sortingSettings;

            FilteringSettings filteringSettings = new(renderQueueRange, CullingMask.value);
            return context.RenderGraph.CreateRendererList(
                new RendererListParams(cullingResults, drawingSettings, filteringSettings));
        }

        private void EnsureShaderTags()
        {
            if (_shaderTagIds.Count != 0)
                return;

            PopulateShaderTagIds(_shaderTagIds);
        }

        private static readonly GraphicsFormat[] DepthFormats =
        {
            GraphicsFormat.D24_UNorm_S8_UInt, GraphicsFormat.D32_SFloat_S8_UInt,
            GraphicsFormat.D32_SFloat, GraphicsFormat.D16_UNorm
        };

        private bool TryDepthDesc(RenderTextureDescriptor descriptor, RenderTargetInfo target, out TextureDesc depth)
        {
            descriptor.width = target.width;
            descriptor.height = target.height;
            descriptor.volumeDepth = target.volumeDepth;
            descriptor.msaaSamples = Mathf.Max(1, target.msaaSamples);
            descriptor.graphicsFormat = GraphicsFormat.None;
            descriptor.memoryless = RenderTextureMemoryless.None;
            descriptor.useMipMap = descriptor.autoGenerateMips = descriptor.enableRandomWrite = false;
            descriptor.bindMS = false;
            foreach (var format in DepthFormats)
            {
                if (!SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Render)) continue;
                descriptor.depthStencilFormat = format;
                if (descriptor.msaaSamples > 1 &&
                    SystemInfo.GetRenderTextureSupportedMSAASampleCount(descriptor) != descriptor.msaaSamples)
                    continue;

                // A fresh attachment per view. Clear via the graph load action, never clear active color.
                depth = new TextureDesc(descriptor)
                {
                    name = DepthTextureName, filterMode = FilterMode.Point,
                    clearBuffer = true, clearColor = Color.clear
                };
                return true;
            }
            depth = default;
            return false;
        }
    }
}
