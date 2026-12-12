using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityRhi;
using UnityRhi.Dlss.Urp;

namespace Tsukuyomi.Rendering
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NeuralRenderingRuntime
    {
        public static string Reason { get; private set; } = "Disabled";
        public static bool Submitted { get; private set; }
        public static int Submissions { get; private set; }
        private static string _fault;
        private static int _depth;
        private static readonly Queue<Action> Deferred = new();

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Init()
        {
            Shutdown();
            RenderPipelineManager.beginContextRendering -= Begin;
            RenderPipelineManager.endContextRendering -= End;
            RenderPipelineManager.beginContextRendering += Begin;
            RenderPipelineManager.endContextRendering += End;
            Application.quitting -= Shutdown;
            Application.quitting += Shutdown;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Shutdown;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Shutdown;
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlay;
            UnityEditor.EditorApplication.playModeStateChanged += OnPlay;
#endif
        }
#if UNITY_EDITOR
        private static void OnPlay(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.ExitingEditMode || state == UnityEditor.PlayModeStateChange.ExitingPlayMode)
                Shutdown();
        }
#endif
        private static void Shutdown()
        {
            _depth = 0;
            DlssNrBackend.ShutdownAll();
            Drain();
            _fault = null;
            Submissions = 0;
            SetNrStatus(false, "Disabled");
        }
        private static void Begin(ScriptableRenderContext context, List<Camera> cameras) => ++_depth;
        private static void End(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (_depth > 0) --_depth;
            if (_depth == 0) Drain();
        }
        private static void Drain()
        {
            while (Deferred.Count > 0) Deferred.Dequeue()();
        }
        internal static void RetireResources(Action release)
        {
            if (_depth == 0) release();
            else Deferred.Enqueue(release);
        }
        public static string DeviceReason()
        {
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D12) return "D3D12 required";
            try
            {
                if (RhiCore.NativeApiVersion != 10) return "Unexpected UnityRHI ABI " + RhiCore.NativeApiVersion;
                if (!RhiCore.IsD3D12Active) return "UnityRHI ABI 10 has no active D3D12 device";
                if (!RhiCore.IsDlssNrAvailable) return $"NGX NR unavailable, initialization 0x{RhiCore.DlssNrInitResult:X8}";
                if (!SystemInfo.IsFormatSupported(UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat,
                        UnityEngine.Experimental.Rendering.GraphicsFormatUsage.LoadStore)) return "RGBA16F UAV unsupported";
                return null;
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is BadImageFormatException)
            { return e.Message; }
        }
        internal static bool CanRunNeuralRendering(Camera camera, bool hdr, out string reason)
        {
            var volume = VolumeManager.instance.stack?.GetComponent<DlssNrVolume>();
            if (volume == null || !volume.IsActive()) { _fault = null; reason = "Neural Rendering volume disabled"; return false; }
            reason = _fault;
            if (reason != null) return false;
            if (hdr || camera.stereoEnabled) reason = "Only SDR mono is supported by this extension";
            else if (UpscalingController.GetStatus(camera).ActiveId != "nvidia.dlss4") reason = "Native DLSS is inactive";
            else reason = DeviceReason();
            return reason == null;
        }
        internal static bool FailedNgxResult(int result) => (unchecked((uint)result) & 0xFFF00000u) == 0xBAD00000u || result < 0;
        internal static void ReportNrFailure(string message) { _fault = message; SetNrStatus(false, message); }
        internal static void SetNrStatus(bool submitted, string reason)
        {
            Submitted = submitted;
            Reason = reason;
            if (submitted) ++Submissions;
        }
    }
}
