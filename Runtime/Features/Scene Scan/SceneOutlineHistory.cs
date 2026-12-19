using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    internal sealed class SceneOutlineHistory : BufferedTextureHistory
    {
        private int _coverageId, _depthId;
        private Hash128 _coverageKey, _depthKey;
        private SceneOutlineTemporal _owner;
        private bool _scanActive;
        private HistoryContinuity _continuity;
        private int _signature;
        private Matrix4x4 _projection, _view;
        private Vector2 _jitter;

        internal RTHandle Coverage => GetCurrentFrameRT(_coverageId);
        internal RTHandle PreviousCoverage => GetPreviousFrameRT(_coverageId);
        internal RTHandle Depth => GetCurrentFrameRT(_depthId);
        internal RTHandle PreviousDepth => GetPreviousFrameRT(_depthId);

        public override void OnCreate(BufferedRTHandleSystem storage, uint typeId)
        {
            base.OnCreate(storage, typeId);
            _coverageId = MakeId(0);
            _depthId = MakeId(1);
        }

        internal bool Begin(SceneOutlineTemporal owner, UnityEngine.Rendering.Universal.UniversalCameraData cameraData, in RenderTextureDescriptor target,
            int signature, Matrix4x4 projection, Matrix4x4 view, Vector2 jitter, bool scanActive,
            bool resetHistory, GraphicsFormat depthFormat,
            out Matrix4x4 previousView, out Vector2 jitterDelta, out bool resetScan)
        {
            var coverage = TextureDescriptors.HistoryColor(target, target.width, target.height, GraphicsFormat.R16G16B16A16_SFloat);
            var depth = TextureDescriptors.HistoryColor(target, target.width, target.height, depthFormat);
            bool resized = EnsureAllocated(_coverageId, ref _coverageKey, ref coverage, FilterMode.Bilinear, "SceneOutlineCoverage")
                | EnsureAllocated(_depthId, ref _depthKey, ref depth, FilterMode.Point, "SceneOutlineEyeDepth");
            bool valid = _continuity.Advance(cameraData) && !resetHistory && !resized && ReferenceEquals(_owner, owner)
                && _signature == signature && _projection == projection;
            previousView = valid ? _view : view;
            jitterDelta = valid ? _jitter - jitter : Vector2.zero;
            resetScan = !valid || _scanActive != scanActive;
            _scanActive = scanActive;
            _owner = owner;
            _signature = signature;
            _projection = projection;
            _view = view;
            _jitter = jitter;
            return valid;
        }

        internal void Release(SceneOutlineTemporal owner)
        {
            if (ReferenceEquals(owner, _owner)) Reset();
        }

        public override void Reset()
        {
            ReleaseHistoryFrameRT(_coverageId);
            ReleaseHistoryFrameRT(_depthId);
            _coverageKey = _depthKey = default;
            _owner = null;
            _continuity = default;
        }
    }
}
