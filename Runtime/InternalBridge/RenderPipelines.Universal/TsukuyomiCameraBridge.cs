using UnityEngine.Rendering.RenderGraphModule;

namespace UnityEngine.Rendering.Universal
{
    // Compiled by the existing URP asmref. Keep 17.7 internal access on this side of the boundary.
    internal static class TsukuyomiCameraBridge
    {
        // Before URP has built CameraData, query the selected asset without instantiating a renderer.
        internal static bool TryGetBaseRendererData(Camera camera, out ScriptableRendererData data)
        {
            data = null;
            var asset = UniversalRenderPipeline.asset;
            if (!asset) return false;
            int index = -1;
            if (camera.cameraType == CameraType.Game && camera.TryGetComponent<UniversalAdditionalCameraData>(out var extra))
            {
                if (extra.renderType != CameraRenderType.Base) return false;
                index = extra.rendererIndex;
            }
            var renderers = asset.rendererDataList;
            if ((uint)index >= (uint)renderers.Length || !renderers[index])
                index = asset.m_DefaultRendererIndex;
            if ((uint)index >= (uint)renderers.Length) return false;
            data = renderers[index];
            return data != null;
        }

        // Use the per-camera resolution of Auto and actual temporal eligibility, never the asset's first choice.
        internal static int TemporalPath(UniversalCameraData camera)
            => System.HashCode.Combine((int)camera.imageScalingMode,
                camera.imageScalingMode == ImageScalingMode.Upscaling ? camera.resolvedUpscalerHash : 0,
                camera.IsTemporalAAEnabled(), camera.IsSTPEnabled());

        internal static Matrix4x4 ShadowInvVP(TextureUVOrigin origin, UniversalCameraData camera)
        {
            // URP 17.7's centred orthographic shortcut drops the view translation in the Z row.
            // Invert the full GPU VP so depth reconstruction agrees with the actual receiver vertex.
            var projection = camera.GetGPUProjectionMatrix(origin == TextureUVOrigin.BottomLeft);
            return (projection * camera.GetViewMatrix()).inverse;
        }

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

        internal static Vector2 Jitter(UniversalCameraData camera) => camera.jitter;
        internal static Rect PixelRect(UniversalCameraData camera) => camera.pixelRect;

        // The matrices and _ProjectionParams live outside the URP global constant buffer.
        // Set both paths, including inverse GPU projection for depth reconstruction.
        internal static void BeginObjectView(RasterCommandBuffer cmd, UniversalGlobalShaderData globals,
            Matrix4x4 view, Matrix4x4 projection, Vector3 eye, float near, float far, bool flipped)
        {
            SetViewMatrices(cmd, view, projection, flipped);
            cmd.SetGlobalVector(ShaderPropertyId.worldSpaceCameraPos, eye);
            if (!(far > near) || near <= 0f) return;
            float ratio = far / near;
            float x = SystemInfo.usesReversedZBuffer ? ratio - 1f : 1f - ratio;
            float y = SystemInfo.usesReversedZBuffer ? 1f : ratio;
            var uploader = (GlobalShaderVariablesUploader)globals.Get();
            uploader._ZBufferParams = new Vector4(x, y, x / far, y / far);
            uploader.unity_OrthoParams = projection.m33 == 1f
                ? new Vector4(1f / Mathf.Abs(projection.m00), 1f / Mathf.Abs(projection.m11), 0f, 1f)
                : Vector4.zero;
            uploader.PushGlobal(cmd, GlobalShaderVariablesGroup.Base);
            cmd.SetGlobalVector(ShaderPropertyId.projectionParams, new Vector4(flipped ? -1f : 1f, near, far, 1f / far));
        }

        internal static void EndObjectView(RasterGraphContext context, UniversalGlobalShaderData globals,
            UniversalCameraData camera, bool flipped)
        {
            ScriptableRenderer.SetupCameraProperties(context, camera, flipped);
            ((GlobalShaderVariablesUploader)globals.Get()).PushDefaultToGlobal(context.cmd, GlobalShaderVariablesGroup.Base);
        }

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
            => SetViewMatrices(cmd, view, projection, flipped);

        private static void SetViewMatrices(RasterCommandBuffer cmd, Matrix4x4 view, Matrix4x4 projection, bool flipped)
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
