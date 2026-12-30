using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    [Serializable, InjectionPoint(InjectionPoint.BeforeOpaque)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Tsukuyomi.Rendering", "Tsukuyomi.Rendering", "PerObjectShadowPlugin")]
    public sealed class PerObjectShadowPass : RenderPassBase, IPerObjectShadowProvider, IPunctualShadowCull
    {
        public PerObjectShadowPass() => InjectionPoint = InjectionPoint.BeforeOpaque;
        public override string Name => "PerObjectShadow";

        public RenderingLayerMask PerObjectShadowRenderingLayer = TsukuyomiPerObjectShadowDefaults.RenderingLayerMask;

        public TsukuyomiPerObjectShadowDepthBits PerObjectShadowDepthBits = TsukuyomiPerObjectShadowDepthBits.Depth16;

        public TsukuyomiPerObjectShadowTileResolution PerObjectShadowTileResolution = TsukuyomiPerObjectShadowTileResolution._1024;

        [Range(0.0f, 1000.0f)]
        public float PerObjectShadowLengthOffset = 500.0f;

        [Tooltip("Comparison radius in atlas texels for direct samples and the non-PCSS character shadow channel.")]
        [Range(0, 4)] public float PerObjectShadowFilterTexels = .65f;

        [NonSerialized] private TsukuyomiPerObjectShadowCasterPass _pass;
        [NonSerialized] private readonly Dictionary<Camera, Dictionary<Renderer, uint>> _pending = new();
        [NonSerialized] private bool _warnedLayerConflict;
        [NonSerialized] private readonly Dictionary<Camera, PunctualLayers> _punctual = new();

        // Light masks are captured at cull time, but renderer masks are filtered at submission.
        // Request a punctual shadow bit only after observing a real conflict. New lights retain
        // native shadows until their masks have actually been prepared for this camera.
        private sealed class PunctualLayers
        {
            internal readonly Dictionary<Light, (int original, uint bit)> Next = new();
            internal readonly Dictionary<Light, (int original, uint bit)> Prepared = new();

            private bool _applied;

            internal void Begin()
            {
                Prepared.Clear();
                _applied = true;
                foreach (var pair in Next)
                {
                    var light = pair.Key;
                    if (!light || !light.isActiveAndEnabled || light.shadows == LightShadows.None ||
                        (light.type != LightType.Point && light.type != LightType.Spot) ||
                        light.renderingLayerMask != pair.Value.original) continue;

                    Prepared.Add(light, pair.Value);
                    light.renderingLayerMask = pair.Value.original | (int)pair.Value.bit;
                }
                Next.Clear();
            }

            internal void End()
            {
                if (!_applied) return;
                _applied = false;
                foreach (var pair in Prepared)
                    if (pair.Key && pair.Key.renderingLayerMask == (pair.Value.original | (int)pair.Value.bit))
                        pair.Key.renderingLayerMask = pair.Value.original;
            }
        }

        void IPunctualShadowCull.BeforeCull(Camera camera)
        {
            if (camera && _punctual.TryGetValue(camera, out var state)) state.Begin();
        }

        void IPunctualShadowCull.AfterCull(Camera camera)
        {
            if (!ReferenceEquals(camera, null) && _punctual.TryGetValue(camera, out var state)) state.End();
        }

        public override void ReleaseCamera(Camera camera)
        {
            Deactivate(camera);
            if (_punctual.Remove(camera, out var state)) state.End();
        }

        [field: NonSerialized] public bool Active { get; private set; }
        public override void Build(PassPlanBuilder plan)
        {
            _pass = new TsukuyomiPerObjectShadowCasterPass(Deactivate);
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
            if (!ShadowDependencies.CanRender(context) ||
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
            var shadows = frame.URPFrameData.Get<UniversalShadowData>();
            if (shadows.supportsAdditionalLightShadows &&
                !PunctualReady(context.Camera, frame.LightData, slices._casterManager.Selected, source, reserved))
                return;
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

        private bool PunctualReady(Camera camera, UniversalLightData lights, HashSet<Renderer> selected,
            uint source, uint reserved)
        {
            _punctual.TryGetValue(camera, out var state);
            bool ready = true;
            var visible = lights.visibleLights;
            for (int i = 0; i < visible.Length; i++)
            {
                if (visible[i].lightType != LightType.Point && visible[i].lightType != LightType.Spot) continue;
                Light light = visible[i].light;
                if (!light || light.shadows == LightShadows.None || light.shadowStrength <= 0) continue;
                uint mask = (uint)light.renderingLayerMask;
                bool needsBit = false, excludesBit = false;
                foreach (var renderer in selected)
                {
                    if ((light.cullingMask & (1 << renderer.gameObject.layer)) == 0 ||
                        renderer.bounds.SqrDistance(light.transform.position) > light.range * light.range) continue;
                    uint original = renderer.renderingLayerMask;
                    if ((original & mask) == 0) excludesBit = true;
                    else if ((original & ~source & mask) == 0) needsBit = true;
                }

                bool prepared = state != null && state.Prepared.TryGetValue(light, out var applied) &&
                    (uint)applied.original == mask && applied.bit == reserved;
                if (excludesBit && (needsBit || prepared || (mask & reserved) != 0))
                {
#if UNITY_EDITOR
                    if (!_warnedLayerConflict)
                        Debug.LogWarning($"Tsukuyomi retained URP shadows on {camera.name}. Reserved layers would change caster membership for {light.name}.", light);
                    _warnedLayerConflict = true;
#endif
                    return false;
                }
                if (!needsBit || (mask & reserved) != 0) continue;
                if (state == null) _punctual.Add(camera, state = new PunctualLayers());
                state.Next[light] = ((int)mask, reserved);
                ready &= prepared;
            }
            return ready;
        }

        public override void Deactivate(Camera camera)
        {
            Active = false;
            if (!ReferenceEquals(camera, null) && _pending.Remove(camera, out var originals))
                Restore(originals);
        }

        private static void Restore(Dictionary<Renderer, uint> originals)
        {
            foreach (var pair in originals)
                if (pair.Key) pair.Key.renderingLayerMask = pair.Value;
            UnityEngine.Pool.DictionaryPool<Renderer, uint>.Release(originals);
        }

        public override void Dispose()
        {
            foreach (var state in _punctual.Values) state.End();
            _punctual.Clear();
            foreach (var originals in _pending.Values) Restore(originals);
            _pending.Clear();
            _pass?.Dispose();
        }
    }
}
