using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    [Serializable, InjectionPoint(InjectionPoint.BeforePostProcess)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Tsukuyomi.Rendering", "Tsukuyomi.Rendering", "VolumeLightPlugin")]
    public sealed class VolumeLightPass : RenderPassDefinition
    {
        public VolumeLightPass() => InjectionPoint = InjectionPoint.BeforePostProcess;
        public override string Name => "VolumeLight";

        public enum FroxelResolution { Medium, High, Ultra }

        [Tooltip("Light a camera volume before transparents. The original half-resolution ray march remains available as a fallback.")]
        public bool FroxelFog;
        [Tooltip("Medium: 12 px / 64 near slices. High: 8 px / 64. Ultra: 8 px / 128. The optional far grid adds 50% more slices.")]
        public FroxelResolution FroxelQuality = FroxelResolution.High;
        [Tooltip("Diffuse illumination from the sky and cloud hemisphere, relative to the local extinction coefficient.")]
        [Range(0, 2)] public float FroxelSkyScattering = 0.55f;
        [Tooltip("Additional density halvings between Base Height and Maximum Height. Zero keeps linear height fog.")]
        [Range(0, 8)] public float FroxelHeightFalloff;
        [Tooltip("Extra density relative to the main layer at Base Height. Set to zero to disable low mist.")]
        [Range(0, 3)] public float FroxelGroundMist;
        [Tooltip("Height above the base at which the extra mist is half as dense.")]
        [Min(0.1f)] public float FroxelMistHeight = 5;
        public bool TemporalFroxels = true;
        [Tooltip("Upper limit for reprojected local scattering. Changes in visibility, lighting and density reduce the weight.")]
        [Range(0, 0.97f)] public float FroxelHistoryWeight = 0.88f;

        [Header("Froxel media")]
        [Tooltip("Collect visible Tsukuyomi Local Fog components. Local fog works even when the height layer has zero density.")]
        public bool FroxelLocalVolumes;
        [Tooltip("Scale additive local densities without changing the strength of clear volumes.")]
        [Range(0, 4)] public float FroxelLocalMultiplier = 1;
        [Tooltip("Global noise mix for the height layer and authored banks. Zero skips building the noise field.")]
        [Range(0, 1)] public float FroxelNoiseWeight = 1;
        [Tooltip("Amount of 3D erosion on the height layer. Local volumes have their own noise amount and scale.")]
        [Range(0, 1)] public float FroxelNoise;
        [Min(0.5f)] public float FroxelNoiseScale = 42;
        [Tooltip("Strength of the three-dimensional flow distortion. Zero gives pure wind advection.")]
        [Range(0, 1)] public float FroxelTurbulence = 0.45f;
        [Tooltip("Wind velocity in metres per second when no Time Of Day is active.")]
        public Vector3 FroxelWind = new Vector3(1.2f, 0, 0.3f);
        [Header("Froxel distance extension")]
        [Tooltip("Absolute outer distance in metres. Above Volume Light Distance, add extra slices without stretching the near grid.")]
        [Range(0, 4096)] public float FroxelFarDistance;
        [Tooltip("Relative height fog density beyond the near grid. Does not scale local volumes.")]
        [Range(0, 1)] public float FroxelFarMultiplier = 0.15f;
        [Tooltip("Render a separate directional shadow map for fog outside the camera's normal shadow range.")]
        public bool FroxelFarShadows;
        [Range(0, 1)] public float FroxelFarShadowStrength = 1;
        public enum FogShadowResolution { Low = 512, Medium = 1024, High = 2048 }
        public FogShadowResolution FroxelShadowMap = FogShadowResolution.Medium;

        [Range(0.0f, 512.0f)]
        public float VolumeLightDistance = 64.0f;

        public float VolumeLightBaseHeight = 0.0f;

        public float VolumeLightMaximumHeight = 50.0f;

        public bool VolumeLightEnableGround;

        public float VolumeLightGroundHeight = 0.0f;

        [Range(0.0f, 1.0f)]
        public float VolumeLightDensity = 0.2f;
        [Tooltip("Multiply resolved density by the active Time Of Day weather. Off preserves a fixed local fog volume.")]
        public bool FollowTimeOfDayWeather;

        [Min(0.05f)]
        public float VolumeLightAttenuationDistance = 128.0f;

        public bool VolumeLightEnableProbeVolumeContribution;

        [Range(0.0f, 1.0f)]
        public float VolumeLightProbeVolumeContributionWeight = 1.0f;

        public bool VolumeLightEnableMainLightContribution;

        [Range(-1.0f, 1.0f)]
        public float VolumeLightAnisotropy = 0.4f;

        [Range(0.0f, 1.0f)]
        public float VolumeLightScattering = 0.15f;

        public Color VolumeLightTint = Color.white;

        public bool VolumeLightEnableAdditionalLightsContribution;

        [Range(8, 256)]
        public int VolumeLightMaxSteps = 128;

        [Range(1, 4)]
        public int VolumeLightBlurIterations = 2;

        [Range(0.0f, 0.1f)]
        public float VolumeLightTransmittanceThreshold = 0.01f;

        public override IRenderPassRuntime CreateRuntime() => new TsukuyomiVolumetricFogPass(this);
    }

    [System.Serializable]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed class TsukuyomiVolumetricFogPass : GraphFeaturePass
    {
        private readonly VolumeLightPass _defaults;
        private FroxelFogPass _froxel;
        private bool _prepared;
        public TsukuyomiVolumetricFogPass(VolumeLightPass settings) => _defaults = settings;
        public override void Build(PassPlanBuilder plan)
        {
            if (_defaults.FroxelFog)
            {
                _froxel = new FroxelFogPass(_defaults.FroxelQuality);
                _froxel.Build(plan);
            }
            var stage = RenderPassEvent.BeforeRenderingPostProcessing - 3;
            plan.Add(this, stage, () => _prepared);
        }

        public override void PrepareRecording(in PassCameraContext context, ref RenderingData data)
        {
            _prepared = false;
            var volume = context.Volumes?.GetComponent<TsukuyomiVolumeLightVolume>();
            _settings = TsukuyomiVolumeLightResolvedSettings.From(_defaults, volume);
            if (_froxel != null && (_froxel.PrepareCamera(context, _settings) ||
                context.Frame.CameraData.renderType == CameraRenderType.Overlay)) return;
            _prepared = context.AllowsPostProcessing && _settings.IsActive && Configure(_defaults);
        }
        public override void Deactivate(Camera camera) => _prepared = false;

        private const int DownsampleDepthPass = 0;
        private const int VolumetricFogRenderPass = 0;
        private const int VolumetricFogHorizontalBlurPass = 1;
        private const int VolumetricFogVerticalBlurPass = 2;
        private const int VolumetricFogDepthAwareUpsampleCompositionPass = 3;
        private const int MaxAdditionalLights = 256;


        private static readonly int DownsampledCameraDepthTextureId = Shader.PropertyToID("_DownsampledCameraDepthTexture");
        private static readonly int VolumetricFogTextureId = Shader.PropertyToID("_VolumetricFogTexture");
        private static readonly int FrameCountId = Shader.PropertyToID("_FrameCount");
        private static readonly int CustomAdditionalLightsCountId = Shader.PropertyToID("_CustomAdditionalLightsCount");
        private static readonly int DistanceId = Shader.PropertyToID("_Distance");
        private static readonly int BaseHeightId = Shader.PropertyToID("_BaseHeight");
        private static readonly int MaximumHeightId = Shader.PropertyToID("_MaximumHeight");
        private static readonly int GroundHeightId = Shader.PropertyToID("_GroundHeight");
        private static readonly int DensityId = Shader.PropertyToID("_Density");
        private static readonly int AbsortionId = Shader.PropertyToID("_Absortion");
        private static readonly int ProbeVolumeContributionWeigthId = Shader.PropertyToID("_ProbeVolumeContributionWeight");
        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly int MaxStepsId = Shader.PropertyToID("_MaxSteps");
        private static readonly int TransmittanceThresholdId = Shader.PropertyToID("_TransmittanceThreshold");
        private static readonly int MainFogLightId = Shader.PropertyToID("_MainFogLight");
        private static readonly int FogLightsId = Shader.PropertyToID("_FogLights");

        [Read(BuiltinTexture.CameraDepthTexture)]
        public TextureSlot depth = TextureSlot.Read("Depth", BuiltinTexture.CameraDepthTexture);

        [Read(BuiltinTexture.ActiveColor)]
        public TextureSlot color = TextureSlot.Read("Color", BuiltinTexture.ActiveColor);

        private VolumeLightPass _profile;
        private TsukuyomiVolumeLightResolvedSettings _settings;
        private Material _volumetricFogMaterial;
        private Material _downsampleDepthMaterial;

        private static readonly ProfilingSampler _downsampleDepthSampler = new("Downsample Depth");
        private static readonly ProfilingSampler _raymarchSampler = new("Raymarch");
        private static readonly ProfilingSampler _blurSampler = new("Blur");
        private static readonly ProfilingSampler _upsampleSampler = new("Upsample");

        public override void CollectTextureSlots(System.Collections.Generic.List<TextureSlot> slots)
        {
            slots.Add(depth);
            slots.Add(color);
        }

        public override string Name => "Volume Light";

        private bool Configure(VolumeLightPass profile)
        {
            _profile = profile;

            if (profile == null)
                return false;

            if (!TsukuyomiRenderPipelineResourcesProvider.TryGet(out TsukuyomiRenderPipelineResources resources))
                return false;

            _volumetricFogMaterial = ResolveMaterial(
                _volumetricFogMaterial,
                resources.VolumetricFogShader,
                "Tsukuyomi Volume Light requires a VolumetricFog shader in TsukuyomiRenderPipelineResources.");
            _downsampleDepthMaterial = ResolveMaterial(
                _downsampleDepthMaterial,
                resources.DownsampleDepthShader,
                "Tsukuyomi Volume Light requires a DownsampleDepth shader in TsukuyomiRenderPipelineResources.");

            return _volumetricFogMaterial != null && _downsampleDepthMaterial != null;
        }

        public override bool IsActive(in FrameContext frame)
        {
            return base.IsActive(frame) && _profile != null && _settings.IsActive && _volumetricFogMaterial != null && _downsampleDepthMaterial != null;
        }

        public override void Dispose()
        {
            CoreUtils.Destroy(_volumetricFogMaterial);
            CoreUtils.Destroy(_downsampleDepthMaterial);

            _volumetricFogMaterial = null;
            _downsampleDepthMaterial = null;
        }

        private sealed class RenderData
        {
            public TextureHandle DownsampledDepth;
            public int ShadowCascades;
            public Material VolumetricFogMaterial;
            public TsukuyomiVolumeLightResolvedSettings Settings;
            public Vector4[] FogLights;
            public bool AdditionalShadows;
            public int MainLightIndex;
            public int AdditionalLightsCount;
        }

        private sealed class FilterData
        {
            public TextureHandle Source;
            public TextureHandle DownsampledDepth;
            public TextureHandle VolumetricFog;
            public Material Material;
            public int Pass;
        }

        private static readonly Vector4 FullUV = new(1f, 1f, 0f, 0f);
        private const GraphicsFormatUsage Required = GraphicsFormatUsage.Render | GraphicsFormatUsage.Sample;

        public override void RecordGraph(in FeatureGraphContext context)
        {
            if (!IsReady(context))
                return;

            TextureHandle cameraDepth = context.GetTexture(depth);
            TextureHandle cameraColor = context.GetTexture(color);
            if (!cameraDepth.IsValid() || !cameraColor.IsValid())
                return;
            var source = context.RenderGraph.GetTextureDesc(cameraColor);
            if (source.bindTextureMS || !CanComposite(source.colorFormat))
                return;

            var descriptor = context.CameraData.cameraTargetDescriptor;
            var halfDepth = CreateHalfDesc(descriptor, GraphicsFormat.R32_SFloat, "_DownsampledCameraDepth");
            var halfFog = CreateHalfDesc(descriptor, GraphicsFormat.R16G16B16A16_SFloat, "_VolumetricFog");
            TextureHandle lowDepth;
            using (var node = context.AddRaster<FilterData>("Volume Light Depth", _downsampleDepthSampler))
            {
                node.Data.Source = node.ReadTexture(cameraDepth);
                node.Data.Material = _downsampleDepthMaterial;
                lowDepth = node.ColorAttachment(halfDepth, access: AccessFlags.WriteAll);
                node.SetRenderFunc(static (data, ctx) =>
                    Blitter.BlitTexture(ctx.cmd, data.Source, FullUV, data.Material, DownsampleDepthPass));
            }

            TextureHandle fog = Raymarch(context, lowDepth, halfFog);
            int iterations = Mathf.Clamp(_settings.BlurIterations, 1, 4);
            for (int i = 0; i < iterations; ++i)
            {
                fog = Blur(context, lowDepth, fog, halfFog, VolumetricFogHorizontalBlurPass);
                fog = Blur(context, lowDepth, fog, halfFog, VolumetricFogVerticalBlurPass);
            }

            TextureHandle output;
            using (var node = context.AddRaster<FilterData>("Volume Light Composite", _upsampleSampler))
            {
                node.Data.Source = node.ReadTexture(cameraColor);
                node.Data.DownsampledDepth = node.ReadTexture(lowDepth);
                node.Data.VolumetricFog = node.ReadTexture(fog);
                node.Data.Material = _volumetricFogMaterial;
                node.ReadTexture(cameraDepth);
                node.Builder.AllowGlobalStateModification(true);
                var black = context.RenderGraph.defaultResources.blackTexture;
                node.Builder.SetGlobalTextureAfterPass(black, DownsampledCameraDepthTextureId);
                node.Builder.SetGlobalTextureAfterPass(black, VolumetricFogTextureId);
                var desc = TextureDescriptors.ColorLike(source, "_VolumetricFogUpsampleComposition");
                output = node.ColorAttachment(desc, access: AccessFlags.WriteAll);
                node.SetRenderFunc(static (data, ctx) =>
                {
                    ctx.cmd.SetGlobalTexture(DownsampledCameraDepthTextureId, data.DownsampledDepth);
                    ctx.cmd.SetGlobalTexture(VolumetricFogTextureId, data.VolumetricFog);
                    Blitter.BlitTexture(ctx.cmd, data.Source, FullUV, data.Material, VolumetricFogDepthAwareUpsampleCompositionPass);
                });
            }
            // The bridge owns writeback to a non-final camera's persistent stack target.
            context.SetActiveColor(output);
        }

        private static bool CanComposite(GraphicsFormat format)
        {
            if (format == GraphicsFormat.None)
                return false;
            // The D3D12 URP HDR target can support typed loads while reporting Sample=false.
            // Composite reads one texel per pixel, without filtering, and keeps the camera format.
            return SystemInfo.IsFormatSupported(format, Required)
                || (format == GraphicsFormat.B10G11R11_UFloatPack32
                    && SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Render | GraphicsFormatUsage.LoadStore));
        }

        private bool IsReady(in FeatureGraphContext context)
        {
            var descriptor = context.CameraData.cameraTargetDescriptor;
            return _profile != null && _settings.IsActive && _volumetricFogMaterial && _downsampleDepthMaterial
                && !context.CameraData.isPreviewCamera && !context.Resources.IsActiveTargetBackBuffer
                && descriptor.width > 0 && descriptor.height > 0 && descriptor.dimension == TextureDimension.Tex2D
                && SystemInfo.IsFormatSupported(GraphicsFormat.R32_SFloat, Required)
                && SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, Required);
        }

        private TextureHandle Raymarch(in FeatureGraphContext context, TextureHandle lowDepth, in TextureDesc desc)
        {
            using var node = context.AddRaster<RenderData>(Name, _raymarchSampler);
            var passData = node.Data;
            passData.DownsampledDepth = node.ReadTexture(lowDepth);
            passData.VolumetricFogMaterial = _volumetricFogMaterial;
            passData.Settings = _settings;
            passData.MainLightIndex = context.LightData.mainLightIndex;
            CaptureFogLights(passData, context.LightData);
            node.Builder.AllowGlobalStateModification(true);

            // Sample world-space shadows at the scattering point. Screen shadows describe the surface only.
            var shadowData = context.FrameData.Get<UniversalShadowData>();
            var mainShadow = context.FrameData.Get<UniversalResourceData>().mainShadowsTexture;
            var lights = context.LightData.visibleLights;
            passData.ShadowCascades = 0;
            if (_settings.EnableMainLightContribution && _settings.Scattering > 0f
                && (uint)passData.MainLightIndex < (uint)lights.Length
                && lights[passData.MainLightIndex].light is Light sun && sun.shadows != LightShadows.None
                && shadowData.supportsMainLightShadows && shadowData.mainLightShadowCascadesCount > 0 && mainShadow.IsValid())
            {
                node.Builder.UseTexture(mainShadow, AccessFlags.Read);
                passData.ShadowCascades = shadowData.mainLightShadowCascadesCount;
            }

            var additionalShadow = context.FrameData.Get<UniversalResourceData>().additionalShadowsTexture;
            passData.AdditionalShadows &= shadowData.supportsAdditionalLightShadows && additionalShadow.IsValid();
            if (passData.AdditionalShadows)
                node.Builder.UseTexture(additionalShadow, AccessFlags.Read);

            var result = node.ColorAttachment(desc, access: AccessFlags.WriteAll);
            node.SetRenderFunc(static (state, ctx) =>
            {
                SetKeyword(state.VolumetricFogMaterial, "_FOG_SINGLE_SHADOW", state.ShadowCascades == 1);
                SetKeyword(state.VolumetricFogMaterial, "_FOG_CASCADE_SHADOW", state.ShadowCascades > 1);
                UpdateVolumetricFogMaterialParameters(state);
                ctx.cmd.SetGlobalTexture(DownsampledCameraDepthTextureId, state.DownsampledDepth);
                Blitter.BlitTexture(ctx.cmd, state.DownsampledDepth, FullUV, state.VolumetricFogMaterial, VolumetricFogRenderPass);
            });
            return result;
        }

        private TextureHandle Blur(in FeatureGraphContext context, TextureHandle lowDepth, TextureHandle source,
            in TextureDesc desc, int pass)
        {
            using var node = context.AddRaster<FilterData>(
                pass == VolumetricFogHorizontalBlurPass ? "Volume Light Horizontal" : "Volume Light Vertical", _blurSampler);
            node.Data.Material = _volumetricFogMaterial;
            node.Data.Pass = pass;
            node.Data.Source = node.ReadTexture(source);
            node.Data.DownsampledDepth = node.ReadTexture(lowDepth);
            node.Builder.AllowGlobalStateModification(true);
            var result = node.ColorAttachment(desc, access: AccessFlags.WriteAll);
            node.SetRenderFunc(static (data, ctx) =>
            {
                ctx.cmd.SetGlobalTexture(DownsampledCameraDepthTextureId, data.DownsampledDepth);
                Blitter.BlitTexture(ctx.cmd, data.Source, FullUV, data.Material, data.Pass);
            });
            return result;
        }

        private static Material ResolveMaterial(Material material, Shader shader, string errorMessage)
        {
            if (material != null && material.shader == shader)
                return material;

            // Each pass owns its materials. Recreate only when the preloaded shader changes.
            CoreUtils.Destroy(material);

            if (shader == null)
            {
                Debug.LogError(errorMessage);
                return null;
            }

            return CoreUtils.CreateEngineMaterial(shader);
        }

        private static TextureDesc CreateHalfDesc(RenderTextureDescriptor cameraDescriptor, GraphicsFormat format, string name)
        {
            return TextureDescriptors.Color2D(Mathf.Max(1, (cameraDescriptor.width + 1) / 2),
                Mathf.Max(1, (cameraDescriptor.height + 1) / 2), format, name, FilterMode.Bilinear);
        }

        // RenderGraph pools the pass data. Each scheduled camera gets its own immutable light snapshot.
        private static void CaptureFogLights(RenderData state, UniversalLightData data)
        {
            state.AdditionalLightsCount = 0;
            state.AdditionalShadows = false;
            if (!state.Settings.EnableAdditionalLightsContribution || data.additionalLightsCount == 0)
                return;

            int capacity = Mathf.Min(MaxAdditionalLights, UniversalRenderPipeline.maxVisibleAdditionalLights);
            int limit = Mathf.Min(capacity, data.additionalLightsCount);
            var lights = data.visibleLights;
            int slot = 0;
            for (int i = 0; i < lights.Length && slot < limit; ++i)
            {
                if (i == data.mainLightIndex)
                    continue;

                // Match ForwardLights, including lights without a scattering component.
                Light light = lights[i].light;
                if (TsukuyomiVolumetricLightManager.TryGet(light, out var fog) && fog.Scattering > 0f)
                {
                    state.FogLights ??= new Vector4[capacity];
                    // Only clear gaps up to the last active slot. Higher entries are never read.
                    Array.Clear(state.FogLights, state.AdditionalLightsCount, slot - state.AdditionalLightsCount);
                    state.FogLights[slot] = new Vector4(Mathf.Clamp(fog.Anisotropy, -0.999f, 0.999f),
                        fog.Scattering, fog.Radius * fog.Radius, 0f);
                    state.AdditionalLightsCount = slot + 1;
                    state.AdditionalShadows |= light.shadows != LightShadows.None && light.shadowStrength > 0f;
                }
                ++slot;
            }
        }

        private static void UpdateVolumetricFogMaterialParameters(RenderData state)
        {
            Material volumetricFogMaterial = state.VolumetricFogMaterial;
            var settings = state.Settings;
            bool enableMainLightContribution = settings.EnableMainLightContribution && settings.Scattering > 0f && state.MainLightIndex >= 0;
            bool enableAdditionalLightsContribution = state.AdditionalLightsCount > 0;
            bool enableProbeVolumeContribution = settings.EnableProbeVolumeContribution && settings.ProbeVolumeContributionWeight > 0.0f;

            SetKeyword(volumetricFogMaterial, "_PROBE_VOLUME_CONTRIBUTION_ENABLED", enableProbeVolumeContribution);
            SetKeyword(volumetricFogMaterial, "_MAIN_LIGHT_CONTRIBUTION_DISABLED", !enableMainLightContribution);
            SetKeyword(volumetricFogMaterial, "_ADDITIONAL_LIGHTS_CONTRIBUTION_DISABLED", !enableAdditionalLightsContribution);

            SetKeyword(volumetricFogMaterial, "_FOG_ADDITIONAL_SHADOWS", state.AdditionalShadows);
            volumetricFogMaterial.SetVector(MainFogLightId,
                new Vector4(Mathf.Clamp(settings.Anisotropy, -0.999f, 0.999f), settings.Scattering, 0f, 0f));
            if (enableAdditionalLightsContribution)
                volumetricFogMaterial.SetVectorArray(FogLightsId, state.FogLights);

            volumetricFogMaterial.SetInteger(FrameCountId, Time.renderedFrameCount % 64);
            volumetricFogMaterial.SetInteger(CustomAdditionalLightsCountId, state.AdditionalLightsCount);
            volumetricFogMaterial.SetFloat(DistanceId, Mathf.Max(0.0f, settings.Distance));
            volumetricFogMaterial.SetFloat(BaseHeightId, settings.BaseHeight);
            volumetricFogMaterial.SetFloat(MaximumHeightId, Mathf.Max(settings.BaseHeight, settings.MaximumHeight));
            volumetricFogMaterial.SetFloat(GroundHeightId, settings.EnableGround ? settings.GroundHeight : float.MinValue);
            volumetricFogMaterial.SetFloat(DensityId, Mathf.Clamp01(settings.Density));
            volumetricFogMaterial.SetFloat(AbsortionId, 1.0f / Mathf.Max(0.05f, settings.AttenuationDistance));
            volumetricFogMaterial.SetFloat(ProbeVolumeContributionWeigthId, enableProbeVolumeContribution ? settings.ProbeVolumeContributionWeight : 0.0f);
            volumetricFogMaterial.SetColor(TintId, settings.Tint);
            volumetricFogMaterial.SetInteger(MaxStepsId, Mathf.Clamp(settings.MaxSteps, 8, 256));
            volumetricFogMaterial.SetFloat(TransmittanceThresholdId, Mathf.Clamp(settings.TransmittanceThreshold, 0.0f, 0.1f));
        }

        private static void SetKeyword(Material material, string keyword, bool enabled)
        {
            if (enabled)
                material.EnableKeyword(keyword);
            else
                material.DisableKeyword(keyword);
        }
    }
}
