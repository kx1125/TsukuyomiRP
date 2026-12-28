using System;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.Rendering;
using System.Collections.Generic;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    [Serializable, InjectionPoint(InjectionPoint.BeforeOpaque)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Tsukuyomi.Rendering", "Tsukuyomi.Rendering", "PlanarReflectionPlugin")]
    public sealed class PlanarReflectionPass : RenderPassDefinition
    {
        public PlanarReflectionPass() => InjectionPoint = InjectionPoint.BeforeOpaque;
        public override string Name => "PlanarReflection";

        [Min(0.01f)]
        public float PlanarReflectionRenderTextureScale = 0.5f;

        public LayerMask PlanarReflectionLayerMask = -1;

        public override IRenderPassRuntime CreateRuntime() => new TsukuyomiPlanarReflectionPass(this);
    }

    [System.Serializable]
    internal sealed class TsukuyomiPlanarReflectionPass : RasterPass, IReceiverBeforeCull
    {
        private readonly PlanarReflectionPass _defaults;
        private readonly PlanarReceiver _receiver = new();
        public TsukuyomiPlanarReflectionPass(PlanarReflectionPass settings) => _defaults = settings;
        private bool _recorded;
        private static readonly ProfilerMarker Selection = new(ProfilerCategory.Render, "Tsukuyomi.Planar.Receiver");
        private static readonly ProfilerMarker Culling = new(ProfilerCategory.Render, "Tsukuyomi.Planar.Cull");
        private static readonly ProfilerMarker Lists = new(ProfilerCategory.Render, "Tsukuyomi.Planar.RendererList");

        public override void Build(PassPlanBuilder plan)
        {
            // Run after world shadow atlases and before AO, screen-space shadows and GBuffer.
            const RenderPassEvent stage = RenderPassEvent.BeforeRenderingPrePasses - 1;
            var draw = plan.Add(this, stage);
            plan.Requires(draw, SkyRuntime.Capability, optional: true);
            plan.After(plan.AddNative(new RestoreCamera(this), stage, () => _configured), draw);
            plan.After(plan.AddNative(new ReleaseReflection(this), RenderPassEvent.AfterRenderingTransparents,
                () => _configured), draw);
        }

        private sealed class ReleaseReflection : ScriptableRenderPass
        {
            private readonly TsukuyomiPlanarReflectionPass _owner;
            internal ReleaseReflection(TsukuyomiPlanarReflectionPass owner) => _owner = owner;
            private sealed class CleanupData { }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                if (!_owner._recorded) return;
                using var builder = graph.AddRasterRenderPass<CleanupData>("Tsukuyomi Release Planar Globals", out _);
                ResetTextures(graph, builder);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (CleanupData _, RasterGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalInt(EnabledId, 0);
                    ctx.cmd.SetGlobalVector(TexelSizeId, Vector4.zero);
                });
            }
        }

        private static void ResetTextures(RenderGraph graph, IRasterRenderGraphBuilder builder)
        {
            TextureHandle black = graph.defaultResources.blackTexture;
            builder.SetGlobalTextureAfterPass(black, TextureId);
            builder.SetGlobalTextureAfterPass(black, LegacyCorrectTextureId);
            builder.SetGlobalTextureAfterPass(black, LegacyMisspelledTextureId);
        }

        private sealed class RestoreCamera : ScriptableRenderPass
        {
            private readonly TsukuyomiPlanarReflectionPass _owner;
            internal RestoreCamera(TsukuyomiPlanarReflectionPass owner) => _owner = owner;
            private sealed class MirrorData { public SkyFrame Sky; }
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                if (!_owner._recorded) return;
                // The mirror is still using its oblique inverse VP here. Integrate against
                // its own depth before restoring the main view or exposing the mirror mips.
                var sky = frame.Contains<SkyFrame>() ? frame.Get<SkyFrame>() : null;
                if (sky != null && sky.MirrorDepth.IsValid() && sky.HasDepthEffect)
                {
                    using var builder = graph.AddRasterRenderPass<MirrorData>("Tsukuyomi Mirror Aerial Perspective", out var data);
                    data.Sky = sky;
                    sky.ReadDepthClouds(builder, false);
                    if (sky.Aerial.IsValid()) builder.UseTexture(sky.Aerial, AccessFlags.Read);
                    if (sky.AirRGB.IsValid()) builder.UseTexture(sky.AirRGB, AccessFlags.Read);
                    builder.UseTexture(sky.MirrorDepth, AccessFlags.Read);
                    builder.SetRenderAttachment(sky.MirrorColor, 0, AccessFlags.ReadWrite);
                    Publish(builder, sky.MirrorColor);
                    builder.SetRenderFunc(static (MirrorData d, RasterGraphContext ctx) =>
                        d.Sky.DrawAerial(ctx.cmd, d.Sky.MirrorDepth, true));
                }
                var resources = frame.Get<UniversalResourceData>();
                TsukuyomiCameraBridge.Restore(graph, frame, resources.activeColorTexture.IsValid()
                    ? resources.activeColorTexture : resources.activeDepthTexture);
            }
        }

        public void BeforeCull(in CameraData data, ResourceHub resources)
        {
            using var selection = Selection.Auto();
            _recorded = false;
            _configured = data.camera && !data.isPreviewCamera && data.cameraType != CameraType.Reflection
                && data.renderType == CameraRenderType.Base && Configure(_defaults, data.camera, resources);
            if (!_configured) ClearGlobals();
        }

        public override void Deactivate(Camera camera)
        {
            _receiver.Restore();
            _configured = false;
            ClearGlobals();
        }

        public override void Dispose() => _receiver.Dispose();

        private const string TextureName = "_TsukuyomiPlanarReflectionTexture";
        private const string LegacyCorrectTextureName = "_PlanarReflectionTexture";
        private const string LegacyMisspelledTextureName = "_PlanarRefectionTexture";
        private const int FrustumPlaneCount = 6;

        private static readonly int TextureId = Shader.PropertyToID(TextureName);
        private static readonly int LegacyCorrectTextureId = Shader.PropertyToID(LegacyCorrectTextureName);
        private static readonly int LegacyMisspelledTextureId = Shader.PropertyToID(LegacyMisspelledTextureName);
        private static readonly int TexelSizeId = Shader.PropertyToID("_TsukuyomiPlanarReflectionTexelSize");
        private static readonly int EnabledId = Shader.PropertyToID("_TsukuyomiPlanarReflectionEnabled");
        private GlobalKeyword _screenGI;
        public override void Initialize() => _screenGI = GlobalKeyword.Create("_TSUKUYOMI_SCREEN_SPACE_GLOBAL_ILLUMINATION");

        private readonly List<ShaderTagId> _shaderTagIds = new();
        private readonly Plane[] _reflectionCullingPlanes = new Plane[FrustumPlaneCount];
        private TsukuyomiPlanarReflectionPlane _plane;
        private float _renderTextureScale = 0.5f;
        private int _layerMask = -1;
        private bool _configured;

        public override string Name => "Tsukuyomi Planar Reflection";

        private bool Configure(PlanarReflectionPass profile, Camera camera, ResourceHub resources)
        {
            _configured = false;
            _plane = null;

            if (profile == null || !profile.Enabled)
                return false;

            if (!_receiver.Bind(camera, resources, out _plane))
                return false;

            _renderTextureScale = Mathf.Max(0.01f, profile.PlanarReflectionRenderTextureScale);
            _layerMask = profile.PlanarReflectionLayerMask.value;

            EnsureShaderTags();

            return true;
        }

        public override bool IsActive(in FrameContext frame)
        {
            UniversalCameraData cameraData = frame.CameraData;
            return base.IsActive(frame)
                && _configured
                && _plane
                && cameraData != null
                && cameraData.camera
                && !cameraData.isPreviewCamera
                && cameraData.cameraType != CameraType.Reflection
                && cameraData.renderType == CameraRenderType.Base;
        }

        public static void ClearGlobals()
        {
            Shader.SetGlobalInt(EnabledId, 0);
            Shader.SetGlobalVector(TexelSizeId, Vector4.zero);
        }

        private sealed class RenderData
        {
            public TextureHandle Target;
            public UniversalCameraData Camera;
            public UniversalGlobalShaderData Globals;
            public GlobalKeyword ScreenGI;
            public UniversalLightData Lights;
            public RenderingMode Mode;
            public bool InvertCulling;
            public bool DrawGeometry;
            public Matrix4x4 ReflectionView;
            public Matrix4x4 SkyboxProjection;
            public Matrix4x4 ReflectionProjection;
            public Vector3 ReflectedCameraPosition;
            public RendererListHandle RendererList;
            public RendererListHandle SkyboxRendererList;
            public SkyFrame Atmosphere;
            public Rect ReflectionViewport;
            public Rect CameraViewport;
            public Vector4 TexelSize;
        }

        public override void Record(in RasterPassContext context)
        {
            var passData = context.GetOrCreateData<RenderData>();
            if (!_configured || !_plane)
                return;

            Camera camera = context.CameraData.camera;
            if (!camera || !camera.TryGetCullingParameters(out ScriptableCullingParameters cullingParameters))
            {
                RecordClear(context);
                return;
            }

            RenderTextureDescriptor cameraDescriptor = context.CameraData.cameraTargetDescriptor;
            if (cameraDescriptor.width < 1 || cameraDescriptor.height < 1 || !float.IsFinite(_renderTextureScale))
            {
                RecordClear(context);
                return;
            }
            GraphicsFormat colorFormat = GetColorFormat(cameraDescriptor.graphicsFormat);
            GraphicsFormat depthFormat = GetDepthFormat();
            int limit = SystemInfo.maxTextureSize;
            if (colorFormat == GraphicsFormat.None || depthFormat == GraphicsFormat.None ||
                cameraDescriptor.width * _renderTextureScale > limit || cameraDescriptor.height * _renderTextureScale > limit)
            {
                RecordClear(context);
                return;
            }

            int width = Mathf.Max(1, Mathf.RoundToInt(cameraDescriptor.width * _renderTextureScale));
            int height = Mathf.Max(1, Mathf.RoundToInt(cameraDescriptor.height * _renderTextureScale));

            if (!_plane.TryGetPlane(out Vector3 planePosition, out Vector3 planeNormal))
            {
                RecordClear(context);
                return;
            }

            Vector3 cameraPosition = context.CameraData.worldSpaceCameraPos;
            if (Vector3.Dot(planeNormal, cameraPosition - planePosition) < 0.0f)
                planeNormal = -planeNormal;

            Matrix4x4 reflectionMatrix = CalculateReflectionMatrix(planeNormal, planePosition);
            Matrix4x4 reflectionView = context.CameraData.GetViewMatrix() * reflectionMatrix;
            Matrix4x4 skyboxProjection = context.CameraData.GetProjectionMatrix();
            Vector4 clipPlane = CameraSpacePlane(reflectionView, planePosition, planeNormal, _plane.clipPlaneOffset, 1.0f);
            if (!TryObliqueMatrix(skyboxProjection, clipPlane, out Matrix4x4 reflectionProjection))
            {
                RecordClear(context);
                return;
            }
            Vector3 reflectedCameraPosition = reflectionMatrix.MultiplyPoint(context.CameraData.worldSpaceCameraPos);

            Matrix4x4 reflectionViewProjection = reflectionProjection * reflectionView;
            cullingParameters.cullingMatrix = reflectionViewProjection;
            GeometryUtility.CalculateFrustumPlanes(reflectionViewProjection, _reflectionCullingPlanes);
            cullingParameters.cullingPlaneCount = FrustumPlaneCount;
            for (int i = 0; i < FrustumPlaneCount; i++)
                cullingParameters.SetCullingPlane(i, _reflectionCullingPlanes[i]);

            // Never reuse the original camera's occlusion visibility or request another shadow cull.
#pragma warning disable CS0618
            cullingParameters.cullingOptions &= ~(CullingOptions.OcclusionCull | CullingOptions.ShadowCasters);
#pragma warning restore CS0618
            var lod = cullingParameters.lodParameters;
            lod.cameraPosition = reflectedCameraPosition;
            lod.cameraPixelHeight = height;
            cullingParameters.lodParameters = lod;
            cullingParameters.origin = reflectedCameraPosition;
            cullingParameters.cullingMask = unchecked((uint)_layerMask);

            UniversalRenderingData renderingData = context.FrameData.Get<UniversalRenderingData>();
            RendererListHandle rendererList = default;
            passData.DrawGeometry = _layerMask != 0;
            if (passData.DrawGeometry)
            {
                CullContextData cullContext = context.FrameData.Get<CullContextData>();
                CullingResults reflectionCullResults;
                using (Culling.Auto())
                    reflectionCullResults = cullContext.Cull(ref cullingParameters);

                using var lists = Lists.Auto();

                DrawingSettings drawingSettings = RenderingUtils.CreateDrawingSettings(
                    _shaderTagIds,
                    renderingData,
                    context.CameraData,
                    context.LightData,
                    SortingCriteria.CommonOpaque);

                SortingSettings sortingSettings = drawingSettings.sortingSettings;
                sortingSettings.criteria = SortingCriteria.CommonOpaque;
                sortingSettings.worldToCameraMatrix = reflectionView;
                sortingSettings.cameraPosition = reflectedCameraPosition;
                drawingSettings.sortingSettings = sortingSettings;

                FilteringSettings filteringSettings = new(RenderQueueRange.opaque, _layerMask);
                rendererList = context.RenderGraph.CreateRendererList(
                    new RendererListParams(reflectionCullResults, drawingSettings, filteringSettings));
            }
            var atmosphere = context.FrameData.Contains<SkyFrame>() ? context.FrameData.Get<SkyFrame>() : null;
            RendererListHandle skyboxRendererList = atmosphere == null
                ? context.RenderGraph.CreateSkyboxRendererList(camera, skyboxProjection, reflectionView)
                : default;

            TextureHandle reflectionColor = context.RenderGraph.CreateTexture(CreateColorDesc(colorFormat, width, height));
            TextureHandle reflectionDepth = context.RenderGraph.CreateTexture(CreateDepthDesc(depthFormat, width, height));

            context.Builder.UseAllGlobalTextures(true);
            context.Builder.SetRenderAttachment(reflectionColor, 0, AccessFlags.Write);
            context.Builder.SetRenderAttachmentDepth(reflectionDepth, AccessFlags.Write);
            if (atmosphere != null) atmosphere.Read(context.Builder);
            else context.Builder.UseRendererList(skyboxRendererList);
            if (passData.DrawGeometry) context.Builder.UseRendererList(rendererList);
            context.Builder.AllowGlobalStateModification(true);
            if (atmosphere != null && atmosphere.HasDepthEffect && passData.DrawGeometry)
            {
                atmosphere.MirrorColor = reflectionColor;
                atmosphere.MirrorDepth = reflectionDepth;
            }
            else Publish(context.Builder, reflectionColor);

            UniversalResourceData resourceData = context.FrameData.Get<UniversalResourceData>();
            if (passData.DrawGeometry && resourceData.mainShadowsTexture.IsValid())
                context.Builder.UseTexture(resourceData.mainShadowsTexture, AccessFlags.Read);

            passData.Target = reflectionColor;
            passData.Camera = context.CameraData;
            passData.Lights = context.LightData;
            passData.Globals = context.FrameData.Get<UniversalGlobalShaderData>();
            passData.ScreenGI = _screenGI;
            passData.Mode = renderingData.renderingMode;
            passData.InvertCulling = GL.invertCulling;
            passData.ReflectionViewport = new(0.0f, 0.0f, width, height);
            passData.CameraViewport = new(0.0f, 0.0f, cameraDescriptor.width, cameraDescriptor.height);
            passData.TexelSize = new(1.0f / width, 1.0f / height, width, height);

            passData.ReflectionView = reflectionView;
            passData.SkyboxProjection = skyboxProjection;
            passData.ReflectionProjection = reflectionProjection;
            passData.ReflectedCameraPosition = reflectedCameraPosition;
            passData.RendererList = rendererList;
            passData.SkyboxRendererList = skyboxRendererList;
            passData.Atmosphere = atmosphere;

            _recorded = true;
            context.SetRenderFunc(passData, static (state, graphContext) =>
            {
                var cmd = graphContext.cmd;
                bool flipped = TsukuyomiCameraBridge.TargetFlipped(graphContext, state.Target);
                cmd.DisableScissorRect();
                cmd.SetGlobalInt(EnabledId, 0);
                cmd.SetKeyword(state.ScreenGI, false);
                cmd.SetViewport(state.ReflectionViewport);
                cmd.ClearRenderTarget(true, true, Color.clear);
                TsukuyomiCameraBridge.BeginMirror(cmd, state.Globals, state.Camera, state.ReflectedCameraPosition, state.TexelSize, flipped);
                TsukuyomiCameraBridge.SetMirrorLighting(cmd, state.Camera, state.Lights, state.Mode, true);
                TsukuyomiCameraBridge.SetMirrorMatrices(cmd, state.ReflectionView, state.SkyboxProjection, flipped);
                cmd.SetInvertCulling(!state.InvertCulling);
                if (state.Atmosphere != null) state.Atmosphere.Draw(cmd);
                else cmd.DrawRendererList(state.SkyboxRendererList);
                if (state.DrawGeometry)
                {
                    TsukuyomiCameraBridge.SetMirrorMatrices(cmd, state.ReflectionView, state.ReflectionProjection, flipped);
                    cmd.DrawRendererList(state.RendererList);
                }
                cmd.SetInvertCulling(state.InvertCulling);
                TsukuyomiCameraBridge.SetMirrorLighting(cmd, state.Camera, state.Lights, state.Mode, false);
                cmd.SetViewport(state.CameraViewport);
                cmd.SetGlobalVector(TexelSizeId, state.TexelSize);
                graphContext.cmd.SetGlobalInt(EnabledId, 1);
            });
        }

        private static void Publish(IRasterRenderGraphBuilder builder, TextureHandle color)
        {
            builder.SetGlobalTextureAfterPass(color, TextureId);
            builder.SetGlobalTextureAfterPass(color, LegacyCorrectTextureId);
            builder.SetGlobalTextureAfterPass(color, LegacyMisspelledTextureId);
        }

        private static void RecordClear(in RasterPassContext context)
        {
            context.Builder.AllowGlobalStateModification(true);
            ResetTextures(context.RenderGraph, context.Builder);
            context.SetRenderFunc(static (data, graphContext) =>
            {
                graphContext.cmd.SetGlobalInt(EnabledId, 0);
                graphContext.cmd.SetGlobalVector(TexelSizeId, Vector4.zero);
            });
        }

        private void EnsureShaderTags()
        {
            if (_shaderTagIds.Count != 0)
                return;

            _shaderTagIds.Add(new ShaderTagId("UniversalForward"));
            _shaderTagIds.Add(new ShaderTagId("UniversalForwardOnly"));
            _shaderTagIds.Add(new ShaderTagId("SRPDefaultUnlit"));
        }

        private static GraphicsFormat GetColorFormat(GraphicsFormat preferred)
        {
            const GraphicsFormatUsage usage = GraphicsFormatUsage.Render | GraphicsFormatUsage.Sample | GraphicsFormatUsage.Linear;
            if (preferred != GraphicsFormat.None && SystemInfo.IsFormatSupported(preferred, usage))
                return preferred;
            if (SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, usage))
                return GraphicsFormat.R16G16B16A16_SFloat;
            return SystemInfo.IsFormatSupported(GraphicsFormat.R8G8B8A8_UNorm, usage)
                ? GraphicsFormat.R8G8B8A8_UNorm : GraphicsFormat.None;
        }

        private static TextureDesc CreateColorDesc(GraphicsFormat format, int width, int height)
        {
            RenderTextureDescriptor descriptor = new(width, height, format, GraphicsFormat.None)
            {
                msaaSamples = 1,
                mipCount = 0,
                useMipMap = true,
                autoGenerateMips = true
            };

            return new TextureDesc(descriptor)
            {
                name = TextureName,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                msaaSamples = MSAASamples.None,
                clearBuffer = false,
                clearColor = Color.clear
            };
        }

        private static TextureDesc CreateDepthDesc(GraphicsFormat format, int width, int height)
        {
            RenderTextureDescriptor descriptor = new(width, height, GraphicsFormat.None, format)
            {
                msaaSamples = 1
            };

            return new TextureDesc(descriptor)
            {
                name = "_TsukuyomiPlanarReflectionDepth",
                filterMode = FilterMode.Point,
                msaaSamples = MSAASamples.None,
                clearBuffer = false,
                clearColor = Color.clear
            };
        }

        private static GraphicsFormat GetDepthFormat()
        {
            if (SystemInfo.IsFormatSupported(GraphicsFormat.D24_UNorm_S8_UInt, GraphicsFormatUsage.Render))
                return GraphicsFormat.D24_UNorm_S8_UInt;
            if (SystemInfo.IsFormatSupported(GraphicsFormat.D32_SFloat, GraphicsFormatUsage.Render))
                return GraphicsFormat.D32_SFloat;
            return SystemInfo.IsFormatSupported(GraphicsFormat.D16_UNorm, GraphicsFormatUsage.Render)
                ? GraphicsFormat.D16_UNorm : GraphicsFormat.None;
        }

        private static Matrix4x4 CalculateReflectionMatrix(Vector3 normal, Vector3 position)
        {
            Vector4 plane = new(normal.x, normal.y, normal.z, -Vector3.Dot(normal, position));
            Matrix4x4 reflection = Matrix4x4.identity;
            reflection.m00 = 1.0f - 2.0f * plane.x * plane.x;
            reflection.m01 = -2.0f * plane.x * plane.y;
            reflection.m02 = -2.0f * plane.x * plane.z;
            reflection.m03 = -2.0f * plane.w * plane.x;
            reflection.m10 = -2.0f * plane.y * plane.x;
            reflection.m11 = 1.0f - 2.0f * plane.y * plane.y;
            reflection.m12 = -2.0f * plane.y * plane.z;
            reflection.m13 = -2.0f * plane.w * plane.y;
            reflection.m20 = -2.0f * plane.z * plane.x;
            reflection.m21 = -2.0f * plane.z * plane.y;
            reflection.m22 = 1.0f - 2.0f * plane.z * plane.z;
            reflection.m23 = -2.0f * plane.w * plane.z;
            return reflection;
        }

        private static Vector4 CameraSpacePlane(Matrix4x4 worldToCamera, Vector3 position, Vector3 normal, float offset, float sideSign)
        {
            Vector3 offsetPosition = position + normal * offset;
            Vector3 cameraPosition = worldToCamera.MultiplyPoint(offsetPosition);
            Vector3 cameraNormal = worldToCamera.MultiplyVector(normal).normalized * sideSign;
            return new Vector4(cameraNormal.x, cameraNormal.y, cameraNormal.z, -Vector3.Dot(cameraPosition, cameraNormal));
        }

        private static bool TryObliqueMatrix(Matrix4x4 projection, Vector4 plane, out Matrix4x4 oblique)
        {
            Vector4 clipCorner = new(Mathf.Sign(plane.x), Mathf.Sign(plane.y), 1.0f, 1.0f);
            Vector4 viewCorner = projection.inverse * clipCorner;
            float denominator = Vector4.Dot(plane, viewCorner);
            oblique = projection;
            if (!float.IsFinite(denominator) || Mathf.Abs(denominator) < 1e-6f)
                return false;
            oblique.SetRow(2, plane * (2f / denominator) - projection.GetRow(3));
            float determinant = oblique.determinant;
            return float.IsFinite(determinant) && Mathf.Abs(determinant) > 1e-10f;
        }

    }
}
