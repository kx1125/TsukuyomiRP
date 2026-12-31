using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    public enum TsukuyomiSsgiSampling
    {
        ScrambledSobol = 1,
        AdaptiveSobol = 2
    }

    [Serializable, InjectionPoint(InjectionPoint.BeforeOpaque)]
    public sealed class SsgiPass : RenderPassDefinition
    {
        public SsgiPass() => InjectionPoint = InjectionPoint.BeforeOpaque;
        public override string Name => "Ssgi";

        public bool SsgiHalfResolution = true;

        [Tooltip("Scrambled Sobol uses one direction per receiver. Adaptive adds a second direction for unstable samples with valid history.")]
        public TsukuyomiSsgiSampling SsgiSampling = TsukuyomiSsgiSampling.ScrambledSobol;

        [Range(0.0f, 0.5f)]
        public float SsgiDepthBufferThickness = 0.1f;

        [Range(1, 256)]
        public int SsgiMaxRaySteps = 64;

        public TsukuyomiSsgiRayMissFallback SsgiRayMissFallback = TsukuyomiSsgiRayMissFallback.ReflectionProbesAndSky;

        public bool SsgiEnableProbeVolumes = true;

        public bool SsgiDenoise = true;

        [Range(0.001f, 10.0f)]
        public float SsgiDenoiserRadius = 0.6f;

        public bool SsgiSecondDenoiser;

        public bool SsgiHalfResolutionDenoiser = true;

        public override IRenderPassRuntime CreateRuntime() => new TsukuyomiScreenSpaceGlobalIlluminationPass(this);
    }

    // Only shader identifiers and the profiling sampler are shared. Camera histories belong to the pass instance.
    [Serializable, Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed class TsukuyomiScreenSpaceGlobalIlluminationPass : UnsafePass
    {
        private readonly SsgiPass _defaults;
        private readonly TsukuyomiScreenSpaceGlobalIlluminationRestorePass _restore = new();
        private readonly TsukuyomiScreenSpaceGlobalIlluminationDebugPass _debug;
        private bool _prepared;
        private bool _paired;
        private readonly TsukuyomiSsgiCapturePass _afterSky = new();

        public TsukuyomiScreenSpaceGlobalIlluminationPass(SsgiPass settings)
        {
            _defaults = settings;
            _debug = new TsukuyomiScreenSpaceGlobalIlluminationDebugPass(() => _prepared && _settings.DebugOutput);
        }

        public override void Build(PassPlanBuilder plan)
        {
            var main = plan.Add(this, RenderPassEvent.AfterRenderingPrePasses + 4, () => _prepared);
            DepthPyramidDependency.Require(plan, main);
            plan.After(plan.Add(_afterSky, RenderPassEvent.AfterRenderingSkybox + 1,
                () => _prepared && _paired), main);
            plan.After(plan.Add(_restore, RenderPassEvent.BeforeRenderingTransparents, () => _prepared), main);
            plan.After(plan.Add(_debug, RenderPassEvent.BeforeRenderingPostProcessing, () => _debug.Prepared), main);
        }

        public override void PrepareRecording(in PassCameraContext context, ref RenderingData data)
        {
            _prepared = context.AllowsPostProcessing && !context.Deferred
                && Configure(_defaults, context.Volumes?.GetComponent<TsukuyomiScreenSpaceGlobalIlluminationVolume>(), ref data);
            if (!_prepared)
                ClearGlobals();
        }

        public override void Deactivate(Camera camera)
        {
            _prepared = false;
            ClearGlobals();
        }

        private readonly object _historyOwner = new();
        private readonly System.Collections.Generic.Dictionary<Camera, TsukuyomiScreenSpaceGlobalIlluminationHistory> _ownedHistories = new();

        public override void ReleaseCamera(Camera camera)
        {
            if (!ReferenceEquals(camera, null) && _ownedHistories.Remove(camera, out var history))
                history.ReleaseOwner(_historyOwner);
        }

        public override void Dispose()
        {
            foreach (var history in _ownedHistories.Values)
                history.ReleaseOwner(_historyOwner);

            _ownedHistories.Clear();
        }

        private const int TileSize = 8;
        private const string KeywordName = "_TSUKUYOMI_SCREEN_SPACE_GLOBAL_ILLUMINATION";

        private static readonly int CameraDepthTextureId = Shader.PropertyToID("_CameraDepthTexture");
        private static readonly int CameraNormalsTextureId = Shader.PropertyToID("_CameraNormalsTexture");
        private static readonly int MotionVectorTextureId = Shader.PropertyToID("_MotionVectorTexture");
        private static readonly int DepthPyramidId = Shader.PropertyToID("_DepthPyramid");
        private static readonly int DepthPyramidMipLevelOffsetsId = Shader.PropertyToID("_DepthPyramidMipLevelOffsets");
        private static readonly int HistoryColorTextureId = Shader.PropertyToID("_HistoryColorTexture");
        private static readonly int RecoverSurfaceHistoryId = Shader.PropertyToID("_SsgiRecoverSurfaceHistory");
        private static readonly int SkipOccludedCellsId = Shader.PropertyToID("_SsgiSkipOccludedCells");
        private static readonly int HistoryColorHalfTextureId = Shader.PropertyToID("_HistoryColorHalfTexture");
        private static readonly int HistoryColorHalfTextureRwId = Shader.PropertyToID("_HistoryColorHalfTextureRW");
        private static readonly int HistoryDepthTextureId = Shader.PropertyToID("_HistoryDepthTexture");
        private static readonly int HistoryNormalTextureId = Shader.PropertyToID("_HistoryNormalTexture");
        private static readonly int OutputNormalHistoryRwId = Shader.PropertyToID("_OutputNormalHistoryRW");
        private static readonly int HitPointTextureId = Shader.PropertyToID("_IndirectDiffuseHitPointTexture");
        private static readonly int HitPointTextureRwId = Shader.PropertyToID("_IndirectDiffuseHitPointTextureRW");
        private static readonly int IndirectDiffuseTextureRwId = Shader.PropertyToID("_IndirectDiffuseTextureRW");
        private static readonly int InputIndirectDiffuseTextureId = Shader.PropertyToID("_InputIndirectDiffuseTexture");
        private static readonly int HistoryIndirectDiffuseTextureId = Shader.PropertyToID("_HistoryIndirectDiffuseTexture");
        private static readonly int OutputIndirectDiffuseHistoryRwId = Shader.PropertyToID("_OutputIndirectDiffuseHistoryRW");
        private static readonly int OutputIndirectDiffuseTextureRwId = Shader.PropertyToID("_OutputIndirectDiffuseTextureRW");
        private static readonly int HistoryValidationTextureId = Shader.PropertyToID("_HistoryValidationTexture");
        private static readonly int HistoryValidationTextureRwId = Shader.PropertyToID("_HistoryValidationTextureRW");
        private static readonly int FullResolutionId = Shader.PropertyToID("_FullResolution");
        private static readonly int OutputResolutionId = Shader.PropertyToID("_OutputResolution");
        private static readonly int InputResolutionId = Shader.PropertyToID("_InputResolution");
        private static readonly int SignalResolutionId = Shader.PropertyToID("_SignalResolution");
        private static readonly int ViewProjectionId = Shader.PropertyToID("_SsgiViewProjection");
        private static readonly int InverseViewProjectionId = Shader.PropertyToID("_SsgiInverseViewProjection");
        private static readonly int FilteredInputId = Shader.PropertyToID("_SsgiFilteredInput");
        private static readonly int TurnSourceId = Shader.PropertyToID("_SsgiTurnSource");
        private static readonly int TurnOutputId = Shader.PropertyToID("_SsgiTurnOutput");
        private static readonly int TurnProjectionId = Shader.PropertyToID("_SsgiTurnFromCurrent");
        private static readonly int TurnExposureId = Shader.PropertyToID("_SsgiTurnExposure");
        private static readonly int PreviousClipId = Shader.PropertyToID("_SsgiPreviousClipFromCurrent");
        private static readonly int PreviousInverseViewProjectionId = Shader.PropertyToID("_SsgiPreviousInverseViewProjection");
        private static readonly int JitterDeltaId = Shader.PropertyToID("_SsgiJitterDelta");
        private static readonly int AmbientProbeDataId = Shader.PropertyToID("_SsgiAmbientProbeData");
        private static readonly int RayMarchingStepsId = Shader.PropertyToID("_RayMarchingSteps");
        private static readonly int RayMarchingThicknessScaleId = Shader.PropertyToID("_RayMarchingThicknessScale");
        private static readonly int RayMarchingThicknessBiasId = Shader.PropertyToID("_RayMarchingThicknessBias");
        private static readonly int RayMarchingFallbackHierarchyId = Shader.PropertyToID("_RayMarchingFallbackHierarchy");
        private static readonly int IndirectDiffuseFrameIndexId = Shader.PropertyToID("_IndirectDiffuseFrameIndex");
        private static readonly int EnableProbeVolumesId = Shader.PropertyToID("_SsgiEnableProbeVolumes");
        private static readonly int HistoryExposureId = Shader.PropertyToID("_TsukuyomiHistoryExposure");
        private static readonly int SourceHistoryValidId = Shader.PropertyToID("_SsgiSourceHistoryValid");
        private static readonly int PreExposureId = Shader.PropertyToID("_SsgiPreExposure");
        private static readonly int HistoryValidId = Shader.PropertyToID("_HistoryValid");
        private static readonly int DenoiserRadiusId = Shader.PropertyToID("_DenoiserRadius");
        private static readonly int GlobalTextureId = Shader.PropertyToID("_TsukuyomiScreenSpaceGlobalIlluminationTexture");

        private static GlobalKeyword s_GlobalKeyword;
        private static bool s_KeywordInitialized;

        [Read(BuiltinTexture.CameraDepthTexture)]
        public TextureSlot depth = TextureSlot.Read("Depth", BuiltinTexture.CameraDepthTexture);

        [Read(BuiltinTexture.CameraNormals)]
        public TextureSlot normals = TextureSlot.Read("Normals", BuiltinTexture.CameraNormals);

        [Read(BuiltinTexture.MotionVectorColor)]
        public TextureSlot motionVectors = TextureSlot.Read("Motion Vectors", BuiltinTexture.MotionVectorColor);

        private static readonly ProfilingSampler _profilingSampler = new("Tsukuyomi Screen Space Global Illumination");
        private TsukuyomiScreenSpaceGlobalIlluminationResolvedSettings _settings;
        private ComputeShader _traceCompute;
        private ComputeShader _temporalCompute;
        private ComputeShader _denoiserCompute;
        private ComputeShader _upsampleCompute;
        private int _downsampleHistoryKernel = -1;
        private int _traceKernel = -1;
        private int _reprojectKernel = -1;
        private int _copyNormalsKernel = -1;
        private int _validateHistoryKernel = -1;
        private static readonly int PairedInputId = Shader.PropertyToID("_SsgiPairedInput");
        private static readonly int PreviousSignalId = Shader.PropertyToID("_SsgiPreviousSignal");
        private static readonly int RefineId = Shader.PropertyToID("_SsgiRefine");
        private int _temporalKernel = -1;
        private int _spatialKernel = -1;
        private int _upsampleKernel = -1;

        public override void CollectTextureSlots(System.Collections.Generic.List<TextureSlot> slots)
        {
            slots.Add(depth);
            slots.Add(normals);
            slots.Add(motionVectors);
        }

        public override string Name => "Screen Space Global Illumination";
        internal static GlobalKeyword GlobalKeyword => s_GlobalKeyword;

        public override void Initialize()
        {
            if (s_KeywordInitialized)
                return;
            s_GlobalKeyword = UnityEngine.Rendering.GlobalKeyword.Create(KeywordName);
            s_KeywordInitialized = true;
        }

        private static void ClearGlobals()
        {
            Shader.DisableKeyword(KeywordName);
            Shader.SetGlobalTexture(GlobalTextureId, Texture2D.blackTexture);
        }

        private bool Configure(
            SsgiPass profile,
            TsukuyomiScreenSpaceGlobalIlluminationVolume volume,
            ref RenderingData renderingData)
        {
            if (profile == null || !SystemInfo.supportsComputeShaders || !IsSupportedCamera(ref renderingData))
                return false;

            _settings = TsukuyomiScreenSpaceGlobalIlluminationResolvedSettings.From(profile, volume);
            if (!_settings.IsActive)
                return false;

            if (!TsukuyomiRenderPipelineResourcesProvider.TryGet(out TsukuyomiRenderPipelineResources resources))
                return false;

            _traceCompute = resources.SsgiTraceComputeShader;
            _temporalCompute = resources.SsgiTemporalComputeShader;
            _denoiserCompute = resources.SsgiDiffuseDenoiserComputeShader;
            _upsampleCompute = resources.SsgiBilateralUpsampleComputeShader;
            if (_traceCompute == null || _temporalCompute == null || _denoiserCompute == null || _upsampleCompute == null)
            {
                Debug.LogError("Tsukuyomi SSGI requires trace, temporal, diffuse denoiser, and bilateral upsample compute shaders in TsukuyomiRenderPipelineResources.");
                return false;
            }

            _downsampleHistoryKernel = _traceCompute.FindKernel("DownsampleHistoryColor");
            _traceKernel = _traceCompute.FindKernel("TraceGlobalIllumination");
            _reprojectKernel = _traceCompute.FindKernel("ReprojectGlobalIllumination");
            _copyNormalsKernel = _temporalCompute.FindKernel("CopyNormals");
            _validateHistoryKernel = _temporalCompute.FindKernel("ValidateHistory");
            _temporalKernel = _temporalCompute.FindKernel("ReconstructDiffuse");
            _spatialKernel = _denoiserCompute.FindKernel("SpatialDenoise");
            _upsampleKernel = _upsampleCompute.FindKernel("BilateralUpsample");

            _paired = CanCapturePairedHistory(ref renderingData);
            if (!_paired)
                renderingData.cameraData.historyManager?.RequestAccess<RawColorHistory>();
            renderingData.cameraData.historyManager?.RequestAccess<RawDepthHistory>();
            renderingData.cameraData.historyManager?.RequestAccess<TsukuyomiScreenSpaceGlobalIlluminationHistory>();
            return KernelsAreValid();
        }

        private static bool CanCapturePairedHistory(ref RenderingData data)
        {
            var camera = data.cameraData;
            var desc = camera.cameraTargetDescriptor;
            if (camera.renderType != CameraRenderType.Base || desc.useDynamicScale || desc.msaaSamples != 1 ||
                desc.dimension != TextureDimension.Tex2D || desc.volumeDepth != 1 || camera.camera.allowDynamicResolution ||
                QualitySettings.activeColorSpace != ColorSpace.Linear ||
                (camera.camera.TryGetComponent<UniversalAdditionalCameraData>(out var extra) && extra.cameraStack?.Count > 0))
                return false;

            if (camera.camera.orthographic || camera.camera.clearFlags != CameraClearFlags.Skybox ||
                (RenderSettings.skybox == null && (!camera.camera.TryGetComponent<Skybox>(out var sky) || !sky.enabled || sky.material == null)) ||
                !SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.LoadStore))
                return false;
            return desc.graphicsFormat == GraphicsFormat.B10G11R11_UFloatPack32 ||
                   desc.graphicsFormat == GraphicsFormat.R16G16B16A16_SFloat;
        }

        public override bool IsActive(in FrameContext frame)
        {
            return base.IsActive(frame) && _prepared && _settings.IsActive && KernelsAreValid();
        }

        private sealed class RenderData
        {
            public TextureHandle CameraDepth;
            public TextureHandle CameraNormals;
            public TextureHandle MotionVectorTexture;
            public TextureHandle DepthPyramid;
            public BufferHandle DepthPyramidOffsets;
            public Matrix4x4 ViewProjection;
            public Matrix4x4 InverseViewProjection;
            public bool SourceHistoryValid;
            public float PreExposure;
            public bool HistoryValid;
            public float HistoryExposure;
            public Matrix4x4 PreviousClipFromCurrent;
            public Matrix4x4 PreviousInverseViewProjection;
            public Vector2 JitterDeltaUv;
            public TextureHandle HistoryColor;
            public TextureHandle HistoryDepth;
            public TextureHandle PreviousNormalHistory;
            public TextureHandle CurrentNormalHistory;
            public TextureHandle TurnSnapshot;
            public Matrix4x4 TurnFromCurrent;
            public float TurnExposure;
            public bool SaveTurn;
            public int TurnKernel;
            public TextureHandle PreviousGi0;
            public TextureHandle CurrentGi0;
            public TextureHandle PreviousGi1;
            public TextureHandle CurrentGi1;
            public TextureHandle HistoryColorHalf;
            public TextureHandle HitPoint;
            public TextureHandle RawIndirectDiffuse;
            public TextureHandle HistoryValidation;
            public TextureHandle Spatial0;
            public TextureHandle Spatial1;
            public TextureHandle Signal;
            public bool RequiresUpsample;
            public TextureHandle FinalIndirectDiffuse;
            public ComputeShader TraceCompute;
            public ComputeShader TemporalCompute;
            public ComputeShader DenoiserCompute;
            public ComputeShader UpsampleCompute;
            public bool DepthAwareColor;
            public int DownsampleHistoryKernel;
            public int TraceKernel;
            public int ReprojectKernel;
            public int CopyNormalsKernel;
            public int ValidateHistoryKernel;
            public int TemporalKernel;
            public int SpatialKernel;
            public int UpsampleKernel;
            public TsukuyomiScreenSpaceGlobalIlluminationResolvedSettings Settings;
            public Vector4 FullResolution;
            public Vector4 TraceResolution;
            public Vector4 SpatialResolution;
            public Vector4 HalfColorResolution;
            public readonly Vector4[] AmbientProbeData = new Vector4[7];
            public float ThicknessScale;
            public float ThicknessBias;
            public int FrameIndex;
        }

        public override void CollectResourceRequirements(in FrameContext frame, in ResourceRequirementCollector requirements)
        {
            if (_prepared && IsActive(frame) && !frame.CameraData.isPreviewCamera && frame.CameraData.historyManager != null)
                requirements.RequireDepthPyramid();
        }

        public override void Record(in UnsafePassContext context)
        {
            var passData = context.GetOrCreateData<RenderData>();
            var graphResources = context.GraphResources;
            if (!_settings.IsActive || context.CameraData.historyManager == null)
                return;

            TextureHandle cameraDepth = context.GetTexture(depth);
            TextureHandle cameraNormals = context.GetTexture(normals);
            TextureHandle motionVectorTexture = context.GetTexture(motionVectors);
            if (!cameraDepth.IsValid() || !cameraNormals.IsValid() || !motionVectorTexture.IsValid())
                return;

            RenderTextureDescriptor cameraDescriptor = context.CameraData.cameraTargetDescriptor;
            TextureHandle depthPyramid = context.GetTexture(
                TsukuyomiDepthPyramidResources.CreateDepthPyramidSlot(cameraDescriptor, ResourceAccess.Read));
            BufferHandle depthPyramidOffsets = context.GetBuffer(
                TsukuyomiDepthPyramidResources.CreateDepthPyramidMipLevelOffsetsBufferSlot(ResourceAccess.Read));
            if (!depthPyramid.IsValid() || !depthPyramidOffsets.IsValid())
                return;

            int fullWidth = Mathf.Max(1, cameraDescriptor.width);
            int fullHeight = Mathf.Max(1, cameraDescriptor.height);
            int halfWidth = (fullWidth + 1) / 2;
            int halfHeight = (fullHeight + 1) / 2;
            int traceWidth = _settings.HalfResolution ? halfWidth : fullWidth;
            int traceHeight = _settings.HalfResolution ? halfHeight : fullHeight;
            int spatialWidth = _settings.HalfResolutionDenoiser ? halfWidth : traceWidth;
            int spatialHeight = _settings.HalfResolutionDenoiser ? halfHeight : traceHeight;

            Matrix4x4 jitteredGpuProjection = GL.GetGPUProjectionMatrix(context.CameraData.GetProjectionMatrix(), true);
            var temporal = TsukuyomiTemporalData.Read(context.FrameData);
            Matrix4x4 viewProjection = jitteredGpuProjection * context.CameraData.GetViewMatrix();
            passData.InverseViewProjection = viewProjection.inverse;
            Vector2 currentJitterUv = temporal.JitterUv;
            UniversalCameraHistory historyManager = context.CameraData.historyManager;
            RawDepthHistory rawDepthHistory = historyManager.GetHistoryForRead<RawDepthHistory>();
            TsukuyomiScreenSpaceGlobalIlluminationHistory ssgiHistory =
                historyManager.GetHistoryForWrite<TsukuyomiScreenSpaceGlobalIlluminationHistory>();
            if (ssgiHistory == null)
                return;
            ssgiHistory.BindOwner(_historyOwner);
            _ownedHistories[context.CameraData.camera] = ssgiHistory;

            RTHandle previousRawDepth = rawDepthHistory?.GetPreviousTexture();
            bool historyValid = ssgiHistory.Update(
                cameraDescriptor,
                traceWidth,
                traceHeight,
                spatialWidth,
                spatialHeight,
                _settings,
                viewProjection,
                currentJitterUv,
                context.CameraData,
                _paired);
            historyValid &= previousRawDepth != null && !temporal.ResetHistory;
            passData.PreviousInverseViewProjection = ssgiHistory.PreviousViewProjection.inverse;
            passData.PreviousClipFromCurrent = ssgiHistory.PreviousViewProjection * passData.InverseViewProjection;
            passData.JitterDeltaUv = ssgiHistory.PreviousJitterUv - currentJitterUv;

            TextureHandle historyColor;
            if (_paired)
            {
                var stamp = ssgiHistory.CaptureStamp;
                historyValid &= stamp.Frame == Time.frameCount - 1 && stamp.PreExposure > 0f &&
                    Mathf.Approximately(stamp.PreExposure, temporal.PreviousPreExposure);
                // The graph orders this read before the same texture is overwritten.
                var target = context.RenderGraph.ImportTexture(ssgiHistory.Color);
                var copy = context.FrameData.GetOrCreate<TsukuyomiSsgiCapturePass.Destination>();
                copy.Pack = _traceCompute;
                copy.Target = target;
                copy.Stamp = stamp;
                copy.PreExposure = temporal.PreExposure;
                historyColor = historyValid ? target : context.RenderGraph.defaultResources.blackTexture;
                graphResources.UseTexture(historyColor, AccessFlags.Read);
            }
            else
            {
                RTHandle colorSource = historyManager.GetHistoryForRead<RawColorHistory>()?.GetPreviousTexture();
                historyValid &= colorSource != null;
                historyColor = colorSource != null
                    ? graphResources.ImportTexture(colorSource, AccessFlags.Read)
                    : graphResources.UseTexture(context.RenderGraph.defaultResources.blackTexture, AccessFlags.Read);
            }
            TextureHandle historyDepth = previousRawDepth != null
                ? graphResources.ImportTexture(previousRawDepth, AccessFlags.Read)
                : graphResources.UseTexture(cameraDepth, AccessFlags.Read);
            var normalHistory = HistoryTextureHelper.ImportPair(graphResources, ssgiHistory.GetPreviousNormal(), ssgiHistory.GetCurrentNormal());

            graphResources.UseTexture(cameraDepth, AccessFlags.Read);
            graphResources.UseTexture(cameraNormals, AccessFlags.Read);
            graphResources.UseTexture(motionVectorTexture, AccessFlags.Read);
            graphResources.UseTexture(depthPyramid, AccessFlags.Read);
            graphResources.UseBuffer(depthPyramidOffsets, AccessFlags.Read);

            passData.TraceCompute = _traceCompute;
            passData.TemporalCompute = _temporalCompute;
            passData.CopyNormalsKernel = _copyNormalsKernel;
            passData.ValidateHistoryKernel = _validateHistoryKernel;
            TsukuyomiScreenSpaceGlobalIlluminationResolvedSettings settings = _settings;
            passData.FullResolution = ResolutionVector(fullWidth, fullHeight);
            passData.TraceResolution = ResolutionVector(traceWidth, traceHeight);
            float near = context.CameraData.camera.nearClipPlane;
            float far = context.CameraData.camera.farClipPlane;
            float thicknessScale = 1.0f / (1.0f + settings.DepthBufferThickness);
            passData.ThicknessBias = -near / Mathf.Max(0.0001f, far - near)
                * (settings.DepthBufferThickness * thicknessScale);
            passData.FrameIndex = Time.frameCount & 15;

            passData.CameraDepth = cameraDepth;
            passData.CameraNormals = cameraNormals;
            passData.MotionVectorTexture = motionVectorTexture;
            passData.DepthPyramid = depthPyramid;
            passData.DepthPyramidOffsets = depthPyramidOffsets;
            passData.ViewProjection = viewProjection;
            passData.SourceHistoryValid = historyValid;
            passData.PreExposure = temporal.PreExposure;
            passData.HistoryValid = historyValid;
            passData.HistoryExposure = temporal.HistoryColorScale;
            passData.HistoryColor = historyColor;
            passData.HistoryDepth = historyDepth;
            passData.PreviousNormalHistory = normalHistory.Previous;
            passData.CurrentNormalHistory = normalHistory.Current;
            passData.Settings = settings;
            passData.ThicknessScale = thicknessScale;

            passData.HistoryValid &= temporal.CanAccumulate;
            var turnAction = ssgiHistory.UpdateTurn(cameraDescriptor, traceWidth, traceHeight, temporal,
                passData.HistoryValid && _settings.Denoise,
                out var turnProjection, out float turnExposure);
            passData.TurnSnapshot = TextureHandle.nullHandle;
            if (turnAction != TsukuyomiScreenSpaceGlobalIlluminationHistory.TurnAction.None)
            {
                bool save = turnAction == TsukuyomiScreenSpaceGlobalIlluminationHistory.TurnAction.Save;
                passData.TurnSnapshot = graphResources.ImportTexture(ssgiHistory.TurnSnapshot, save ? AccessFlags.Write : AccessFlags.Read);
                passData.SaveTurn = save;
                passData.TurnKernel = _temporalCompute.FindKernel(save ? "SaveTurn" : "ReconstructReturn");
                passData.TurnFromCurrent = turnProjection * passData.InverseViewProjection;
                passData.TurnExposure = turnExposure;
            }

            var gi0History = HistoryTextureHelper.ImportPair(graphResources, ssgiHistory.GetPreviousGi0(), ssgiHistory.GetCurrentGi0());
            var gi1History = HistoryTextureHelper.ImportPair(graphResources, ssgiHistory.GetPreviousGi1(), ssgiHistory.GetCurrentGi1());

            GraphicsFormat giFormat = SystemInfo.IsFormatSupported(
                GraphicsFormat.B10G11R11_UFloatPack32,
                GraphicsFormatUsage.LoadStore)
                ? GraphicsFormat.B10G11R11_UFloatPack32
                : GraphicsFormat.R16G16B16A16_SFloat;
            // Only the paired filter needs alpha. The resolved GI format stays unchanged.
            passData.DepthAwareColor = _paired;
            TextureHandle historyColorHalf = graphResources.CreateTexture(TextureDescriptors.Color2D(
                halfWidth,
                halfHeight,
                passData.DepthAwareColor ? GraphicsFormat.R16G16B16A16_SFloat : giFormat,
                "_TsukuyomiSsgiHistoryColorHalf",
                FilterMode.Bilinear, randomWrite: true), AccessFlags.ReadWrite);
            TextureHandle hitPoint = graphResources.CreateTexture(TextureDescriptors.Color2D(
                traceWidth,
                traceHeight,
                GraphicsFormat.R16G16_SFloat,
                "_TsukuyomiSsgiHitPoint",
                FilterMode.Point, randomWrite: true), AccessFlags.ReadWrite);
            TextureHandle rawIndirectDiffuse = graphResources.CreateTexture(TextureDescriptors.Color2D(
                traceWidth,
                traceHeight,
                giFormat,
                "_TsukuyomiSsgiRawIndirectDiffuse",
                FilterMode.Bilinear, randomWrite: true), AccessFlags.ReadWrite);
            TextureHandle historyValidation = TextureHandle.nullHandle;
            TextureHandle spatial0 = TextureHandle.nullHandle;
            TextureHandle spatial1 = TextureHandle.nullHandle;
            TextureHandle signal = rawIndirectDiffuse;
            if (_settings.Denoise)
            {
                historyValidation = graphResources.CreateTexture(TextureDescriptors.Color2D(
                    fullWidth, fullHeight, GraphicsFormat.R8_UInt, "_TsukuyomiSsgiHistoryValidation",
                    randomWrite: true), AccessFlags.ReadWrite);
                var spatialDesc = TextureDescriptors.Color2D(spatialWidth, spatialHeight, giFormat,
                    "_TsukuyomiSsgiSpatial0", FilterMode.Bilinear, randomWrite: true);
                spatial0 = graphResources.CreateTexture(spatialDesc, AccessFlags.ReadWrite);
                if (_settings.SecondDenoiser)
                {
                    spatialDesc.name = "_TsukuyomiSsgiSpatial1";
                    spatial1 = graphResources.CreateTexture(spatialDesc, AccessFlags.ReadWrite);
                }
                signal = _settings.SecondDenoiser ? spatial1 : spatial0;
            }

            bool requiresUpsample = _settings.Denoise
                ? spatialWidth != fullWidth || spatialHeight != fullHeight
                : traceWidth != fullWidth || traceHeight != fullHeight;
            TextureHandle finalIndirectDiffuse = requiresUpsample
                ? graphResources.CreateTexture(TextureDescriptors.Color2D(
                    fullWidth,
                    fullHeight,
                    giFormat,
                    "_TsukuyomiScreenSpaceGlobalIlluminationTexture",
                    FilterMode.Bilinear, randomWrite: true), AccessFlags.Write)
                : signal;

            context.Builder.UseAllGlobalTextures(true);
            context.Builder.AllowGlobalStateModification(true);
            context.Builder.SetGlobalTextureAfterPass(finalIndirectDiffuse, GlobalTextureId);

            passData.DenoiserCompute = _denoiserCompute;
            passData.UpsampleCompute = _upsampleCompute;
            passData.DownsampleHistoryKernel = passData.DepthAwareColor
                ? _traceCompute.FindKernel("DownsamplePairedHistory")
                : _downsampleHistoryKernel;
            passData.TraceKernel = passData.DepthAwareColor
                ? _traceCompute.FindKernel("TracePairedHistory")
                : _traceKernel;
            passData.ReprojectKernel = passData.DepthAwareColor
                ? _traceCompute.FindKernel("ReprojectPairedHistory")
                : _reprojectKernel;
            passData.TemporalKernel = _temporalKernel;
            passData.SpatialKernel = _spatialKernel;
            passData.UpsampleKernel = _upsampleKernel;
            passData.SpatialResolution = ResolutionVector(spatialWidth, spatialHeight);
            passData.HalfColorResolution = ResolutionVector(halfWidth, halfHeight);
            FillAmbientProbeData(RenderSettings.ambientProbe, passData.AmbientProbeData);
            passData.PreviousGi0 = gi0History.Previous;
            passData.CurrentGi0 = gi0History.Current;
            passData.PreviousGi1 = gi1History.Previous;
            passData.CurrentGi1 = gi1History.Current;
            passData.HistoryColorHalf = historyColorHalf;
            passData.HitPoint = hitPoint;
            passData.RawIndirectDiffuse = rawIndirectDiffuse;
            passData.HistoryValidation = historyValidation;
            passData.Spatial0 = spatial0;
            passData.Spatial1 = spatial1;
            passData.Signal = signal;
            passData.RequiresUpsample = requiresUpsample;
            passData.FinalIndirectDiffuse = finalIndirectDiffuse;

            context.SetRenderFunc(passData, static (state, graphContext) =>
            {
                graphContext.cmd.SetKeyword(s_GlobalKeyword, true);

                SetResolution(graphContext.cmd, state.TraceCompute, state.FullResolution, state.HalfColorResolution);
                graphContext.cmd.SetComputeFloatParam(state.TraceCompute, HistoryExposureId, state.HistoryExposure);
                graphContext.cmd.SetComputeIntParam(state.TraceCompute, SourceHistoryValidId, state.SourceHistoryValid ? 1 : 0);
                if (state.DepthAwareColor)
                {
                    graphContext.cmd.SetComputeIntParam(state.TraceCompute, RecoverSurfaceHistoryId, state.Settings.RecoverSurfaceHistory ? 1 : 0);
                    graphContext.cmd.SetComputeIntParam(state.TraceCompute, SkipOccludedCellsId, state.Settings.SkipOccludedCells ? 1 : 0);
                    graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.ReprojectKernel, HistoryColorTextureId, state.HistoryColor);
                }
                graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.DownsampleHistoryKernel, HistoryColorTextureId, state.HistoryColor);
                graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.DownsampleHistoryKernel, HistoryColorHalfTextureRwId, state.HistoryColorHalf);
                Dispatch(graphContext.cmd, state.TraceCompute, state.DownsampleHistoryKernel, state.HalfColorResolution);

                PrepareTrace(graphContext.cmd, state);
                graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.TraceKernel, CameraNormalsTextureId, state.CameraNormals);
                graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.TraceKernel, DepthPyramidId, state.DepthPyramid);
                graphContext.cmd.SetComputeBufferParam(state.TraceCompute, state.TraceKernel, DepthPyramidMipLevelOffsetsId, state.DepthPyramidOffsets);
                graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.TraceKernel, HitPointTextureRwId, state.HitPoint);
                Dispatch(graphContext.cmd, state.TraceCompute, state.TraceKernel, state.TraceResolution);

                graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.ReprojectKernel, CameraNormalsTextureId, state.CameraNormals);
                graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.ReprojectKernel, MotionVectorTextureId, state.MotionVectorTexture);
                graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.ReprojectKernel, DepthPyramidId, state.DepthPyramid);
                if (!state.DepthAwareColor)
                    graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.ReprojectKernel, HistoryDepthTextureId, state.HistoryDepth);
                graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.ReprojectKernel, HistoryColorHalfTextureId, state.HistoryColorHalf);
                graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.ReprojectKernel, HitPointTextureId, state.HitPoint);
                graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.ReprojectKernel, IndirectDiffuseTextureRwId, state.RawIndirectDiffuse);
                bool refine = state.Settings.Sampling == TsukuyomiSsgiSampling.AdaptiveSobol &&
                    state.Settings.Denoise && state.HistoryValid;
                graphContext.cmd.SetComputeMatrixParam(state.TraceCompute, PreviousClipId, state.PreviousClipFromCurrent);
                graphContext.cmd.SetComputeIntParam(state.TraceCompute, RefineId, refine ? 1 : 0);
                graphContext.cmd.SetComputeBufferParam(state.TraceCompute, state.ReprojectKernel, DepthPyramidMipLevelOffsetsId, state.DepthPyramidOffsets);
                graphContext.cmd.SetComputeTextureParam(state.TraceCompute, state.ReprojectKernel, PreviousSignalId,
                    refine ? state.PreviousGi0 : state.HistoryColorHalf);
                graphContext.cmd.SetComputeFloatParam(state.TraceCompute, PreExposureId, state.PreExposure);
                graphContext.cmd.SetComputeVectorArrayParam(state.TraceCompute, AmbientProbeDataId, state.AmbientProbeData);
                Dispatch(graphContext.cmd, state.TraceCompute, state.ReprojectKernel, state.TraceResolution);

                if (state.Settings.Denoise)
                {
                    ValidateGeometry(graphContext.cmd, state);
                    int firstKernel = PrepareTurn(graphContext.cmd, state);
                    BindSurface(graphContext.cmd, state, state.TemporalKernel);
                    graphContext.cmd.SetComputeIntParam(state.TemporalCompute, FilteredInputId, 0);
                    graphContext.cmd.SetComputeIntParam(state.TemporalCompute, PairedInputId, state.DepthAwareColor ? 1 : 0);
                    graphContext.cmd.SetComputeMatrixParam(state.TemporalCompute, PreviousClipId, state.PreviousClipFromCurrent);
                    DispatchTemporal(
                        graphContext.cmd,
                        state.TemporalCompute,
                        firstKernel,
                        state.RawIndirectDiffuse,
                        state.PreviousGi0,
                        state.CurrentGi0,
                        state.HistoryValidation,
                        state.MotionVectorTexture,
                        state.TraceResolution);
                    DispatchSpatial(
                        graphContext.cmd,
                        state.DenoiserCompute,
                        state.SpatialKernel,
                        state.CurrentGi0,
                        state.Spatial0,
                        state.CameraDepth,
                        state.CameraNormals,
                        state.FullResolution,
                        state.TraceResolution,
                        state.SpatialResolution,
                        state.Settings.DenoiserRadius);

                    if (state.Settings.SecondDenoiser)
                    {
                        graphContext.cmd.SetComputeIntParam(state.TemporalCompute, FilteredInputId, 1);

                        DispatchTemporal(
                            graphContext.cmd,
                            state.TemporalCompute,
                            state.TemporalKernel,
                            state.Spatial0,
                            state.PreviousGi1,
                            state.CurrentGi1,
                            state.HistoryValidation,
                            state.MotionVectorTexture,
                            state.SpatialResolution);
                        DispatchSpatial(
                            graphContext.cmd,
                            state.DenoiserCompute,
                            state.SpatialKernel,
                            state.CurrentGi1,
                            state.Spatial1,
                            state.CameraDepth,
                            state.CameraNormals,
                            state.FullResolution,
                            state.SpatialResolution,
                            state.SpatialResolution,
                            state.Settings.DenoiserRadius);
                    }
                }

                if (state.RequiresUpsample)
                {
                    graphContext.cmd.SetComputeVectorParam(state.UpsampleCompute, FullResolutionId, state.FullResolution);
                    graphContext.cmd.SetComputeVectorParam(state.UpsampleCompute, InputResolutionId, state.Settings.Denoise ? state.SpatialResolution : state.TraceResolution);
                    graphContext.cmd.SetComputeTextureParam(state.UpsampleCompute, state.UpsampleKernel, InputIndirectDiffuseTextureId, state.Signal);
                    graphContext.cmd.SetComputeTextureParam(state.UpsampleCompute, state.UpsampleKernel, CameraDepthTextureId, state.CameraDepth);
                    graphContext.cmd.SetComputeTextureParam(state.UpsampleCompute, state.UpsampleKernel, OutputIndirectDiffuseTextureRwId, state.FinalIndirectDiffuse);
                    Dispatch(graphContext.cmd, state.UpsampleCompute, state.UpsampleKernel, state.FullResolution);
                }
            }, _profilingSampler);
        }

        private static void BindSurface(UnsafeCommandBuffer cmd, RenderData state, int kernel)
        {
            cmd.SetComputeTextureParam(state.TemporalCompute, kernel, CameraDepthTextureId, state.CameraDepth);
            cmd.SetComputeTextureParam(state.TemporalCompute, kernel, CameraNormalsTextureId, state.CameraNormals);
        }

        private static int PrepareTurn(UnsafeCommandBuffer cmd, RenderData state)
        {
            if (!state.TurnSnapshot.IsValid())
                return state.TemporalKernel;

            var compute = state.TemporalCompute;
            int kernel = state.TurnKernel;
            if (state.SaveTurn)
            {
                cmd.SetComputeVectorParam(compute, SignalResolutionId, state.TraceResolution);
                cmd.SetComputeTextureParam(compute, kernel, HistoryIndirectDiffuseTextureId, state.PreviousGi0);
                cmd.SetComputeTextureParam(compute, kernel, HistoryNormalTextureId, state.PreviousNormalHistory);
                cmd.SetComputeTextureParam(compute, kernel, HistoryDepthTextureId, state.HistoryDepth);
                cmd.SetComputeTextureParam(compute, kernel, TurnOutputId, state.TurnSnapshot);
                Dispatch(cmd, compute, kernel, state.TraceResolution);
                return state.TemporalKernel;
            }

            cmd.SetComputeTextureParam(compute, kernel, TurnSourceId, state.TurnSnapshot);
            cmd.SetComputeMatrixParam(compute, TurnProjectionId, state.TurnFromCurrent);
            cmd.SetComputeFloatParam(compute, TurnExposureId, state.TurnExposure);
            BindSurface(cmd, state, kernel);
            return kernel;
        }

        private static void ValidateGeometry(UnsafeCommandBuffer cmd, RenderData state)
        {
            cmd.SetComputeFloatParam(state.TemporalCompute, HistoryExposureId, state.HistoryExposure);
            cmd.SetComputeVectorParam(state.TemporalCompute, FullResolutionId, state.FullResolution);
            cmd.SetComputeTextureParam(state.TemporalCompute, state.CopyNormalsKernel, CameraNormalsTextureId, state.CameraNormals);
            cmd.SetComputeTextureParam(state.TemporalCompute, state.CopyNormalsKernel, OutputNormalHistoryRwId, state.CurrentNormalHistory);
            Dispatch(cmd, state.TemporalCompute, state.CopyNormalsKernel, state.FullResolution);

            cmd.SetComputeMatrixParam(state.TemporalCompute, InverseViewProjectionId, state.InverseViewProjection);
            cmd.SetComputeMatrixParam(state.TemporalCompute, PreviousInverseViewProjectionId, state.PreviousInverseViewProjection);
            cmd.SetComputeVectorParam(state.TemporalCompute, JitterDeltaId, state.JitterDeltaUv);
            cmd.SetComputeIntParam(state.TemporalCompute, HistoryValidId, state.HistoryValid ? 1 : 0);
            cmd.SetComputeTextureParam(state.TemporalCompute, state.ValidateHistoryKernel, CameraDepthTextureId, state.CameraDepth);
            cmd.SetComputeTextureParam(state.TemporalCompute, state.ValidateHistoryKernel, CameraNormalsTextureId, state.CameraNormals);
            cmd.SetComputeTextureParam(state.TemporalCompute, state.ValidateHistoryKernel, MotionVectorTextureId, state.MotionVectorTexture);
            cmd.SetComputeTextureParam(state.TemporalCompute, state.ValidateHistoryKernel, HistoryDepthTextureId, state.HistoryDepth);
            cmd.SetComputeTextureParam(state.TemporalCompute, state.ValidateHistoryKernel, HistoryNormalTextureId, state.PreviousNormalHistory);
            cmd.SetComputeTextureParam(state.TemporalCompute, state.ValidateHistoryKernel, HistoryValidationTextureRwId, state.HistoryValidation);
            Dispatch(cmd, state.TemporalCompute, state.ValidateHistoryKernel, state.FullResolution);
        }

        private static void PrepareTrace(UnsafeCommandBuffer cmd, RenderData state)
        {
            SetTraceParameters(
                cmd,
                state.TraceCompute,
                state.FullResolution,
                state.TraceResolution,
                state.ViewProjection,
                state.InverseViewProjection,
                state.Settings,
                state.ThicknessScale,
                state.ThicknessBias,
                state.JitterDeltaUv,
                state.FrameIndex);
        }

        private bool KernelsAreValid()
        {
            return _traceCompute != null
                && _temporalCompute != null
                && _denoiserCompute != null
                && _upsampleCompute != null
                && _downsampleHistoryKernel >= 0
                && _traceKernel >= 0
                && _reprojectKernel >= 0
                && _copyNormalsKernel >= 0
                && _validateHistoryKernel >= 0
                && _temporalKernel >= 0
                && _spatialKernel >= 0
                && _upsampleKernel >= 0;
        }

        private static bool IsSupportedCamera(ref RenderingData renderingData)
        {
            CameraData cameraData = renderingData.cameraData;
            Camera camera = cameraData.camera;
            return camera != null
                && camera.cameraType == CameraType.Game
                && cameraData.renderType == CameraRenderType.Base
                && !cameraData.isPreviewCamera
                && !cameraData.xr.enabled
                && !camera.stereoEnabled;
        }

        private static Vector4 ResolutionVector(int width, int height)
        {
            return new Vector4(width, height, 1.0f / width, 1.0f / height);
        }

        private static void FillAmbientProbeData(SphericalHarmonicsL2 ambientProbe, Vector4[] data)
        {
            data[0] = new Vector4(ambientProbe[0, 3], ambientProbe[0, 1], ambientProbe[0, 2], ambientProbe[0, 0] - ambientProbe[0, 6]);
            data[1] = new Vector4(ambientProbe[1, 3], ambientProbe[1, 1], ambientProbe[1, 2], ambientProbe[1, 0] - ambientProbe[1, 6]);
            data[2] = new Vector4(ambientProbe[2, 3], ambientProbe[2, 1], ambientProbe[2, 2], ambientProbe[2, 0] - ambientProbe[2, 6]);
            data[3] = new Vector4(ambientProbe[0, 4], ambientProbe[0, 5], ambientProbe[0, 6] * 3.0f, ambientProbe[0, 7]);
            data[4] = new Vector4(ambientProbe[1, 4], ambientProbe[1, 5], ambientProbe[1, 6] * 3.0f, ambientProbe[1, 7]);
            data[5] = new Vector4(ambientProbe[2, 4], ambientProbe[2, 5], ambientProbe[2, 6] * 3.0f, ambientProbe[2, 7]);
            data[6] = new Vector4(ambientProbe[0, 8], ambientProbe[1, 8], ambientProbe[2, 8], 1.0f);
        }

        private static void SetResolution(UnsafeCommandBuffer cmd, ComputeShader compute, Vector4 fullResolution, Vector4 outputResolution)
        {
            cmd.SetComputeVectorParam(compute, FullResolutionId, fullResolution);
            cmd.SetComputeVectorParam(compute, OutputResolutionId, outputResolution);
        }

        private static void SetTraceParameters(
            UnsafeCommandBuffer cmd,
            ComputeShader compute,
            Vector4 fullResolution,
            Vector4 outputResolution,
            Matrix4x4 viewProjection,
            Matrix4x4 inverseViewProjection,
            TsukuyomiScreenSpaceGlobalIlluminationResolvedSettings settings,
            float thicknessScale,
            float thicknessBias,
            Vector2 jitterDeltaUv,
            int frameIndex)
        {
            SetResolution(cmd, compute, fullResolution, outputResolution);
            cmd.SetComputeMatrixParam(compute, ViewProjectionId, viewProjection);
            cmd.SetComputeMatrixParam(compute, InverseViewProjectionId, inverseViewProjection);
            cmd.SetComputeVectorParam(compute, JitterDeltaId, jitterDeltaUv);
            cmd.SetComputeIntParam(compute, RayMarchingStepsId, settings.MaxRaySteps);
            cmd.SetComputeFloatParam(compute, RayMarchingThicknessScaleId, thicknessScale);
            cmd.SetComputeFloatParam(compute, RayMarchingThicknessBiasId, thicknessBias);
            cmd.SetComputeIntParam(compute, RayMarchingFallbackHierarchyId, (int)settings.RayMiss);
            cmd.SetComputeIntParam(compute, IndirectDiffuseFrameIndexId, frameIndex);
            cmd.SetComputeIntParam(compute, EnableProbeVolumesId, settings.EnableProbeVolumes ? 1 : 0);
        }

        private static void DispatchTemporal(
            UnsafeCommandBuffer cmd,
            ComputeShader compute,
            int kernel,
            TextureHandle input,
            TextureHandle previousHistory,
            TextureHandle outputHistory,
            TextureHandle validation,
            TextureHandle motionVectors,
            Vector4 signalResolution)
        {
            cmd.SetComputeVectorParam(compute, SignalResolutionId, signalResolution);
            cmd.SetComputeTextureParam(compute, kernel, InputIndirectDiffuseTextureId, input);
            cmd.SetComputeTextureParam(compute, kernel, HistoryIndirectDiffuseTextureId, previousHistory);
            cmd.SetComputeTextureParam(compute, kernel, HistoryValidationTextureId, validation);
            cmd.SetComputeTextureParam(compute, kernel, MotionVectorTextureId, motionVectors);
            cmd.SetComputeTextureParam(compute, kernel, OutputIndirectDiffuseHistoryRwId, outputHistory);
            Dispatch(cmd, compute, kernel, signalResolution);
        }

        private static void DispatchSpatial(
            UnsafeCommandBuffer cmd,
            ComputeShader compute,
            int kernel,
            TextureHandle input,
            TextureHandle output,
            TextureHandle cameraDepth,
            TextureHandle cameraNormals,
            Vector4 fullResolution,
            Vector4 inputResolution,
            Vector4 outputResolution,
            float radius)
        {
            cmd.SetComputeVectorParam(compute, FullResolutionId, fullResolution);
            cmd.SetComputeVectorParam(compute, InputResolutionId, inputResolution);
            cmd.SetComputeVectorParam(compute, OutputResolutionId, outputResolution);
            cmd.SetComputeFloatParam(compute, DenoiserRadiusId, radius);
            cmd.SetComputeTextureParam(compute, kernel, InputIndirectDiffuseTextureId, input);
            cmd.SetComputeTextureParam(compute, kernel, CameraDepthTextureId, cameraDepth);
            cmd.SetComputeTextureParam(compute, kernel, CameraNormalsTextureId, cameraNormals);
            cmd.SetComputeTextureParam(compute, kernel, OutputIndirectDiffuseTextureRwId, output);
            Dispatch(cmd, compute, kernel, outputResolution);
        }

        private static void Dispatch(UnsafeCommandBuffer cmd, ComputeShader compute, int kernel, Vector4 resolution)
        {
            cmd.DispatchCompute(compute, kernel, DivRoundUp((int)resolution.x, TileSize), DivRoundUp((int)resolution.y, TileSize), 1);
        }

        private static int DivRoundUp(int value, int divisor)
        {
            return (value + divisor - 1) / divisor;
        }
    }

    // Camera color is already pre-exposed. Exposure conversion belongs to the
    // next frame's downsample step, just as it does for the original input.
    internal sealed class TsukuyomiSsgiCapturePass : UnsafePass
    {
        internal sealed class Destination : ContextItem
        {
            internal TextureHandle Target;
            internal ComputeShader Pack;
            internal TsukuyomiSsgiCaptureStamp Stamp;
            internal float PreExposure;

            public override void Reset()
            {
                Target = TextureHandle.nullHandle;
                Pack = null;
                Stamp = null;
                PreExposure = 0f;
            }
        }

        private sealed class Copy
        {
            internal TextureHandle Source, Target, Depth;
            internal ComputeShader Pack;
            internal int Width, Height;
            internal TsukuyomiSsgiCaptureStamp Stamp;
            internal float PreExposure;
            internal int Frame;
        }

        public override string Name => "SSGI Capture Opaque And Sky HDR";

        public override void Record(in UnsafePassContext context)
        {
            if (!context.FrameData.Contains<Destination>())
                return;
            var dst = context.FrameData.Get<Destination>();
            var src = context.Resources.ActiveColor;
            if (!dst.Target.IsValid() || !src.IsValid())
                return;
            var a = context.RenderGraph.GetTextureDesc(src);
            var b = context.RenderGraph.GetTextureDesc(dst.Target);
            if (dst.Pack == null || a.width != b.width || a.height != b.height ||
                a.msaaSamples != b.msaaSamples || a.dimension != b.dimension || a.slices != b.slices)
                return;

            var copy = context.GetOrCreateData<Copy>();
            copy.Pack = dst.Pack;
            copy.Depth = context.Resources.ActiveDepth;
            if (!copy.Depth.IsValid())
                return;
            copy.Width = b.width;
            copy.Height = b.height;
            context.Builder.UseTexture(copy.Depth, AccessFlags.Read);
            copy.Source = src;
            copy.Target = dst.Target;
            copy.Stamp = dst.Stamp;
            copy.PreExposure = dst.PreExposure;
            copy.Frame = Time.frameCount;
            context.Builder.UseTexture(src, AccessFlags.Read);
            context.Builder.UseTexture(dst.Target, AccessFlags.WriteAll);
            context.SetRenderFunc(copy, static (data, ctx) =>
            {
                // Later passes can change depth without changing the captured sky.
                // Pair these two inputs before either attachment can be overwritten.
                int kernel = data.Pack.FindKernel("CapturePairedHistory");
                ctx.cmd.SetComputeTextureParam(data.Pack, kernel, "_HistoryColorTexture", data.Source);
                ctx.cmd.SetComputeTextureParam(data.Pack, kernel, "_HistoryDepthTexture", data.Depth);
                ctx.cmd.SetComputeTextureParam(data.Pack, kernel, "_PairedCaptureRW", data.Target);
                ctx.cmd.DispatchCompute(data.Pack, kernel, (data.Width + 7) / 8, (data.Height + 7) / 8, 1);
                data.Stamp.Frame = data.Frame;
                data.Stamp.PreExposure = data.PreExposure;
            });
        }
    }
}
