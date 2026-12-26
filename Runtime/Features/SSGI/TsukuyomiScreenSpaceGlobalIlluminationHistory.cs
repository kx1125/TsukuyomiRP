using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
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
            UnityEngine.Rendering.Universal.UniversalCameraData cameraData)
        {
            int settingsSignature = settings.HistorySignature;
            bool consecutive = _continuity.Advance(cameraData) && _initialized
                && _settingsSignature == settingsSignature;

            // Reprojection still needs jitter continuity when no denoiser runs.
            bool reallocated = UpdateBuffer(settings.Denoise, _normalId, ref _normalDescriptorKey,
                cameraDescriptor, cameraDescriptor.width, cameraDescriptor.height, FilterMode.Point, "Tsukuyomi SSGI Normal History");
            reallocated |= UpdateBuffer(settings.Denoise, _gi0Id, ref _gi0DescriptorKey,
                cameraDescriptor, traceWidth, traceHeight, FilterMode.Bilinear, "Tsukuyomi SSGI History 0");
            reallocated |= UpdateBuffer(settings.Denoise && settings.SecondDenoiser, _gi1Id, ref _gi1DescriptorKey,
                cameraDescriptor, secondWidth, secondHeight, FilterMode.Bilinear, "Tsukuyomi SSGI History 1");

            bool valid = consecutive && !reallocated;
            PreviousViewProjection = valid ? _currentViewProjection : currentViewProjection;
            PreviousJitterUv = valid ? _currentJitterUv : currentJitterUv;
            _currentViewProjection = currentViewProjection;
            _currentJitterUv = currentJitterUv;
            _settingsSignature = settingsSignature;
            _initialized = true;
            return valid;
        }

        public RTHandle GetPreviousNormal() => GetPreviousFrameRT(_normalId);
        public RTHandle GetCurrentNormal() => GetCurrentFrameRT(_normalId);
        public RTHandle GetPreviousGi0() => GetPreviousFrameRT(_gi0Id);
        public RTHandle GetCurrentGi0() => GetCurrentFrameRT(_gi0Id);
        public RTHandle GetPreviousGi1() => GetPreviousFrameRT(_gi1Id);
        public RTHandle GetCurrentGi1() => GetCurrentFrameRT(_gi1Id);

        public override void Reset()
        {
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
