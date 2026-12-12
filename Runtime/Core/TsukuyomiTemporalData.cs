using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Bridge = UnityEngine.Rendering.Universal.TsukuyomiUpscalingBridge;

namespace Tsukuyomi.Rendering
{
    /// <summary>Current invocation only. Handles must never be retained by camera history.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class TsukuyomiTemporalData : ContextItem
    {
        private sealed class History
        {
            public HistoryContinuity Continuity;
            public Matrix4x4 View, Projection;
            public Vector2 Jitter, JitterUv;
            public Vector2Int Output;
            public UpscalingStatus Status;
            public int Revision;
            public float Exposure;
        }
        private static readonly ConditionalWeakTable<Camera, History> Histories = new();
        private History _history;
        public Vector2Int Input, Output, MotionSize;
        public Vector2 JitterPixels, PreviousJitterPixels, JitterUv, PreviousJitterUv;
        public Matrix4x4 View, Projection, PreviousView, PreviousProjection;
        public TextureHandle Motion, Exposure;
        public bool TemporalAA, ResetHistory, Recorded;
        public float PreExposure, PreviousPreExposure, HistoryColorScale;
        public string ResolvedId;
        public UpscalingIO.MotionVectorDomain MotionDomain;
        public UpscalingIO.MotionVectorDirection MotionDirection;
        public bool CanAccumulate => TemporalAA && Motion.IsValid() && !ResetHistory;
        public override void Reset()
        {
            _history = null;
            Motion = Exposure = TextureHandle.nullHandle;
            ResolvedId = null;
            Recorded = false;
        }

        internal static void Begin(ContextContainer frame)
        {
            var self = frame.GetOrCreate<TsukuyomiTemporalData>();
            if (self._history != null) return;
            var data = frame.Get<UniversalCameraData>();
            var c = data.camera;
            var h = self._history = Histories.GetOrCreateValue(c);
            var desc = data.cameraTargetDescriptor;
            self.Input = self.MotionSize = new Vector2Int(desc.width, desc.height);
            self.Output = new Vector2Int(data.pixelWidth, data.pixelHeight);
            self.ResolvedId = Bridge.Resolve(data);
            self.TemporalAA = Bridge.Temporal(data);
            self.View = data.GetViewMatrix();
            self.Projection = Bridge.Projection(data);
            self.JitterPixels = Bridge.Jitter(data);
            self.JitterUv = HistoryTextureHelper.CalculateJitterUv(GL.GetGPUProjectionMatrix(data.GetProjectionMatrix(), true),
                GL.GetGPUProjectionMatrix(self.Projection, true));
            self.ResetHistory = !h.Continuity.Advance(data) || h.Output != self.Output;
            self.PreExposure = Bridge.PreExposure();
            self.PreviousPreExposure = h.Exposure;
            float ratio = self.PreExposure / h.Exposure;
            if (!(self.PreExposure > 0 && self.PreExposure < float.PositiveInfinity &&
                  ratio > 0 && ratio < float.PositiveInfinity))
                self.ResetHistory = true;
            if (self.ResetHistory && self.TemporalAA) Bridge.ResetCurrentFrame(data);
            self.HistoryColorScale = self.ResetHistory ? 1 : ratio;
            h.Exposure = self.PreExposure;
            if (self.ResetHistory) self.PreviousPreExposure = self.PreExposure;
            self.PreviousView = self.ResetHistory ? self.View : h.View;
            self.PreviousProjection = self.ResetHistory ? self.Projection : h.Projection;
            self.PreviousJitterPixels = self.ResetHistory ? self.JitterPixels : h.Jitter;
            self.PreviousJitterUv = self.ResetHistory ? self.JitterUv : h.JitterUv;
            self.MotionDomain = UpscalingIO.MotionVectorDomain.NDC;
            self.MotionDirection = UpscalingIO.MotionVectorDirection.PreviousFrameToCurrentFrame;
            h.View = self.View; h.Projection = self.Projection;
            h.Jitter = self.JitterPixels; h.JitterUv = self.JitterUv; h.Output = self.Output;
            h.Revision = UpscalingController.Revision(c);
            h.Status = new UpscalingStatus { Frame = Time.frameCount, ActiveId = Bridge.ActiveId,
                Input = self.Input, Output = self.Output, CameraId = self.ResolvedId };
        }

        public static TsukuyomiTemporalData Read(ContextContainer frame)
        {
            Begin(frame);
            var self = frame.Get<TsukuyomiTemporalData>();
            var resources = frame.Get<UniversalResourceData>();
            self.Motion = resources.motionVectorColor;
            self.Exposure = Bridge.Exposure(resources);
            if (frame.Contains<UpscalingIO>())
            {
                var io = frame.Get<UpscalingIO>();
                self.Recorded = io.context != null && io.cameraColor.IsValid() && io.postUpscaleResolution.x > 0;
                if (self.Recorded)
                {
                    self.Input = io.preUpscaleResolution;
                    self.Output = io.postUpscaleResolution;
                    self.MotionSize = io.motionVectorTextureSize;
                    self.Motion = io.motionVectorColor;
                    self.MotionDirection = io.motionVectorDirection;
                    self.MotionDomain = io.motionVectorDomain;
                    self.ResetHistory |= io.resetHistory;
                }
            }
            return self;
        }

        internal static void Fallback(ContextContainer frame, string id, string reason)
        {
            if (!frame.Contains<TsukuyomiTemporalData>()) return;
            var self = frame.Get<TsukuyomiTemporalData>();
            if (self._history == null) return;
            self._history.Status.CameraId = id;
            self._history.Status.Reason = reason;
        }

        internal static void Finish(ContextContainer frame)
        {
            var self = Read(frame);
            var camera = frame.Get<UniversalCameraData>();
            ref var status = ref self._history.Status;
            status.Input = self.Input; status.Output = self.Output;
            if (self.Recorded) status.Observation = UpscalingObservation.Recorded;
            else if (string.IsNullOrEmpty(self.ResolvedId) || Bridge.Find(self.ResolvedId)?.isTemporal == true)
            {
                status.CameraId = "";
                status.Observation = UpscalingObservation.Bypassed;
                if (!string.IsNullOrEmpty(status.ActiveId))
                    status.Reason = !camera.postProcessEnabled ? "Post-processing disabled" :
                        camera.camera.allowDynamicResolution ? "Hardware DRS" :
                        camera.cameraTargetDescriptor.msaaSamples > 1 ? "MSAA" :
                        camera.renderType == CameraRenderType.Overlay ||
                        (camera.camera.TryGetComponent<UniversalAdditionalCameraData>(out var extra) &&
                         extra.cameraStack?.Count > 0) ? "Camera stack" :
                        !self.TemporalAA ? "Camera did not enable temporal AA" : "No temporal upscaling context";
            }
        }

        internal static void Observe(Camera camera, ref UpscalingStatus status)
        {
            if (camera && Histories.TryGetValue(camera, out var h) && h.Revision == UpscalingController.Revision(camera)
                && h.Status.ActiveId == Bridge.ActiveId) status = h.Status;
        }

        internal sealed class Observer : ScriptableRenderPass
        {
            public Observer() => renderPassEvent = RenderPassEvent.AfterRendering;
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame) => Finish(frame);
        }
    }

    public static partial class UpscalingController
    {
        static partial void Observe(Camera camera, ref UpscalingStatus status) =>
            TsukuyomiTemporalData.Observe(camera, ref status);
    }
}
