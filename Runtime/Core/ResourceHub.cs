using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System;
using System.Collections.Generic;

namespace Tsukuyomi.Rendering
{
    public sealed class ResourceHub : IDisposable
    {
        private readonly Dictionary<string, HistoryEntry> _historyTextures = new();
        private readonly Dictionary<string, GraphicsBuffer> _persistentBuffers = new();
        private readonly Dictionary<Camera, ResourceHub> _cameras = new();
        private readonly List<Camera> _destroyedCameras = new();
        private Dictionary<RenderObjectPass, Camera> _objectCullCameras;
        private UniversalCameraData _cameraData;
        private ulong _invocation;
        private List<RTHandle> _retiredTextures;
        private List<GraphicsBuffer> _retiredBuffers;
        private List<Material> _retiredMaterials;

        // Unity 6.7 keys LODGroup selection and fade by the camera in CameraProperties.
        // This hub is scoped to the source camera. A disabled camera provides a distinct
        // culling identity per additional view without submitting another camera render.
        internal Camera GetObjectCullCamera(RenderObjectPass pass)
        {
            _objectCullCameras ??= new();
            if (_objectCullCameras.TryGetValue(pass, out var camera) && camera)
                return camera;
            var go = new GameObject("Tsukuyomi Object Cull") { hideFlags = HideFlags.HideAndDontSave };
            go.SetActive(false);
            camera = go.AddComponent<Camera>();
            camera.enabled = false;
            go.SetActive(true);
            _objectCullCameras[pass] = camera;
            return camera;
        }

        internal void BeginCamera(UniversalCameraData data)
        {
            _cameraData = data;
            ++_invocation;
        }

        // A previous pass may already have imported the replaced resource into the executing graph.
        internal void Retire(RTHandle handle)
        {
            if (_cameraData == null) handle.Release();
            else (_retiredTextures ??= new()).Add(handle);
        }

        internal void Retire(Material material)
        {
            // Receiver substitution happens before BeginCamera. The previous cull may still own a copy.
            (_retiredMaterials ??= new()).Add(material);
        }

        private void Retire(GraphicsBuffer buffer)
        {
            if (_cameraData == null) buffer.Dispose();
            else (_retiredBuffers ??= new()).Add(buffer);
        }

        internal void EndContext()
        {
            _cameraData = null;
            if (_retiredTextures != null)
            {
                foreach (var handle in _retiredTextures) handle.Release();
                _retiredTextures.Clear();
            }
            if (_retiredMaterials != null)
            {
                foreach (var material in _retiredMaterials) CoreUtils.Destroy(material);
                _retiredMaterials.Clear();
            }
            if (_retiredBuffers != null)
            {
                foreach (var buffer in _retiredBuffers) buffer.Dispose();
                _retiredBuffers.Clear();
            }
            foreach (var child in _cameras.Values) child.EndContext();
        }

        /// <summary>Bridge contexts receive this camera-specific hub.</summary>
        public ResourceHub ForCamera(Camera camera)
        {
            if (!camera)
                throw new ArgumentNullException(nameof(camera));
            if (!_cameras.TryGetValue(camera, out ResourceHub resources))
            {
                resources = new ResourceHub();
                _cameras.Add(camera, resources);
            }
            return resources;
        }

        public void ReleaseCamera(Camera camera)
        {
            if (ReferenceEquals(camera, null) || !_cameras.TryGetValue(camera, out ResourceHub resources))
                return;
            resources.Dispose();
            _cameras.Remove(camera);
        }

        public void ReleaseDestroyedCameras()
        {
            _destroyedCameras.Clear();
            foreach (Camera camera in _cameras.Keys)
                if (!camera)
                    _destroyedCameras.Add(camera);
            foreach (Camera camera in _destroyedCameras)
                ReleaseCamera(camera);
            _destroyedCameras.Clear();
        }

        public RTHandle GetOrCreateHistoryTexture(string key, in RenderTextureDescriptor desc)
        {
            return GetOrCreateHistoryTexture(key, desc, out _);
        }

        /// <param name="reallocated">True on first access after allocation or invalidation. Initialize before reading.</param>
        public RTHandle GetOrCreateHistoryTexture(string key, in RenderTextureDescriptor desc, out bool reallocated)
            => GetOrCreateHistoryTexture(key, desc, out reallocated, allowGradualZoom: false);

        internal RTHandle GetOrCreateHistoryTexture(string key, in RenderTextureDescriptor desc,
            out bool reallocated, bool allowGradualZoom)
        {
            ValidateKey(key);
            if (_historyTextures.TryGetValue(key, out HistoryEntry entry)
                && entry.Descriptor.Equals(desc)
                && entry.Handle.rt != null && entry.Handle.rt.IsCreated())
            {
                reallocated = _cameraData != null && entry.Invocation != _invocation
                    && !entry.Continuity.Advance(_cameraData, allowGradualZoom);
                entry.Invocation = _invocation;
                return entry.Handle;
            }

            // Preserve the full descriptor, including array slices, UAV, mip and depth settings.
            var texture = new RenderTexture(desc) { name = key, hideFlags = HideFlags.HideAndDontSave };
            if (!texture.Create())
            {
                CoreUtils.Destroy(texture);
                throw new InvalidOperationException($"Could not create Tsukuyomi history texture '{key}'.");
            }
            RTHandle handle = RTHandles.Alloc(texture, transferOwnership: true);
            if (entry != null) Retire(entry.Handle);
            var replacement = new HistoryEntry(handle, desc) { Invocation = _invocation };
            if (_cameraData != null) replacement.Continuity.Advance(_cameraData);
            _historyTextures[key] = replacement;
            reallocated = true;
            return handle;
        }

        public GraphicsBuffer GetOrCreateBuffer(string key, int count, int stride)
        {
            ValidateKey(key);
            if (_persistentBuffers.TryGetValue(key, out GraphicsBuffer buffer)
                && buffer.IsValid() && buffer.count == count && buffer.stride == stride)
                return buffer;

            var replacement = new GraphicsBuffer(GraphicsBuffer.Target.Structured, count, stride);
            if (buffer != null) Retire(buffer);
            _persistentBuffers[key] = replacement;
            return replacement;
        }

        /// <summary>Call on a camera cut or temporal discontinuity before recording the graph.</summary>
        public void ResetHistory()
        {
            foreach (HistoryEntry entry in _historyTextures.Values)
                Retire(entry.Handle);
            _historyTextures.Clear();
        }

        public void Dispose()
        {
            EndContext();
            ResetHistory();

            foreach (var buffer in _persistentBuffers.Values)
                buffer.Dispose();

            _persistentBuffers.Clear();
            if (_objectCullCameras != null)
            {
                foreach (var camera in _objectCullCameras.Values)
                    if (camera) CoreUtils.Destroy(camera.gameObject);
                _objectCullCameras.Clear();
            }
            foreach (ResourceHub cameraResources in _cameras.Values)
                cameraResources.Dispose();
            _cameras.Clear();
            _destroyedCameras.Clear();
        }

        private static void ValidateKey(string key)
        {
            if (string.IsNullOrEmpty(key))
                throw new ArgumentException("Persistent resources require a non-empty key.", nameof(key));
        }

        private sealed class HistoryEntry
        {
            public readonly RTHandle Handle;
            public readonly RenderTextureDescriptor Descriptor;
            internal HistoryContinuity Continuity;
            internal ulong Invocation;

            public HistoryEntry(RTHandle handle, RenderTextureDescriptor descriptor)
            {
                Handle = handle;
                Descriptor = descriptor;
            }
        }
    }
}
