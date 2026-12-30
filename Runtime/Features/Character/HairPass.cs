using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    /// <summary>Both hair effects use the camera color and depth-stencil attachments.</summary>
    [Serializable]
    public abstract class HairPass : RenderObjectPass
    {
        public bool sceneView = true;

        protected HairPass()
        {
            InjectionPoint = InjectionPoint.AfterOpaque;
            CullingMask = -1;
            RenderTransparent = false;
        }

        protected override bool IsCameraSupported(in FrameContext frame)
        {
            var camera = frame.CameraData;
            return !camera.isPreviewCamera && (sceneView || !camera.isSceneViewCamera)
                && camera.cameraType != CameraType.Reflection && camera.renderType != CameraRenderType.Overlay;
        }

        protected override bool Render(RenderObjectContext ctx)
        {
            ctx.UseCameraView();
            return true;
        }

        protected static bool HasStencil(in RasterPassContext ctx)
            => GraphicsFormatUtility.IsStencilFormat(ctx.RenderGraph.GetRenderTargetInfo(ctx.Resources.ActiveDepth).format);
    }

    [Serializable, InjectionPoint(InjectionPoint.AfterOpaque)]
    public sealed class HairOverEyesPass : HairPass
    {
        public override string Name => "Hair Over Eyes";
        protected override void PopulateShaderTagIds(List<ShaderTagId> tags)
            => tags.Add(new ShaderTagId("TsukuyomiCharacterFringe"));

        public override void Build(PassPlanBuilder plan)
        {
            var overlay = plan.Add(this, RenderPassEvent.BeforeRenderingTransparents);
            plan.Requires(overlay, ObjectOutlinePass.ColorBeforeTransparents, optional: true);
        }

        protected override void RecordCameraDraw(in RasterPassContext ctx, RendererListHandle opaque,
            RendererListHandle transparent)
        {
            if (!opaque.IsValid() || !HasStencil(ctx)) return;

            // The depth prepass already wrote the eye bit. It is shared across
            // characters, so overlapping hair can also match another actor's eyes.
            ctx.Builder.UseAllGlobalTextures(true);
            var resources = ctx.FrameData.Get<UniversalResourceData>();
            if (resources.mainShadowsTexture.IsValid()) ctx.ReadTexture(resources.mainShadowsTexture);
            if (resources.additionalShadowsTexture.IsValid()) ctx.ReadTexture(resources.additionalShadowsTexture);
            base.RecordCameraDraw(ctx, opaque, default);
        }
    }

    [Serializable, InjectionPoint(InjectionPoint.AfterOpaque)]
    public sealed class HairShadowPass : HairPass
    {
        [Range(1, 6), Tooltip("Projection instances per hair submesh. One gives a hard edge.")]
        public int samples = 3;

        public override string Name => "Hair Shadow";
        protected override void PopulateShaderTagIds(List<ShaderTagId> tags)
            => tags.Add(new ShaderTagId("TsukuyomiHairShadow"));

        readonly TextureSlot depth = TextureSlot.Read("Receiver depth", BuiltinTexture.CameraDepthTexture);
        public override void CollectTextureSlots(List<TextureSlot> slots) => slots.Add(depth);
        public override bool IsActive(in FrameContext frame)
            => base.IsActive(frame) && frame.LightData.mainLightIndex >= 0;

        static readonly int HairDraw = Shader.PropertyToID("_TsukuyomiHairDraw");

        sealed class DrawData
        {
            internal RendererListHandle hair;
            internal int count;
        }

        protected override void RecordCameraDraw(in RasterPassContext ctx, RendererListHandle opaque,
            RendererListHandle transparent)
        {
            if (!opaque.IsValid() || !HasStencil(ctx)) return;
            ctx.Builder.UseAllGlobalTextures(true);
            ctx.ReadTexture(ctx.Resources.CameraDepthTexture);
            ctx.Builder.AllowGlobalStateModification(true);

            var data = ctx.GetOrCreateData<DrawData>();
            data.hair = opaque;
            // Stereo owns the multiplier. Leave it untouched for a single projection.
            data.count = SystemInfo.supportsInstancing && !ctx.CameraData.camera.stereoEnabled
                ? Mathf.Clamp(samples, 1, 6) : 1;
            ctx.SetRenderFunc(data, static (d, graph) =>
            {
                var cmd = graph.cmd;
                // DepthOnly / DepthNormalsOnly seed the receiver bit. The first
                // surviving fragment consumes it for all instances and casters.
                cmd.SetGlobalVector(HairDraw, new Vector4(0, 0, d.count, 0));
                if (d.count > 1) cmd.SetInstanceMultiplier((uint)d.count);
                try { cmd.DrawRendererList(d.hair); }
                finally
                {
                    if (d.count > 1) cmd.SetInstanceMultiplier(1);
                    cmd.SetGlobalVector(HairDraw, Vector4.zero);
                }
            });
        }
    }
}
