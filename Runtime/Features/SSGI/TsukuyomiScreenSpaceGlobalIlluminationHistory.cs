using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    // Only the completion stamp persists across camera render graphs.
    internal sealed class TsukuyomiSsgiCaptureStamp
    {
        internal int Frame = -1;
        internal float PreExposure;
    }

    internal sealed class TsukuyomiScreenSpaceGlobalIlluminationHistory : BufferedTextureHistory
    {
        private object _passOwner;
        internal void BindOwner(object owner)
        {
            if (ReferenceEquals(_passOwner, owner)) return;
            Reset(); _passOwner = owner;
        }
        internal void ReleaseOwner(object owner)
        {
            if (!ReferenceEquals(_passOwner, owner)) return;
            Reset(); _passOwner = null;
        }
        private const int ReturnLifetime = 12;
        private int _turnId;
        private int _turnAge;
        private Matrix4x4 _turnProjection;
        private Vector3 _turnDirection;
        private Vector3 _turnPosition;
        private float _turnExposure;

        internal RTHandle TurnSnapshot => GetCurrentFrameRT(_turnId);

        internal enum TurnAction
        {
            None,
            Save,
            Restore
        }

        private void DiscardTurn()
        {
            if (TurnSnapshot != null)
                ReleaseHistoryFrameRT(_turnId);

            _turnAge = 0;
        }

        // Only reserve storage for short, predominantly rotational excursions.
        // Never carry a snapshot across a cut, resource change or camera reset.
        internal TurnAction UpdateTurn(in RenderTextureDescriptor camera, int width, int height,
            TsukuyomiTemporalData temporal, bool valid, out Matrix4x4 snapshotProjection, out float exposure)
        {
            snapshotProjection = Matrix4x4.identity;
            exposure = 1f;
            if (!valid || !temporal.CanAccumulate || camera.useDynamicScale)
            {
                DiscardTurn();
                return TurnAction.None;
            }

            Vector3 forward = temporal.View.GetRow(2);
            Vector3 previous = temporal.PreviousView.GetRow(2);
            bool rapid = Vector3.Dot(previous, forward) < 0.99f;
            Vector3 position = temporal.View.inverse.GetColumn(3);
            const float maxTranslation = 0.10f;
            if (TurnSnapshot != null)
            {
                if (_turnAge == 0 || _turnAge >= ReturnLifetime)
                    DiscardTurn();
                else
                    ++_turnAge;
            }

            if (!rapid)
                return TurnAction.None;

            Vector3 priorPosition = temporal.PreviousView.inverse.GetColumn(3);
            if (_turnAge > 0)
            {
                if (Vector3.Distance(position, _turnPosition) > maxTranslation)
                {
                    DiscardTurn();
                    return TurnAction.None;
                }

                // Only restore on a return towards the stored field of view.
                float alignment = Vector3.Dot(_turnDirection, forward);
                if (alignment <= Vector3.Dot(_turnDirection, previous) || alignment < 0.94f)
                    return TurnAction.None;

                snapshotProjection = _turnProjection;
                exposure = temporal.PreExposure / _turnExposure;
                _turnAge = 0;
                return TurnAction.Restore;
            }

            const GraphicsFormat format = GraphicsFormat.R32G32_UInt;
            if (Vector3.Distance(position, priorPosition) > maxTranslation ||
                !SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.LoadStore))
                return TurnAction.None;

            if (TurnSnapshot == null)
            {
                var desc = TextureDescriptors.HistoryColor(camera, width, height, format);
                desc.memoryless = RenderTextureMemoryless.None;
                AllocHistoryFrameRT(_turnId, 1, ref desc, FilterMode.Point, "Tsukuyomi SSGI Turn Snapshot");
            }

            _turnProjection = PreviousViewProjection;
            _turnDirection = previous;
            _turnPosition = priorPosition;
            _turnExposure = temporal.PreviousPreExposure;
            _turnAge = 1;
            return TurnAction.Save;
        }

        private int _colorId;
        private Hash128 _colorKey;
        internal readonly TsukuyomiSsgiCaptureStamp CaptureStamp = new();
        private int _normalId;
        private int _gi0Id;
        private int _gi1Id;
        private Hash128 _normalDescriptorKey;
        private Hash128 _gi0DescriptorKey;
        private Hash128 _gi1DescriptorKey;
        private bool _initialized;
        private HistoryContinuity _continuity;
        private int _settingsSignature;
        private Matrix4x4 _currentViewProjection = Matrix4x4.identity;
        private Vector2 _currentJitterUv;

        public Matrix4x4 PreviousViewProjection { get; private set; } = Matrix4x4.identity;
        public Vector2 PreviousJitterUv { get; private set; }

        public override void OnCreate(BufferedRTHandleSystem owner, uint typeId)
        {
            base.OnCreate(owner, typeId);
            _normalId = MakeId(0);
            _gi0Id = MakeId(1);
            _gi1Id = MakeId(2);
            _colorId = MakeId(3);
            _turnId = MakeId(4);
        }

        public bool Update(
            in RenderTextureDescriptor cameraDescriptor,
            int traceWidth,
            int traceHeight,
            int secondWidth,
            int secondHeight,
            in TsukuyomiScreenSpaceGlobalIlluminationResolvedSettings settings,
            Matrix4x4 currentViewProjection,
            Vector2 currentJitterUv,
            UnityEngine.Rendering.Universal.UniversalCameraData cameraData,
            bool paired)
        {
            int settingsSignature = unchecked(settings.HistorySignature * 31 + (paired ? 1 : 0));
            bool consecutive = _continuity.Advance(cameraData) && _initialized
                && _settingsSignature == settingsSignature;
            if (!consecutive)
            {
                DiscardTurn();
            }

            // Reprojection still needs jitter continuity when no denoiser runs.
            bool reallocated = UpdateBuffer(settings.Denoise, _normalId, ref _normalDescriptorKey,
                cameraDescriptor, cameraDescriptor.width, cameraDescriptor.height, FilterMode.Point, "Tsukuyomi SSGI Normal History");
            reallocated |= UpdateBuffer(settings.Denoise, _gi0Id, ref _gi0DescriptorKey,
                cameraDescriptor, traceWidth, traceHeight, FilterMode.Bilinear, "Tsukuyomi SSGI History 0");
            reallocated |= UpdateBuffer(settings.Denoise && settings.SecondDenoiser, _gi1Id, ref _gi1DescriptorKey,
                cameraDescriptor, secondWidth, secondHeight, FilterMode.Bilinear, "Tsukuyomi SSGI History 1");

            reallocated |= UpdateColor(paired, cameraDescriptor);
            bool valid = consecutive && !reallocated;
            PreviousViewProjection = valid ? _currentViewProjection : currentViewProjection;
            PreviousJitterUv = valid ? _currentJitterUv : currentJitterUv;
            _currentViewProjection = currentViewProjection;
            _currentJitterUv = currentJitterUv;
            _settingsSignature = settingsSignature;
            _initialized = true;
            return valid;
        }

        // Screen tracing reads this allocation before the next sky capture overwrites it.
        internal RTHandle Color => GetCurrentFrameRT(_colorId);

        private bool UpdateColor(bool enabled, in RenderTextureDescriptor camera)
        {
            if (!enabled && Color == null)
                return false;

            var desc = TextureDescriptors.HistoryColor(camera, camera.width, camera.height,
                GraphicsFormat.R16G16B16A16_SFloat, randomWrite: true);
            desc.memoryless = RenderTextureMemoryless.None;
            var key = Hash128.Compute(ref desc);
            if (enabled && Color != null && _colorKey == key)
                return false;

            if (Color != null)
                ReleaseHistoryFrameRT(_colorId);

            CaptureStamp.Frame = -1;
            _colorKey = key;
            if (enabled)
                AllocHistoryFrameRT(_colorId, 1, ref desc, FilterMode.Point, "Tsukuyomi SSGI Opaque And Sky History");

            return true;
        }

        public RTHandle GetPreviousNormal() => GetPreviousFrameRT(_normalId);
        public RTHandle GetCurrentNormal() => GetCurrentFrameRT(_normalId);
        public RTHandle GetPreviousGi0() => GetPreviousFrameRT(_gi0Id);
        public RTHandle GetCurrentGi0() => GetCurrentFrameRT(_gi0Id);
        public RTHandle GetPreviousGi1() => GetPreviousFrameRT(_gi1Id);
        public RTHandle GetCurrentGi1() => GetCurrentFrameRT(_gi1Id);

        public override void Reset()
        {
            DiscardTurn();
            ReleaseHistoryFrameRT(_colorId);
            CaptureStamp.Frame = -1;
            _colorKey = default;
            ReleaseHistoryFrameRT(_normalId);
            ReleaseHistoryFrameRT(_gi0Id);
            ReleaseHistoryFrameRT(_gi1Id);
            _normalDescriptorKey = default;
            _gi0DescriptorKey = default;
            _gi1DescriptorKey = default;
            _initialized = false;
            _continuity = default;
            _settingsSignature = 0;
            _currentViewProjection = Matrix4x4.identity;
            _currentJitterUv = Vector2.zero;
            PreviousViewProjection = Matrix4x4.identity;
            PreviousJitterUv = Vector2.zero;
        }

        private bool UpdateBuffer(bool needed, int id, ref Hash128 key, in RenderTextureDescriptor camera,
            int width, int height, FilterMode filterMode, string name)
        {
            if (!needed)
            {
                if (GetCurrentFrameRT(id) != null) ReleaseHistoryFrameRT(id);
                key = default;
                return false;
            }

            var descriptor = TextureDescriptors.HistoryColor(camera, width, height, GraphicsFormat.R16G16B16A16_SFloat);
            return EnsureAllocated(id, ref key, ref descriptor, filterMode, name);
        }
    }
}
