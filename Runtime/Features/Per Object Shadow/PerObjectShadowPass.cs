using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    [Serializable, InjectionPoint(InjectionPoint.BeforeOpaque)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Tsukuyomi.Rendering", "Tsukuyomi.Rendering", "PerObjectShadowPlugin")]
    public sealed class PerObjectShadowPass : RenderPassBase, IPerObjectShadowProvider
    {
        public PerObjectShadowPass() => InjectionPoint = InjectionPoint.BeforeOpaque;
        public override string Name => "PerObjectShadow";

        public RenderingLayerMask PerObjectShadowRenderingLayer = TsukuyomiPerObjectShadowDefaults.RenderingLayerMask;

        public TsukuyomiPerObjectShadowDepthBits PerObjectShadowDepthBits = TsukuyomiPerObjectShadowDepthBits.Depth16;

        public TsukuyomiPerObjectShadowTileResolution PerObjectShadowTileResolution = TsukuyomiPerObjectShadowTileResolution._1024;

        [Range(0.0f, 1000.0f)]
        public float PerObjectShadowLengthOffset = 500.0f;

        [NonSerialized] private TsukuyomiPerObjectShadowCasterPass _pass;
        [NonSerialized] private readonly Dictionary<Camera, Dictionary<Renderer, uint>> _pending = new();
        [NonSerialized] private bool _warnedLayerConflict;
        [field: NonSerialized] public bool Active { get; private set; }
        public override void Build(PassPlanBuilder plan)
        {
            _pass = new TsukuyomiPerObjectShadowCasterPass();
            ShadowDependencies.RequireComposition(plan);
            plan.PrepareAfter<IContactShadowProvider>();
            plan.PrepareAfter<IPcssShadowSettingsProvider>();
            var main = plan.AddNative(_pass, RenderPassEvent.AfterRenderingPrePasses, () => Active,
                context => context.Deferred ? RenderPassEvent.BeforeRenderingGbuffer - 1
                    : context.Find<IContactShadowProvider>()?.Active == true ? RenderPassEvent.AfterRenderingPrePasses + 2 : RenderPassEvent.AfterRenderingPrePasses);
            plan.Provides(main, ShadowDependencies.PerObject);
            plan.Requires(main, ShadowDependencies.Contact, true);
        }
        public override void PrepareRecording(in PassCameraContext context, ref RenderingData data)
        {
            Deactivate(context.Camera);
            var frame = context.Frame;
            if (frame.CameraData.isPreviewCamera ||
                !TsukuyomiPerObjectShadowCasterPass.HasShadowLight(frame.LightData, frame.URPFrameData.Get<UniversalShadowData>()) ||
                !_pass.Configure(this, context.Volumes?.GetComponent<TsukuyomiPerObjectShadowVolume>(),
                    context.Find<IPcssShadowSettingsProvider>()?.ShadowSettings ?? default))
                return;

            Light light = frame.LightData.visibleLights[frame.LightData.mainLightIndex].light;
            uint source = (uint)light.renderingLayerMask;
            if (light.TryGetComponent<UniversalAdditionalLightData>(out var extra))
                source = extra.customShadowLayers ? extra.shadowRenderingLayers : extra.renderingLayers;

            // Only use a reserved bit outside the light's existing shadow layers. Editing the
            // light here would drop unrelated casters that share the bit.
            uint reserved = (uint)PerObjectShadowRenderingLayer & ~source;
            if (!UniversalRenderPipeline.asset.useRenderingLayers || reserved == 0 || source == 0)
            {
#if UNITY_EDITOR
                if (!_warnedLayerConflict)
                    Debug.LogWarning($"Tsukuyomi skipped per-object shadows on {context.Camera.name}. Enable Rendering Layers and reserve a bit outside {light.name}'s shadow mask 0x{source:X}.", light);
                _warnedLayerConflict = true;
#endif
                return;
            }

            var slices = frame.URPFrameData.GetOrCreate<TsukuyomiPerObjectShadowCasterPass.SliceData>();
            if (!_pass.Select(slices, frame.CameraData, frame.LightData, source)) return;
            // URP resolves the shadow list after recording. Keep overrides until EndCamera.
            var originals = UnityEngine.Pool.DictionaryPool<Renderer, uint>.Get();
            _pending.Add(context.Camera, originals);
            foreach (Renderer renderer in slices._casterManager.Selected)
            {
                uint original = renderer.renderingLayerMask;
                originals.Add(renderer, original);
                renderer.renderingLayerMask = (original & ~source) | reserved;
            }
            Active = true;
        }

        public override void Deactivate(Camera camera)
        {
            Active = false;
            if (!ReferenceEquals(camera, null) && _pending.Remove(camera, out var originals))
                Restore(originals);
            Shader.SetGlobalInt("_PerObjSceneShadowCount", 0);
            Shader.SetGlobalTexture("_PerObjSceneShadowMap", Texture2D.whiteTexture);
        }

        private static void Restore(Dictionary<Renderer, uint> originals)
        {
            foreach (var pair in originals)
                if (pair.Key) pair.Key.renderingLayerMask = pair.Value;
            UnityEngine.Pool.DictionaryPool<Renderer, uint>.Release(originals);
        }

        public override void Dispose()
        {
            foreach (var originals in _pending.Values) Restore(originals);
            _pending.Clear();
            _pass?.Dispose();
        }
    }
}
