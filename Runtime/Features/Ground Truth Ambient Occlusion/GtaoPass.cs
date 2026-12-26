using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    [Serializable, InjectionPoint(InjectionPoint.BeforeOpaque)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Tsukuyomi.Rendering", "Tsukuyomi.Rendering", "GtaoPlugin")]
    public sealed class GtaoPass : RenderPassDefinition
    {
        public GtaoPass() => InjectionPoint = InjectionPoint.BeforeOpaque;
        public override string Name => "Gtao";

        public bool GtaoDownSample = true;

        [Tooltip("Use the gradient on native before-opaque SSAO/GTAO. After Opaque cannot color earlier material draws.")]
        public bool ApplyGradientToNativeAO;

        [Range(0.0f, 4.0f)]
        public float GtaoIntensity = 1.0f;

        [Range(0.0f, 1.0f)]
        public float GtaoDirectLightingStrength = 0.25f;

        [InspectorName("AO Gradient"), Tooltip("Diffuse occlusion color from fully occluded (left) to open (right).")]
        public GradientRamp AoGradient;
        [Range(0f, 1f)] public float GradientIntensity = 1f;

        [Range(0.25f, 5.0f)]
        public float GtaoRadius = 2.0f;

        [Range(0.001f, 1.0f)]
        public float GtaoThickness = 0.5f;

        [Range(0.0f, 1.0f)]
        public float GtaoSpatialBilateralAggressiveness = 0.15f;

        [Range(0.0f, 1.0f)]
        public float GtaoBlurSharpness = 0.1f;

        [Range(2, 32)]
        public int GtaoStepCount = 6;

        [Range(16, 256)]
        public int GtaoMaximumRadiusInPixels = 40;

        [Range(1, 6)]
        public int GtaoDirectionCount = 2;

        public override IRenderPassRuntime CreateRuntime() => new TsukuyomiGroundTruthAmbientOcclusionPass(this);
    }

    [System.Serializable]
    internal sealed class TsukuyomiGroundTruthAmbientOcclusionPass : UnsafePass
    {
        private readonly GtaoPass _defaults;
        private readonly TsukuyomiGroundTruthAmbientOcclusionRestoreKeywordsPass _restore = new();
        private bool _prepared, _styleNative;
        private readonly NativeGradientPass _publish = new(false), _clear = new(true);
        public TsukuyomiGroundTruthAmbientOcclusionPass(GtaoPass settings) => _defaults = settings;
        public override void Build(PassPlanBuilder plan)
        {
            var main = plan.Add(this, RenderPassEvent.AfterRenderingPrePasses + 2, () => _prepared);
            DepthPyramidDependency.Require(plan, main);
            // The style branch has no depth pyramid or self-AO resources.
            var publish = plan.AddNative(_publish, RenderPassEvent.BeforeRenderingOpaques - 1, () => _styleNative);
            plan.After(plan.AddNative(_clear, RenderPassEvent.AfterRenderingOpaques, () => _styleNative), publish);
            plan.After(plan.Add(_restore, RenderPassEvent.BeforeRenderingPostProcessing - 1, () => _prepared), main);
        }
        public override void Initialize() => InitializeKeywords();
        public override void PrepareRecording(in PassCameraContext context, ref RenderingData data)
        {
            _prepared = _styleNative = false;
            var volume = context.Volumes?.GetComponent<TsukuyomiGroundTruthAmbientOcclusionVolume>();
            if (!context.Native.NativeAO)
            {
                _prepared = context.AllowsPostProcessing && Configure(_defaults, volume);
                return;
            }
            if (!_defaults.ApplyGradientToNativeAO || !context.Native.CanStyleAO || data.cameraData.isPreviewCamera)
                return;
            var style = TsukuyomiGroundTruthAmbientOcclusionResolvedSettings.From(_defaults, volume);
            if (!style.Enabled || style.GradientIntensity <= 0) return;
            if (!ReferenceEquals(_publish.Source, style.GradientTexture))
            {
                if (_publish.Texture != null) context.Frame.Resources.Retire(_publish.Texture);
                _publish.Source = style.GradientTexture;
                _publish.Texture = RTHandles.Alloc(style.GradientTexture);
            }
            _publish.Intensity = style.GradientIntensity;
            _styleNative = true;
        }
        public override void Deactivate(Camera camera)
        {
            // Graph work may still reference the old camera. Never overwrite URP globals from the CPU.
            _prepared = _styleNative = false;
        }
        public override void Dispose()
        {
            _publish.Texture?.Release();
            _publish.Source = null;
            _publish.Texture = null;
        }

        private sealed class NativeGradientPass : ScriptableRenderPass
        {
            private readonly bool _clear;
            internal Texture2D Source;
            internal RTHandle Texture;
            internal float Intensity;
            internal NativeGradientPass(bool clear) => _clear = clear;

            private sealed class Data
            {
                internal float Intensity;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var ao = frame.Get<UniversalResourceData>().ssaoTexture;
                if (!ao.IsValid()) return;
                using var builder = graph.AddRasterRenderPass<Data>(
                    _clear ? "Tsukuyomi Clear AO Gradient" : "Tsukuyomi Native AO Gradient", out var data);
                var gradient = _clear ? graph.defaultResources.whiteTexture : graph.ImportTexture(Texture);
                builder.SetGlobalTextureAfterPass(gradient, GradientTextureId);
                data.Intensity = _clear ? 0f : Intensity;
                builder.UseTexture(ao, AccessFlags.Read);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalFloat(GradientIntensityId, d.Intensity);
                });
            }
        }

        private const int TileSize = 8;
        private const string TracingKernelName = "GTAOMain";
        private const string SpatialDenoiseKernelName = "SpatialDenoise";
        private const string UpsampleKernelName = "BlurUpsample";
        private const string FullResolutionKeyword = "FULL_RES";
        private const string HalfResolutionKeyword = "HALF_RES";
        private const string ScreenSpaceOcclusionKeywordName = "_SCREEN_SPACE_OCCLUSION";

        private static readonly int CameraNormalsTextureId = Shader.PropertyToID("_CameraNormalsTexture");
        private static readonly int DepthPyramidId = Shader.PropertyToID("_DepthPyramid");
        private static readonly int AOPackedDataId = Shader.PropertyToID("_AOPackedData");
        private static readonly int OcclusionTextureId = Shader.PropertyToID("_OcclusionTexture");
        internal static readonly int ScreenSpaceOcclusionTextureId = Shader.PropertyToID("_ScreenSpaceOcclusionTexture");
        internal static readonly int AmbientOcclusionParamId = Shader.PropertyToID("_AmbientOcclusionParam");
        internal static readonly int GradientTextureId = Shader.PropertyToID("_TsukuyomiGtaoGradient");
        internal static readonly int GradientIntensityId = Shader.PropertyToID("_TsukuyomiGtaoGradientIntensity");
        private static readonly int AOBufferSizeId = Shader.PropertyToID("_AOBufferSize");
        private static readonly int AOParams0Id = Shader.PropertyToID("_AOParams0");
        private static readonly int AOParams1Id = Shader.PropertyToID("_AOParams1");
        private static readonly int AOParams2Id = Shader.PropertyToID("_AOParams2");
        private static readonly int AOParams3Id = Shader.PropertyToID("_AOParams3");
        private static readonly int AOParams4Id = Shader.PropertyToID("_AOParams4");
        private static readonly int FirstTwoDepthMipOffsetsId = Shader.PropertyToID("_FirstTwoDepthMipOffsets");
        private static readonly int AODepthToViewParamsId = Shader.PropertyToID("_AODepthToViewParams");
        private static GlobalKeyword ScreenSpaceOcclusionKeyword;
        private static bool s_KeywordsInitialized;

        [Read(BuiltinTexture.CameraNormals)]
        public TextureSlot normals = TextureSlot.Read("Normals", BuiltinTexture.CameraNormals);

        private static readonly ProfilingSampler _profilingSampler = new("Ground Truth Ambient Occlusion");

        private TsukuyomiGroundTruthAmbientOcclusionResolvedSettings _settings;
        private ComputeShader _tracingComputeShader;
        private ComputeShader _spatialDenoiseComputeShader;
        private ComputeShader _upsampleComputeShader;
        private int _tracingKernel = -1;
        private int _spatialDenoiseKernel = -1;
        private int _upsampleKernel = -1;

        public override void CollectTextureSlots(System.Collections.Generic.List<TextureSlot> slots)
        {
            slots.Add(normals);
        }

        public override string Name => "Ground Truth Ambient Occlusion";

        internal static GlobalKeyword ScreenSpaceOcclusionGlobalKeyword => ScreenSpaceOcclusionKeyword;

        internal static void InitializeKeywords()
        {
            if (s_KeywordsInitialized)
                return;

            ScreenSpaceOcclusionKeyword = GlobalKeyword.Create(ScreenSpaceOcclusionKeywordName);
            s_KeywordsInitialized = true;
        }

        private struct ShaderVariablesAmbientOcclusion
        {
            public Vector4 BufferSize;
            public Vector4 Params0;
            public Vector4 Params1;
            public Vector4 Params2;
            public Vector4 Params3;
            public Vector4 Params4;
            public Vector4 FirstTwoDepthMipOffsets;
            public Vector4 DepthToViewParams;
        }

        private bool Configure(GtaoPass profile, TsukuyomiGroundTruthAmbientOcclusionVolume volume)
        {
            if (profile == null)
                return false;

            _settings = TsukuyomiGroundTruthAmbientOcclusionResolvedSettings.From(profile, volume);
            if (!_settings.IsActive)
                return false;

            if (!TsukuyomiRenderPipelineResourcesProvider.TryGet(out TsukuyomiRenderPipelineResources resources))
                return false;

            _tracingComputeShader = resources.GtaoTraceComputeShader;
            _spatialDenoiseComputeShader = resources.GtaoSpatialDenoiseComputeShader;
            _upsampleComputeShader = resources.GtaoBlurAndUpsampleComputeShader;

            if (_tracingComputeShader == null || _spatialDenoiseComputeShader == null || _upsampleComputeShader == null)
            {
                Debug.LogError("Tsukuyomi GTAO requires trace, spatial denoise, and blur/upsample compute shaders in TsukuyomiRenderPipelineResources.");
                return false;
            }

            _tracingKernel = _tracingComputeShader.FindKernel(TracingKernelName);
            _spatialDenoiseKernel = _spatialDenoiseComputeShader.FindKernel(SpatialDenoiseKernelName);
            _upsampleKernel = _upsampleComputeShader.FindKernel(UpsampleKernelName);
            return _tracingKernel >= 0 && _spatialDenoiseKernel >= 0 && _upsampleKernel >= 0;
        }

        public override bool IsActive(in FrameContext frame)
        {
            return base.IsActive(frame)
                && _settings.IsActive
                && _tracingComputeShader != null
                && _spatialDenoiseComputeShader != null
                && _upsampleComputeShader != null;
        }

        private sealed class RenderData
        {
            public TextureHandle CameraNormals;
            public TextureHandle DepthPyramid;
            public int AoWidth;
            public int AoHeight;
            public TextureHandle AoPackedData;
            public TextureHandle FinalAO;
            public ShaderVariablesAmbientOcclusion AoParameters;
            public Vector4 AmbientOcclusionParam;
            public Texture2D GradientTexture;
            public float GradientIntensity;
            public ComputeShader Tracing;
            public ComputeShader Denoise;
            public ComputeShader Upsample;
            public int TracingKernel;
            public int DenoiseKernel;
            public int UpsampleKernel;
            public bool DownSample;
            public int FullWidth;
            public int FullHeight;
        }

        public override void CollectResourceRequirements(in FrameContext frame, in ResourceRequirementCollector requirements)
        {
            if (_prepared && IsActive(frame) && !frame.CameraData.isPreviewCamera) requirements.RequireDepthPyramid();
        }

        public override void Record(in UnsafePassContext context)
        {
            var passData = context.GetOrCreateData<RenderData>();
            var graphResources = context.GraphResources;
            if (!_settings.IsActive || context.CameraData.isPreviewCamera)
                return;

            TextureHandle cameraNormals = context.GetTexture(normals);
            if (!cameraNormals.IsValid())
                return;

            RenderTextureDescriptor cameraDescriptor = context.CameraData.cameraTargetDescriptor;
            var depthMipInfo = TsukuyomiDepthPyramidResources.ComputePackedMipChainInfo(cameraDescriptor.width, cameraDescriptor.height);
            TextureSlot depthPyramidSlot = TsukuyomiDepthPyramidResources.CreateDepthPyramidSlot(ResourceAccess.Read, depthMipInfo);
            TextureHandle depthPyramid = context.GetTexture(depthPyramidSlot);
            if (!depthPyramid.IsValid())
                return;

            int downsampleDivider = _settings.DownSample ? 2 : 1;
            int aoWidth = Mathf.Max(1, cameraDescriptor.width / downsampleDivider);
            int aoHeight = Mathf.Max(1, cameraDescriptor.height / downsampleDivider);

            TextureHandle aoPackedData = graphResources.CreateTexture(
                TextureDescriptors.Color2D(aoWidth, aoHeight, GraphicsFormat.R32_SFloat,
                    "_GTAOPackedData", FilterMode.Bilinear, randomWrite: true, clearColor: Color.white), AccessFlags.ReadWrite);
            TextureHandle finalAO = graphResources.CreateTexture(
                TextureDescriptors.Color2D(cameraDescriptor.width, cameraDescriptor.height, GraphicsFormat.R8_UNorm,
                    "_ScreenSpaceOcclusionTexture", FilterMode.Bilinear, randomWrite: true, clearColor: Color.white), AccessFlags.ReadWrite);
            passData.AoParameters = PrepareVariables(context.CameraData.camera, aoWidth, aoHeight,
                1.0f / downsampleDivider, depthMipInfo.FirstTwoDepthMipOffsets);
            passData.AmbientOcclusionParam = new(1.0f, 0.0f, 0.0f, _settings.DirectLightingStrength);
            passData.GradientTexture = _settings.GradientTexture;
            passData.GradientIntensity = _settings.GradientIntensity;

            passData.Tracing = _tracingComputeShader;
            passData.Denoise = _spatialDenoiseComputeShader;
            passData.Upsample = _upsampleComputeShader;
            passData.TracingKernel = _tracingKernel;
            passData.DenoiseKernel = _spatialDenoiseKernel;
            passData.UpsampleKernel = _upsampleKernel;
            passData.DownSample = _settings.DownSample;
            passData.FullWidth = cameraDescriptor.width;
            passData.FullHeight = cameraDescriptor.height;

            context.Builder.UseTexture(cameraNormals, AccessFlags.Read);
            context.Builder.UseTexture(depthPyramid, AccessFlags.Read);
            context.Builder.SetGlobalTextureAfterPass(finalAO, ScreenSpaceOcclusionTextureId);
            context.FrameData.Get<UniversalResourceData>().ssaoTexture = finalAO;
            context.Builder.AllowGlobalStateModification(true);

            passData.CameraNormals = cameraNormals;
            passData.DepthPyramid = depthPyramid;
            passData.AoWidth = aoWidth;
            passData.AoHeight = aoHeight;
            passData.AoPackedData = aoPackedData;
            passData.FinalAO = finalAO;

            context.SetRenderFunc(passData, static (state, graphContext) =>
            {
                if (s_KeywordsInitialized)
                    graphContext.cmd.SetKeyword(ScreenSpaceOcclusionKeyword, true);

                SetKeyword(state.Tracing, HalfResolutionKeyword, state.DownSample);
                SetKeyword(state.Tracing, FullResolutionKeyword, !state.DownSample);

                PushAOParameters(graphContext.cmd, state.Tracing, state.AoParameters);
                graphContext.cmd.SetComputeTextureParam(state.Tracing, state.TracingKernel, AOPackedDataId, state.AoPackedData);
                graphContext.cmd.SetComputeTextureParam(state.Tracing, state.TracingKernel, DepthPyramidId, state.DepthPyramid);
                graphContext.cmd.SetComputeTextureParam(state.Tracing, state.TracingKernel, CameraNormalsTextureId, state.CameraNormals);
                graphContext.cmd.DispatchCompute(state.Tracing, state.TracingKernel, DivRoundUp(state.AoWidth, TileSize), DivRoundUp(state.AoHeight, TileSize), 1);

                if (state.DownSample)
                {
                    PushAOParameters(graphContext.cmd, state.Upsample, state.AoParameters);
                    graphContext.cmd.SetComputeTextureParam(state.Upsample, state.UpsampleKernel, AOPackedDataId, state.AoPackedData);
                    graphContext.cmd.SetComputeTextureParam(state.Upsample, state.UpsampleKernel, OcclusionTextureId, state.FinalAO);
                    graphContext.cmd.SetComputeTextureParam(state.Upsample, state.UpsampleKernel, DepthPyramidId, state.DepthPyramid);
                    // Each thread writes 2*p and 2*p-1. Include the final half-grid
                    // point so the last row/column is covered at every resolution.
                    graphContext.cmd.DispatchCompute(state.Upsample, state.UpsampleKernel, DivRoundUp(state.FullWidth / 2 + 1, TileSize), DivRoundUp(state.FullHeight / 2 + 1, TileSize), 1);
                }
                else
                {
                    PushAOParameters(graphContext.cmd, state.Denoise, state.AoParameters);
                    graphContext.cmd.SetComputeTextureParam(state.Denoise, state.DenoiseKernel, AOPackedDataId, state.AoPackedData);
                    graphContext.cmd.SetComputeTextureParam(state.Denoise, state.DenoiseKernel, OcclusionTextureId, state.FinalAO);
                    graphContext.cmd.DispatchCompute(state.Denoise, state.DenoiseKernel, DivRoundUp(state.AoWidth, TileSize), DivRoundUp(state.AoHeight, TileSize), 1);
                }

                graphContext.cmd.SetGlobalVector(AmbientOcclusionParamId, state.AmbientOcclusionParam);
                if (state.GradientIntensity > 0f)
                    graphContext.cmd.SetGlobalTexture(GradientTextureId, new RenderTargetIdentifier(state.GradientTexture));
                graphContext.cmd.SetGlobalFloat(GradientIntensityId, state.GradientIntensity);
            }, _profilingSampler);
        }

        private ShaderVariablesAmbientOcclusion PrepareVariables(Camera camera, int width, int height,
            float resolutionScale, Vector4 depthMipOffsets)
        {
            float fovRad = camera.fieldOfView * Mathf.Deg2Rad;
            float invHalfTanFov = 1.0f / Mathf.Tan(fovRad * 0.5f);

            float scaleFactor = (float)width * height / (540.0f * 960.0f);
            float radiusInPixels = Mathf.Max(16.0f, _settings.MaximumRadiusInPixels * Mathf.Sqrt(scaleFactor));
            float blurTolerance = 1.0f - _settings.BlurSharpness;
            blurTolerance = -2.5f + blurTolerance * (0.25f + 2.5f);
            float bilateralTolerance = 1.0f - Mathf.Pow(10.0f, blurTolerance) * resolutionScale;
            bilateralTolerance *= bilateralTolerance;
            const float upsampleToleranceValue = 1e-7f;
            const float noiseFilterWeight = 1.0f / (1.0f + upsampleToleranceValue);
            float aspectRatio = (float)height / width;

            return new ShaderVariablesAmbientOcclusion()
            {
                BufferSize = new Vector4(width, height, 1.0f / width, 1.0f / height),
                Params0 = new Vector4(
                    Mathf.Clamp(_settings.Thickness * _settings.Thickness, 0.0f, 0.99f),
                    height * invHalfTanFov * 0.25f,
                    _settings.Radius,
                    _settings.StepCount),
                Params1 = new Vector4(
                    _settings.Intensity,
                    1.0f / (_settings.Radius * _settings.Radius),
                    0f, 0f),
                Params2 = new Vector4(
                    _settings.DirectionCount,
                    resolutionScale,
                    1.0f / (_settings.StepCount + 1.0f),
                    radiusInPixels),
                Params3 = new Vector4(
                    bilateralTolerance,
                    upsampleToleranceValue,
                    noiseFilterWeight, 0f),
                Params4 = new Vector4(
                    0f, 0f, 0f,
                    _settings.SpatialBilateralAggressiveness * 15.0f),
                FirstTwoDepthMipOffsets = depthMipOffsets,
                DepthToViewParams = new Vector4(
                    2.0f / (invHalfTanFov * aspectRatio * width),
                    2.0f / (invHalfTanFov * height),
                    1.0f / (invHalfTanFov * aspectRatio),
                    1.0f / invHalfTanFov)
            };
        }

        private static void PushAOParameters(
            UnsafeCommandBuffer cmd,
            ComputeShader compute,
            in ShaderVariablesAmbientOcclusion variables)
        {
            cmd.SetComputeVectorParam(compute, AOBufferSizeId, variables.BufferSize);
            cmd.SetComputeVectorParam(compute, AOParams0Id, variables.Params0);
            cmd.SetComputeVectorParam(compute, AOParams1Id, variables.Params1);
            cmd.SetComputeVectorParam(compute, AOParams2Id, variables.Params2);
            cmd.SetComputeVectorParam(compute, AOParams3Id, variables.Params3);
            cmd.SetComputeVectorParam(compute, AOParams4Id, variables.Params4);
            cmd.SetComputeVectorParam(compute, FirstTwoDepthMipOffsetsId, variables.FirstTwoDepthMipOffsets);
            cmd.SetComputeVectorParam(compute, AODepthToViewParamsId, variables.DepthToViewParams);
        }

        private static void SetKeyword(ComputeShader compute, string keyword, bool enabled)
        {
            if (enabled)
                compute.EnableKeyword(keyword);
            else
                compute.DisableKeyword(keyword);
        }

        private static int DivRoundUp(int value, int divisor)
        {
            return (value + divisor - 1) / divisor;
        }

    }
}
