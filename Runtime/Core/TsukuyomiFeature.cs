using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    [DisallowMultipleRendererFeature("Tsukuyomi")]
    public sealed class TsukuyomiFeature : ScriptableRendererFeature
    {
#if UNITY_EDITOR
        // URP prefilters before IPreprocessShaders. The profile can switch these passes per camera.
        [UnityEditor.ShaderKeywordFilter.SelectIf(true, overridePriority: true, keywordNames: new[] { "", ShaderKeywordStrings.ScreenSpaceOcclusion })]
        private const bool KeepScreenOcclusion = true;

        [UnityEditor.ShaderKeywordFilter.SelectIf(true, keywordNames: ShaderKeywordStrings.MainLightShadowScreen)]
        private const bool KeepScreenShadows = true;
#endif

        public TsukuyomiPipelineProfile Profile;

        [Tooltip("Request shared camera depth before opaque materials sample it. Reuses the URP prepass.")]
        public bool materialDepthPrepass;
        [System.NonSerialized] private MaterialDepthInput _materialDepth;

        sealed class MaterialDepthInput : ScriptableRenderPass
        {
            public MaterialDepthInput()
            {
                renderPassEvent = RenderPassEvent.AfterRenderingPrePasses;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            // URP schedules and publishes camera depth. This request has no draw or private target.
            public override void RecordRenderGraph(UnityEngine.Rendering.RenderGraphModule.RenderGraph graph,
                ContextContainer frameData) { }
        }

        // Scene-local overrides never assign the renderer asset's serialized Profile.
        internal TsukuyomiPipelineProfile ResolvedProfile
        {
            get
            {
                var clock = TsukuyomiTimeOfDay.Active;
                return clock ? clock.ResolveProfile(Profile) : Profile;
            }
        }

        [System.NonSerialized] private TsukuyomiTemporalData.Observer _observer;
        [System.NonSerialized] private TsukuyomiPipelineProfile _source;
        [System.NonSerialized] private PassSession _session;
        [System.NonSerialized] private int _revision = -1;
        [System.NonSerialized] private int _switches;
        [System.NonSerialized] private bool _callbacksRegistered, _renderingContext, _suspended;
        private readonly List<PassSession> _retired = new();

        public override void Create()
        {
            RegisterCallbacks();
            Retire(); ResetConfiguration();
            if (!_renderingContext) DisposeRetired();
        }
        [System.NonSerialized] private IPunctualShadowCull _shadowCull;
        [System.NonSerialized] private Camera _cullingCamera;

        public override void OnCameraPreCull(ScriptableRenderer renderer, in CameraData cameraData)
        {
            RestoreCull();
            if (!isActive || _suspended || !ResolvedProfile) return;
            // RendererList material choices are captured by the main cull, before AddRenderPasses.
            SynchronizeProfile();
            _session.PrepareReceivers(in cameraData);
            _shadowCull = _session.Find<IPunctualShadowCull>();
            _cullingCamera = cameraData.camera;
            try { _shadowCull?.BeforeCull(_cullingCamera); }
            catch { RestoreCull(); throw; }
        }

        private void RestoreCull()
        {
            _shadowCull?.AfterCull(_cullingCamera);
            _shadowCull = null;
            _cullingCamera = null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            RestoreCull();
            using var sample = PassProfiling.Enqueue.Measure();
            if (!isActive || _suspended)
            {
                Retire(); ResetConfiguration();
                if (!_renderingContext) DisposeRetired();
                return;
            }
            SynchronizeProfile();
            TsukuyomiTemporalData.Begin(renderingData.frameData);
            if (materialDepthPrepass && !renderingData.cameraData.isPreviewCamera)
                renderer.EnqueuePass(_materialDepth ??= new MaterialDepthInput());
            _session?.Enqueue(renderer, ref renderingData, this);
            if (TsukuyomiUpscalingBridge.Scaling(UniversalRenderPipeline.asset))
                renderer.EnqueuePass(_observer ??= new TsukuyomiTemporalData.Observer());
        }
        private void SynchronizeProfile()
        {
            // A retained renderer can resume without Create after a lifecycle transition.
            RegisterCallbacks();
            _renderingContext = true;
            var profile = ResolvedProfile;
            int switches = profile ? profile.SwitchSignature() : 0;
            if (ConfigurationChanged(profile, switches))
            {
                Retire();
                _source = profile;
                _revision = profile ? profile.Revision : -1;
                _switches = switches;
                if (profile)
                {
                    _session = new PassSession(profile);
                    foreach (var error in _session.Errors) Debug.LogError("Tsukuyomi Profile: " + error, profile);
                }
            }
        }

        private bool ConfigurationChanged(TsukuyomiPipelineProfile profile, int switches)
        {
            return !ReferenceEquals(_source, profile) || (profile && _session == null) || (!profile && _session != null)
                || (profile && (_revision != profile.Revision || switches != _switches));
        }
        private void ResetConfiguration() { _source = null; _revision = -1; _switches = 0; }
        private void Retire() { if (_session != null) { _retired.Add(_session); _session = null; } }
        private void BeginContext(ScriptableRenderContext context, List<Camera> cameras) => _renderingContext = true;
        private void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (ReferenceEquals(camera, _cullingCamera)) RestoreCull();
            _session?.EndCamera(camera);
            foreach (var session in _retired) session.EndCamera(camera);
        }
        private void EndContext(ScriptableRenderContext context, List<Camera> cameras)
        {
            RestoreCull();
            _renderingContext = false;
            // A removed camera need not render again to release its resources. Likewise, a Profile
            // edit/switch must retire the old snapshot even when no camera enqueues this feature.
            var profile = ResolvedProfile;
            if (!isActive || _suspended || ConfigurationChanged(profile, profile ? profile.SwitchSignature() : 0))
            { Retire(); ResetConfiguration(); }
            _session?.EndContext();
            DisposeRetired();
        }
        private void DisposeRetired()
        {
            foreach (var session in _retired) session.Dispose();
            _retired.Clear();
        }
        private void ReleaseRuntime()
        {
            RestoreCull();
            _renderingContext = false;
            Retire(); ResetConfiguration(); DisposeRetired();
        }
        private void SuspendRuntime() { _suspended = true; ReleaseRuntime(); }
        private void OnDisable() => Dispose();
        private void OnDestroy() => Dispose();

        private void RegisterCallbacks()
        {
            if (_callbacksRegistered) return;
            _callbacksRegistered = true;
            RenderPipelineManager.beginContextRendering += BeginContext;
            RenderPipelineManager.endContextRendering += EndContext;
            RenderPipelineManager.endCameraRendering += EndCamera;
            Application.quitting += SuspendRuntime;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Dispose;
            UnityEditor.EditorApplication.playModeStateChanged += PlayModeChanged;
            UnityEditor.EditorApplication.quitting += SuspendRuntime;
            UnityEditor.EditorApplication.update += UpdateEditorLifecycle;
#endif
        }
        private void UnregisterCallbacks()
        {
            if (!_callbacksRegistered) return;
            _callbacksRegistered = false;
            RenderPipelineManager.beginContextRendering -= BeginContext;
            RenderPipelineManager.endContextRendering -= EndContext;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            Application.quitting -= SuspendRuntime;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
            UnityEditor.EditorApplication.playModeStateChanged -= PlayModeChanged;
            UnityEditor.EditorApplication.quitting -= SuspendRuntime;
            UnityEditor.EditorApplication.update -= UpdateEditorLifecycle;
#endif
        }
#if UNITY_EDITOR
        private void PlayModeChanged(UnityEditor.PlayModeStateChange state)
        {
            // Covers disabled Domain Reload as well as the normal domain/scene reload path.
            if (state == UnityEditor.PlayModeStateChange.ExitingEditMode || state == UnityEditor.PlayModeStateChange.ExitingPlayMode)
                SuspendRuntime();
            else if (state == UnityEditor.PlayModeStateChange.EnteredEditMode || state == UnityEditor.PlayModeStateChange.EnteredPlayMode)
                _suspended = false;
        }
        private void UpdateEditorLifecycle()
        {
            // SetActive only changes a flag. An idle/paused Editor may not render another context.
            if (!_renderingContext && !isActive && (_session != null || _retired.Count != 0)) ReleaseRuntime();
        }
#endif
        protected override void Dispose(bool disposing)
        {
            UnregisterCallbacks();
            ReleaseRuntime(); _suspended = false;
            base.Dispose(disposing);
        }
    }
}
