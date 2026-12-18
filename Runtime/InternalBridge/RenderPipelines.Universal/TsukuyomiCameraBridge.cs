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

        // Called after shadow setup and before prepasses. Main-view screen effects have no valid
        // producer yet. Keep the world-space main shadow, lightmaps, APV and environment probes.
        internal static void SetMirrorLighting(RasterCommandBuffer cmd, UniversalCameraData camera,
            UniversalLightData lights, RenderingMode mode, bool mirror)
        {
            bool clustered = mode is RenderingMode.ForwardPlus or RenderingMode.DeferredPlus;
            bool additional = (camera.renderer.stripAdditionalLightOffVariants && lights.supportsAdditionalLights)
                || lights.additionalLightsCount > 0;
            // The camera's cluster grid and light index map cannot be reused by a reflected view.
            cmd.SetKeyword(ShaderGlobalKeywords.ClusterLightLoop, !mirror && clustered);
            cmd.SetKeyword(ShaderGlobalKeywords.ForwardPlus, !mirror && clustered);
            cmd.SetKeyword(ShaderGlobalKeywords.AdditionalLightsVertex, !mirror && !clustered && additional && lights.shadeAdditionalLightsPerVertex);
            cmd.SetKeyword(ShaderGlobalKeywords.AdditionalLightsPixel, !mirror && !clustered && additional && !lights.shadeAdditionalLightsPerVertex);
            if (!mirror) return;
            cmd.SetKeyword(ShaderGlobalKeywords.MainLightShadowScreen, false);
            cmd.SetKeyword(ShaderGlobalKeywords.ScreenSpaceOcclusion, false);
            cmd.SetKeyword(ShaderGlobalKeywords.ScreenSpaceIrradiance, false);
            cmd.SetKeyword(ShaderGlobalKeywords.ScreenSpaceReflection, false);
        }

        internal static bool TargetFlipped(in RasterGraphContext context, in TextureHandle target)
            => SystemInfo.graphicsUVStartsAtTop && RenderingUtils.IsHandleYFlipped(context, in target);

        internal static void BeginMirror(RasterCommandBuffer cmd, UniversalGlobalShaderData globals,
            UniversalCameraData camera, Vector3 eye, Vector4 texelSize, bool flipped)
        {
            var uploader = (GlobalShaderVariablesUploader)globals.Get();
            uploader._ScreenParams = uploader._ScaledScreenParams = new Vector4(
                texelSize.z, texelSize.w, 1f + texelSize.x, 1f + texelSize.y);
            uploader._ScreenSize = new Vector4(texelSize.z, texelSize.w, texelSize.x, texelSize.y);
            uploader._RTHandleScale = Vector4.one;
            uploader.PushGlobal(cmd, GlobalShaderVariablesGroup.Base);
            cmd.SetGlobalVector(ShaderPropertyId.worldSpaceCameraPos, eye);
            float far = camera.camera.farClipPlane;
            cmd.SetGlobalVector(ShaderPropertyId.projectionParams,
                new Vector4(flipped ? -1f : 1f, camera.camera.nearClipPlane, far, 1f / far));
        }

        internal static void SetMirrorMatrices(RasterCommandBuffer cmd, Matrix4x4 view, Matrix4x4 projection, bool flipped)
        {
            cmd.SetViewProjectionMatrices(view, projection);
            Matrix4x4 inverseView = view.inverse;
            Matrix4x4 inverseProjection = GL.GetGPUProjectionMatrix(projection, flipped).inverse;
            Matrix4x4 flipZ = Matrix4x4.Scale(new Vector3(1f, 1f, -1f));
            cmd.SetGlobalMatrix(ShaderPropertyId.worldToCameraMatrix, flipZ * view);
            cmd.SetGlobalMatrix(ShaderPropertyId.cameraToWorldMatrix, inverseView * flipZ);
            cmd.SetGlobalMatrix(ShaderPropertyId.inverseViewMatrix, inverseView);
            cmd.SetGlobalMatrix(ShaderPropertyId.inverseProjectionMatrix, inverseProjection);
            cmd.SetGlobalMatrix(ShaderPropertyId.inverseViewAndProjectionMatrix, inverseView * inverseProjection);
        }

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
                bool flipped = TargetFlipped(context, pass.Target);
                ScriptableRenderer.SetupCameraProperties(context, pass.Camera, flipped);
                // URP finalizes this uploader in OnEndRenderGraphFrame. The interface overload resets 3D as well.
                var uploader = (GlobalShaderVariablesUploader)pass.Globals.Get();
                uploader.PushDefaultToGlobal(context.cmd, GlobalShaderVariablesGroup.Base);
            });
        }
    }
}
