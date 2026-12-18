using UnityEngine.Rendering.RenderGraphModule;

namespace UnityEngine.Rendering.Universal
{
    // Compiled by the existing URP asmref. Keep 17.7 internal access on this side of the boundary.
    internal static class TsukuyomiCameraBridge
    {
        // Use the per-camera resolution of Auto and actual temporal eligibility, never the asset's first choice.
        internal static int TemporalPath(UniversalCameraData camera)
            => System.HashCode.Combine((int)camera.imageScalingMode,
                camera.imageScalingMode == ImageScalingMode.Upscaling ? camera.resolvedUpscalerHash : 0,
                camera.IsTemporalAAEnabled(), camera.IsSTPEnabled());

        internal static Matrix4x4 ShadowInvVP(TextureUVOrigin origin, UniversalCameraData camera)
            => RenderingUtils.ComputeInverseViewProjectionMatrix(origin, camera);

        internal static Matrix4x4 ContactVP(TextureUVOrigin origin, UniversalCameraData camera)
        {
            var view = camera.GetViewMatrix();
            view.m03 = view.m13 = view.m23 = 0;
            return camera.GetGPUProjectionMatrix(origin == TextureUVOrigin.BottomLeft) * view;
        }

        internal static int InverseVPId => ShaderPropertyId.inverseViewAndProjectionMatrix;

        internal static bool HistoryReset(UniversalCameraData data)
            => data.resetHistory || (data.camera.TryGetComponent<UniversalAdditionalCameraData>(out var extra)
                && extra.resetHistory);

        private sealed class RestoreData
        {
            internal UniversalCameraData Camera;
            internal UniversalGlobalShaderData Globals;
            internal TextureHandle Target;
        }

        internal static void Restore(RenderGraph graph, ContextContainer frame, TextureHandle target)
        {
            using var builder = graph.AddRasterRenderPass<RestoreData>("Tsukuyomi Restore Camera", out var data);
            data.Camera = frame.Get<UniversalCameraData>();
            data.Globals = frame.Get<UniversalGlobalShaderData>();
            data.Target = target;
            builder.AllowGlobalStateModification(true);
            builder.AllowPassCulling(false);
            builder.SetRenderFunc(static (RestoreData pass, RasterGraphContext context) =>
            {
                // UV origin is metadata. The target may be a backbuffer and must never be sampled here.
                bool flipped = SystemInfo.graphicsUVStartsAtTop && RenderingUtils.IsHandleYFlipped(context, in pass.Target);
                ScriptableRenderer.SetupCameraProperties(context, pass.Camera, flipped);
                // URP finalizes this uploader in OnEndRenderGraphFrame. The interface overload resets 3D as well.
                var uploader = (GlobalShaderVariablesUploader)pass.Globals.Get();
                uploader.PushDefaultToGlobal(context.cmd, GlobalShaderVariablesGroup.Base);
            });
        }
    }
}
