using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

namespace Tsukuyomi.Rendering
{
    public sealed class TsukuyomiFrameResourceRegistry : ContextItem
    {
        private FrameResources _frameResources;
        private Camera _camera;
        private string _node;
        private RenderPassEvent _stage;

        internal void BeginPass(Camera camera, string node, RenderPassEvent stage)
        {
            _camera = camera;
            _node = node;
            _stage = stage;
        }

        private InvalidOperationException Conflict(string name, string producer, RenderPassEvent stage, string field)
            => new($"Tsukuyomi resource '{name}' has an incompatible descriptor ({field}). " +
                $"Camera '{(_camera ? _camera.name : "unknown")}', producer {producer} at {stage}, consumer {_node} at {_stage}.");

        internal FrameResources GetFrameResources(UnityEngine.Rendering.Universal.UniversalResourceData data)
        {
            if (_frameResources == null)
                _frameResources = new FrameResources(data, this);
            else
                _frameResources.Refresh(data);
            _frameResources.RestrictInputs(_stage);
            return _frameResources;
        }

        private readonly Dictionary<string, TextureEntry> _textures = new();
        private readonly Dictionary<string, BufferEntry> _buffers = new();

        public TextureHandle GetOrCreateTexture(RenderGraph renderGraph, string name, TextureDesc desc)
        {
            if (string.IsNullOrEmpty(name))
            {
                Debug.LogError("Tsukuyomi texture resources require a non-empty name.");
                return TextureHandle.nullHandle;
            }

            if (_textures.TryGetValue(name, out TextureEntry entry))
            {
                if (Mismatch(entry.Desc, desc) is string field)
                    throw Conflict(name, entry.Producer, entry.Stage, field);

                return entry.Handle;
            }

            desc.name = name;
            TextureHandle handle = renderGraph.CreateTexture(desc);
            _textures.Add(name, new TextureEntry(handle, desc, _node, _stage));
            return handle;
        }

        public BufferHandle GetOrCreateBuffer(RenderGraph renderGraph, string name, BufferDesc desc)
        {
            if (string.IsNullOrEmpty(name))
            {
                Debug.LogError("Tsukuyomi buffer resources require a non-empty name.");
                return BufferHandle.nullHandle;
            }

            if (_buffers.TryGetValue(name, out BufferEntry entry))
            {
                if (Mismatch(entry.Desc, desc) is string field)
                    throw Conflict(name, entry.Producer, entry.Stage, field);

                return entry.Handle;
            }

            desc.name = name;
            BufferHandle handle = renderGraph.CreateBuffer(desc);
            _buffers.Add(name, new BufferEntry(handle, desc, _node, _stage));
            return handle;
        }

        // Reads must not create resources when a producer was skipped or ordered incorrectly.
        public TextureHandle GetTexture(string name, TextureDesc? expectedDesc = null)
        {
            if (string.IsNullOrEmpty(name) || !_textures.TryGetValue(name, out TextureEntry entry))
                return TextureHandle.nullHandle;
            if (expectedDesc.HasValue && Mismatch(entry.Desc, expectedDesc.Value) is string field)
                throw Conflict(name, entry.Producer, entry.Stage, field);
            return entry.Handle;
        }

        public BufferHandle GetBuffer(string name, BufferDesc? expectedDesc = null)
        {
            if (string.IsNullOrEmpty(name) || !_buffers.TryGetValue(name, out BufferEntry entry))
                return BufferHandle.nullHandle;
            if (expectedDesc.HasValue && Mismatch(entry.Desc, expectedDesc.Value) is string field)
                throw Conflict(name, entry.Producer, entry.Stage, field);
            return entry.Handle;
        }

        public override void Reset()
        {
            _camera = null;
            _node = null;
            _textures.Clear();
            _buffers.Clear();
        }

        private static string Mismatch(TextureDesc a, TextureDesc b)
        {
            if (a.sizeMode != b.sizeMode) return "sizeMode";
            if (!a.scale.Equals(b.scale)) return "scale";
            if (a.func != b.func) return "func";
            if (a.width != b.width) return "width";
            if (a.height != b.height) return "height";
            if (a.slices != b.slices) return "slices";
            if (a.format != b.format) return "format";
            if (a.dimension != b.dimension) return "dimension";
            if (a.enableRandomWrite != b.enableRandomWrite) return "enableRandomWrite";
            if (a.msaaSamples != b.msaaSamples) return "msaaSamples";
            if (a.useMipMap != b.useMipMap) return "useMipMap";
            if (a.autoGenerateMips != b.autoGenerateMips) return "autoGenerateMips";
            if (a.filterMode != b.filterMode) return "filterMode";
            if (a.wrapMode != b.wrapMode) return "wrapMode";
            if (a.isShadowMap != b.isShadowMap) return "isShadowMap";
            if (a.anisoLevel != b.anisoLevel) return "anisoLevel";
            if (!a.mipMapBias.Equals(b.mipMapBias)) return "mipMapBias";
            if (a.bindTextureMS != b.bindTextureMS) return "bindTextureMS";
            if (a.useDynamicScale != b.useDynamicScale) return "useDynamicScale";
            if (a.useDynamicScaleExplicit != b.useDynamicScaleExplicit) return "useDynamicScaleExplicit";
            if (a.memoryless != b.memoryless) return "memoryless";
            if (a.vrUsage != b.vrUsage) return "vrUsage";
            if (a.enableShadingRate != b.enableShadingRate) return "enableShadingRate";
            if (a.fastMemoryDesc.inFastMemory != b.fastMemoryDesc.inFastMemory) return "fastMemoryDesc.inFastMemory";
            if (a.fastMemoryDesc.flags != b.fastMemoryDesc.flags) return "fastMemoryDesc.flags";
            if (!(a.fastMemoryDesc.residencyFraction.Equals(b.fastMemoryDesc.residencyFraction))) return "fastMemoryDesc.residencyFraction";
            if (a.fallBackToBlackTexture != b.fallBackToBlackTexture) return "fallBackToBlackTexture";
            if (a.disableFallBackToImportedTexture != b.disableFallBackToImportedTexture) return "disableFallBackToImportedTexture";
            if (a.clearBuffer != b.clearBuffer) return "clearBuffer";
            if (!a.clearColor.Equals(b.clearColor)) return "clearColor";
            if (a.discardBuffer != b.discardBuffer) return "discardBuffer";
            return null;
        }

        private static string Mismatch(BufferDesc a, BufferDesc b)
        {
            if (a.count != b.count) return "count";
            if (a.stride != b.stride) return "stride";
            if (a.target != b.target) return "target";
            if (a.usageFlags != b.usageFlags) return "usageFlags";
            return null;
        }

        private readonly struct TextureEntry
        {
            public readonly TextureHandle Handle;
            public readonly TextureDesc Desc;

            public readonly string Producer;
            public readonly RenderPassEvent Stage;

            public TextureEntry(TextureHandle handle, TextureDesc desc, string producer, RenderPassEvent stage)
            {
                Producer = producer;
                Stage = stage;
                Handle = handle;
                Desc = desc;
            }
        }

        private readonly struct BufferEntry
        {
            public readonly BufferHandle Handle;
            public readonly BufferDesc Desc;

            public readonly string Producer;
            public readonly RenderPassEvent Stage;

            public BufferEntry(BufferHandle handle, BufferDesc desc, string producer, RenderPassEvent stage)
            {
                Producer = producer;
                Stage = stage;
                Handle = handle;
                Desc = desc;
            }
        }
    }
}
