using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    // A wide directional split shared by cloud and fog receivers. Use a second cull, so extending its
    // shadow distance cannot change the camera's four surface cascades or their atlas layout.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class FroxelShadow
    {
        static readonly PassProfiling.Marker Setup = new("Tsukuyomi.Fog.DistantShadow");
        static readonly int BiasId = Shader.PropertyToID("_ShadowBias");
        static readonly int DirectionId = Shader.PropertyToID("_LightDirection");

        sealed class Data
        {
            public RendererListHandle Moving, Stationary;
            public Matrix4x4 View, Projection, CameraView, CameraProjection;
            public Vector4 Direction, Bias;
            public float Slope;
        }

        // Reuse only inside one camera graph and only for the identical projection.
        // Attenuation is receiver-specific and is not baked into the depth map.
        sealed class SharedSplit : ContextItem
        {
            public int Size;
            public float Range;
            public TextureHandle Map;
            public Matrix4x4 Matrix;
            public override void Reset()
            {
                Map = default;
                Size = 0;
                Range = 0;
                Matrix = Matrix4x4.identity;
            }
        }

        internal static TextureHandle Record(in FeatureGraphContext graph, in TsukuyomiVolumeLightResolvedSettings s,
            float range, out Matrix4x4 textureMatrix, out Vector4 parameters) =>
            Record(graph, range, s.ShadowResolution, s.FarShadows && s.EnableMainLightContribution &&
                s.Scattering > 0 ? s.FarShadowStrength : 0, out textureMatrix, out parameters);

        internal static TextureHandle Record(in FeatureGraphContext graph, float range, int resolution, float strength,
            out Matrix4x4 textureMatrix, out Vector4 parameters)
        {
            textureMatrix = Matrix4x4.identity;
            parameters = Vector4.zero;
            TextureHandle empty = graph.RenderGraph.defaultResources.defaultShadowTexture;
            float near = graph.CameraData.maxShadowDistance;
            if (strength <= 0 ||
                near <= 0 || range <= near || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Shadowmap))
                return empty;

            int mainIndex = graph.LightData.mainLightIndex;
            var shadows = graph.FrameData.Get<UniversalShadowData>();
            if (!shadows.supportsMainLightShadows || (uint)mainIndex >= (uint)graph.LightData.visibleLights.Length)
                return empty;
            VisibleLight main = graph.LightData.visibleLights[mainIndex];
            Light sun = main.light;
            Camera camera = graph.CameraData.camera;
            if (!sun || main.lightType != LightType.Directional || sun.shadows == LightShadows.None ||
                sun.shadowStrength <= 0 || !camera.TryGetCullingParameters(out var cp)) return empty;

            int size = Mathf.Min(resolution, SystemInfo.maxTextureSize);
            var cached = graph.FrameData.GetOrCreate<SharedSplit>();
            if (cached.Map.IsValid() && cached.Size == size && Mathf.Approximately(cached.Range, range))
            {
                textureMatrix = cached.Matrix;
                parameters = new Vector4(strength * sun.shadowStrength, 1f / near, 1f / size, size);
                return cached.Map;
            }
            using var scope = Setup.Measure();
            cp.shadowDistance = Mathf.Min(camera.farClipPlane, range * 1.02f);
#pragma warning disable CS0618
            // Only the sun and its shadow casters are consumed. There is no colour pass
            // using per-renderer light lists, reflection probes or camera occlusion here.
            cp.cullingOptions |= CullingOptions.ShadowCasters | CullingOptions.DisablePerObjectCulling;
            cp.cullingOptions &= ~(CullingOptions.OcclusionCull | CullingOptions.NeedsReflectionProbes);
#pragma warning restore CS0618
            var context = graph.FrameData.Get<CullContextData>();
            var cull = context.Cull(ref cp);
            var lights = cull.visibleLights;
            int index = 0;
            while (index < lights.Length && lights[index].light != sun) ++index;
            if (index == lights.Length || !cull.GetShadowCasterBounds(index, out _) ||
                !cull.ComputeDirectionalShadowMatricesAndCullingPrimitives(index, 0, 1, Vector3.zero, size,
                    sun.shadowNearPlane, out var view, out var projection, out var split)) return empty;

            split.shadowCascadeBlendCullingFactor = 1;
            var splits = new NativeArray<ShadowSplitData>(1, Allocator.Temp);
            var infos = new NativeArray<LightShadowCasterCullingInfo>(lights.Length, Allocator.Temp);
            try
            {
                splits[0] = split;
                infos[index] = new LightShadowCasterCullingInfo
                {
                    splitRange = new RangeInt(0, 1), projectionType = BatchCullingProjectionType.Orthographic
                };
                context.CullShadowCasters(cull, new ShadowCastersCullingInfos { splitBuffer = splits, perLightInfos = infos });
            }
            finally
            {
                infos.Dispose();
                splits.Dispose();
            }
            var draw = new ShadowDrawingSettings(cull, index)
            {
                // A list with URP's identical light slot and filter can share the main camera's
                // cascade selection. Separate static and dynamic casters to keep the custom
                // cull independent even when the main atlas also contains this light.
                splitIndex = 0,
                objectsFilter = ShadowObjectsFilter.DynamicOnly,
                useRenderingLayerMaskTest = UniversalRenderPipeline.asset.useRenderingLayers
            };
            var moving = graph.RenderGraph.CreateShadowRendererList(ref draw);
            draw.objectsFilter = ShadowObjectsFilter.StaticOnly;
            var stationary = graph.RenderGraph.CreateShadowRendererList(ref draw);
            var map = graph.CreateTexture(new TextureDesc(size, size)
            {
                name = "Tsukuyomi Distant Fog Shadow", isShadowMap = true, depthBufferBits = DepthBits.Depth16,
                clearBuffer = true, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            });
            using var pass = graph.AddRaster<Data>("Tsukuyomi Distant Fog Shadow");
            pass.DepthAttachment(map, AccessFlags.Write);
            pass.Builder.UseRendererList(moving);
            pass.Builder.UseRendererList(stationary);
            pass.Builder.AllowGlobalStateModification(true);
            var data = pass.Data;
            data.Moving = moving;
            data.Stationary = stationary;
            data.View = view;
            data.Projection = projection;
            data.CameraView = graph.CameraData.GetViewMatrix();
            data.CameraProjection = graph.CameraData.GetProjectionMatrix();
            data.Direction = -main.localToWorldMatrix.GetColumn(2);
            data.Bias = ShadowUtils.GetShadowBias(ref main, mainIndex, shadows, projection, size);
            data.Slope = ShadowUtils.GetSlopeScaleDepthBias(ref main, shadows, mainIndex);
            pass.SetRenderFunc(static (d, ctx) =>
            {
                var cmd = ctx.cmd;
                CoreUtils.SetKeyword(cmd, ShaderKeywordStrings.CastingPunctualLightShadow, false);
                cmd.SetGlobalVector(BiasId, d.Bias);
                cmd.SetGlobalVector(DirectionId, d.Direction);
                cmd.SetGlobalDepthBias(1, d.Slope);
                cmd.SetViewProjectionMatrices(d.View, d.Projection);
                cmd.DrawRendererList(d.Moving);
                cmd.DrawRendererList(d.Stationary);
                cmd.SetGlobalDepthBias(0, 0);
                cmd.SetViewProjectionMatrices(d.CameraView, d.CameraProjection);
            });

            // ComputeDirectionalShadowMatrices returns a non-reversed clip-space Z on all APIs.
            Matrix4x4 clipToUV = Matrix4x4.Scale(new Vector3(0.5f, 0.5f, SystemInfo.usesReversedZBuffer ? -0.5f : 0.5f));
            clipToUV.SetColumn(3, new Vector4(0.5f, 0.5f, 0.5f, 1));
            textureMatrix = clipToUV * (projection * view);
            cached.Map = map;
            cached.Size = size;
            cached.Range = range;
            cached.Matrix = textureMatrix;
            parameters = new Vector4(strength * sun.shadowStrength, 1f / near, 1f / size, size);
            return map;
        }
    }
}
