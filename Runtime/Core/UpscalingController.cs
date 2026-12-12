using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Bridge = UnityEngine.Rendering.Universal.TsukuyomiUpscalingBridge;

namespace Tsukuyomi.Rendering
{
    /// <summary>Call on the Unity main thread. A selection is pipeline-wide, observations are per camera.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class UpscalingController
    {
        private sealed class Binding
        {
            public RenderPipelineAsset Original;
            public UniversalRenderPipelineAsset Copy;

            public Binding(UniversalRenderPipelineAsset source)
            {
                Original = QualitySettings.renderPipeline;
                Copy = Object.Instantiate(source);
                Copy.hideFlags = HideFlags.HideAndDontSave;
                var options = Copy.upscalerOptions;
                for (int i = 0; i < options.Count; ++i)
                {
                    if (!options[i]) continue;
                    options[i] = Object.Instantiate(options[i]);
                    options[i].hideFlags = HideFlags.HideAndDontSave;
                }
            }

            public void Release()
            {
                if (!Copy) return;
                foreach (var option in Copy.upscalerOptions) Destroy(option);
                Destroy(Copy);
            }

            private static void Destroy(Object obj)
            {
                if (!obj) return;
                if (Application.isPlaying) Object.Destroy(obj);
                else Object.DestroyImmediate(obj);
            }
        }

        private static readonly Dictionary<int, Binding> Bindings = new();
        private static UpscalingRequest? s_Request, s_Queued;
        private static bool s_Restore, s_Pending, s_Rebind;
        private static int s_Depth;
        private static string s_Failure;
        private static UniversalRenderPipeline Pipeline => RenderPipelineManager.currentPipeline as UniversalRenderPipeline;
        private static UniversalRenderPipelineAsset Asset => GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        private static readonly string[] Known = { "nvidia.dlss4", "amd.fsr4", "amd.fsr3", "unity.stp", "unity.auto", "tsukuyomi.fsr3.enhanced" };

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Initialize()
        {
            s_Depth = 0;
            RenderPipelineManager.beginContextRendering -= Begin;
            RenderPipelineManager.endContextRendering -= End;
            RenderPipelineManager.activeRenderPipelineCreated -= Created;
            RenderPipelineManager.beginContextRendering += Begin;
            RenderPipelineManager.endContextRendering += End;
            RenderPipelineManager.activeRenderPipelineCreated += Created;
            QualitySettings.activeQualityLevelChanged -= LevelChanged;
            QualitySettings.activeQualityLevelChanged += LevelChanged;
            Application.quitting -= RestoreDefaults;
            Application.quitting += RestoreDefaults;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= RestoreDefaults;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += RestoreDefaults;
            UnityEditor.EditorApplication.playModeStateChanged -= PlayChanged;
            UnityEditor.EditorApplication.playModeStateChanged += PlayChanged;
#endif
        }

#if UNITY_EDITOR
        private static void PlayChanged(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.ExitingEditMode || state == UnityEditor.PlayModeStateChange.ExitingPlayMode)
                RestoreDefaults();
        }
#endif

        public static IReadOnlyList<UpscalerCapability> GetCapabilities()
        {
            var list = new List<UpscalerCapability>();
            foreach (var id in Known) list.Add(new UpscalerCapability(id));
            foreach (var id in UpscalerRegistry.s_RegisteredUpscalers.Keys)
                if (System.Array.IndexOf(Known, id) < 0) list.Add(new UpscalerCapability(id));
            return list;
        }

        private static string Validate(in UpscalingRequest request)
        {
            var asset = Asset;
            if (!asset || Pipeline == null) return "URP is not running.";
            if (request.Mode == UpscalingMode.Native) return null;
            if ((uint)request.Mode > (uint)UpscalingMode.Native || (uint)request.Quality > (uint)UpscalingQuality.UltraPerformance)
                return "Invalid resolution mode or quality.";
            if (!(request.Scale >= 0.1f && request.Scale <= 1f)) return "Render scale must be in [0.1, 1].";
            if (!NativeOptions.Check(request.Id, out var api, out string reason)) return reason;
            if (request.Id == "amd.fsr2" && request.Quality == UpscalingQuality.NativeAA)
                return "FSR2 does not expose NativeAA.";
            var options = asset.GetUpscalerOptions(request.Id);
            if (UpscalerRegistry.s_RegisteredUpscalers[request.Id].OptionsType != null && !options)
                return "Missing URP asset options for " + request.Id;
            if (api.hasQualityMode && request.Mode == UpscalingMode.Quality && NativeOptions.Quality(options) == null)
                return "No quality mapping for " + request.Id;
            if (!api.hasQualityMode && request.Quality != UpscalingQuality.Quality)
                return "Use CustomScaling for this upscaler.";
            return null;
        }

        public static bool TryApply(in UpscalingRequest request, out UpscalingResult result)
        {
            var reason = Validate(request);
            if (reason != null) { result = new UpscalingResult(reason); return false; }
            s_Restore = false;
            if (!s_Rebind && s_Request.HasValue && s_Request.Value.Same(request) && OwnsCurrent())
            {
                s_Queued = null;
                result = new UpscalingResult(null, s_Pending);
                return true;
            }
            if (s_Depth != 0) s_Queued = request;
            else Apply(request);
            result = new UpscalingResult(null, true);
            return true;
        }

        private static bool OwnsCurrent() => Bindings.TryGetValue(QualitySettings.GetQualityLevel(), out var binding) &&
            binding.Copy && ReferenceEquals(binding.Copy, Asset);

        private static void Apply(in UpscalingRequest request)
        {
            int level = QualitySettings.GetQualityLevel();
            if (!OwnsCurrent())
            {
                if (Bindings.Remove(level, out var old)) old.Release();
                Bindings.Add(level, new Binding(Asset));
            }
            var copy = Bindings[level].Copy;
            bool native = request.Mode == UpscalingMode.Native;
            bool reinstall = !ReferenceEquals(copy, Asset) || Bridge.Scaling(copy) == native;
            if (!native && copy.GetUpscalerOptions(request.Id) is UpscalerOptions options)
            {
                options.resolutionMode = request.Mode == UpscalingMode.Quality ?
                    UpscalerResolutionMode.QualityMode : UpscalerResolutionMode.CustomScaling;
                NativeOptions.Quality(options, request.Quality);
            }
            // Switching to Native must deactivate temporal resolution even for a 1:1 input.
            // A fresh asset triggers the native constructor's ScalingMode.None path.
            UniversalRenderPipelineAsset previous = null;
            if (reinstall && ReferenceEquals(copy, Asset))
            {
                previous = copy;
                copy = Object.Instantiate(previous);
                copy.hideFlags = HideFlags.HideAndDontSave;
                Bindings[level].Copy = copy;
            }
            Bridge.Configure(copy, native, request.Scale);
            s_Request = request;
            s_Pending = true;
            s_Rebind = false;
            s_Failure = null;
            if (reinstall) QualitySettings.renderPipeline = copy;
            else Select();
            if (previous)
            {
                if (Application.isPlaying) Object.Destroy(previous);
                else Object.DestroyImmediate(previous);
            }
            ResetHistory();
        }

        private static void Select()
        {
            if (!s_Request.HasValue || !OwnsCurrent()) return;
            var request = s_Request.Value;
            if (request.Mode == UpscalingMode.Native) return;
            if (!NativeOptions.Check(request.Id, out _, out s_Failure)) return;
            if (Bridge.ActiveId != request.Id && !Pipeline.SetUpscaler(request.Id))
                s_Failure = "URP failed to select " + request.Id;
        }

        private static void LevelChanged(int before, int after)
        {
            if (s_Request.HasValue && before != after) s_Rebind = true;
        }

        private static void Created()
        {
            if (!s_Request.HasValue || !Asset || Pipeline == null) return;
            if (OwnsCurrent() && !s_Rebind) { Select(); s_Pending = true; }
            else s_Rebind = true;
        }

        private static void Begin(ScriptableRenderContext context, List<Camera> cameras)
        {
            ++s_Depth;
            if (!s_Request.HasValue || !OwnsCurrent() || s_Rebind || Pipeline == null) return;
            if (s_Pending) Select();
            s_Pending = false;
        }

        private static void End(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (s_Depth > 0 && --s_Depth > 0) return;
            if (s_Restore) { RestoreDefaults(); return; }
            var request = s_Queued ?? (s_Rebind ? s_Request : null);
            s_Queued = null;
            if (!request.HasValue) return;
            s_Rebind = false;
            s_Failure = Validate(request.Value);
            if (s_Failure == null) Apply(request.Value);
        }

        public static UpscalingStatus GetStatus(Camera camera)
        {
            var status = new UpscalingStatus();
            Observe(camera, ref status);
            status.ActiveId = Bridge.ActiveId;
            status.RequestedId = s_Queued?.Id ?? s_Request?.Id ?? Bridge.FirstChoice(Asset);
            status.Pending = s_Pending || s_Queued.HasValue || s_Rebind || s_Restore;
            if (!string.IsNullOrEmpty(status.ActiveId))
            {
                var options = Bridge.Options(Bridge.Find(status.ActiveId));
                if (options && options.resolutionMode == UpscalerResolutionMode.QualityMode)
                    status.Quality = NativeOptions.Quality(options);
            }
            status.Reason = s_Failure ?? status.Reason;
            if (!status.Pending && status.Reason == null && status.RequestedId != status.ActiveId)
                status.Reason = "URP selected a supported fallback.";
            return status;
        }

        static partial void Observe(Camera camera, ref UpscalingStatus status);

        public static void RestoreDefaults()
        {
            if (s_Depth > 0) { s_Restore = true; return; }
            s_Restore = s_Pending = s_Rebind = false;
            s_Queued = s_Request = null;
            s_Failure = null;
            if (Bindings.Count == 0) return;
            void RestoreLevel()
            {
                if (Bindings.TryGetValue(QualitySettings.GetQualityLevel(), out var binding) &&
                    ReferenceEquals(QualitySettings.renderPipeline, binding.Copy))
                    QualitySettings.renderPipeline = binding.Original;
            }
            if (Bindings.Count == 1 && Bindings.ContainsKey(QualitySettings.GetQualityLevel())) RestoreLevel();
            else QualitySettings.ForEach(RestoreLevel);
            foreach (var binding in Bindings.Values) binding.Release();
            Bindings.Clear();
            ResetHistory();
        }
    }
}
