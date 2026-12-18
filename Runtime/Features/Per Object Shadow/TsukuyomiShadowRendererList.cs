using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    public sealed class TsukuyomiShadowRendererList
    {
        private readonly struct RendererEntry
        {
            public readonly Renderer Renderer;
            public readonly int DrawCallIndexStartInclusive;
            public readonly int DrawCallIndexEndExclusive;

            public RendererEntry(Renderer renderer, int drawCallIndexStartInclusive, int drawCallIndexEndExclusive)
            {
                Renderer = renderer;
                DrawCallIndexStartInclusive = drawCallIndexStartInclusive;
                DrawCallIndexEndExclusive = drawCallIndexEndExclusive;
            }
        }

        private readonly struct DrawCallData
        {
            public readonly Material Material;
            public readonly int SubmeshIndex;
            public readonly int ShaderPass;

            public DrawCallData(Material material, int submeshIndex, int shaderPass)
            {
                Material = material;
                SubmeshIndex = submeshIndex;
                ShaderPass = shaderPass;
            }
        }

        private static readonly ShaderTagId LightModeTag = new("LightMode");
        private static readonly ShaderTagId ShadowCasterTag = new("ShadowCaster");

        private readonly List<RendererEntry> _renderers = new();
        private readonly List<DrawCallData> _drawCalls = new();

        public TsukuyomiShadowBoundType BoundType;
        public Renderer RenderObject;
        public Bounds Bounds;
        public float Priority;

        public bool TryGetWorldBounds(out Bounds worldBounds, ICollection<int> outAppendRendererIndices = null)
        {
            return Collect(out worldBounds, outAppendRendererIndices, ~0, uint.MaxValue);
        }

        private bool Collect(out Bounds worldBounds, ICollection<int> outAppendRendererIndices, int layers, uint shadowLayers)
        {
            worldBounds = default;
            bool found = false;

            for (int i = 0; i < _renderers.Count; i++)
            {
                RendererEntry entry = _renderers[i];
                if (!IsEntryEnabled(entry) || (layers & (1 << entry.Renderer.gameObject.layer)) == 0 ||
                    (entry.Renderer.renderingLayerMask & shadowLayers) == 0)
                    continue;

                outAppendRendererIndices?.Add(i);

                if (!found)
                {
                    worldBounds = entry.Renderer.bounds;
                    found = true;
                }
                else if (BoundType == TsukuyomiShadowBoundType.Calculated)
                {
                    worldBounds.Encapsulate(entry.Renderer.bounds);
                }
            }

            if (found && BoundType == TsukuyomiShadowBoundType.Customized && RenderObject)
                worldBounds = ResolveCustomWorldBounds(RenderObject, Bounds);

            return found;
        }

        public void Draw(RasterCommandBuffer cmd, int rendererIndex)
        {
            RendererEntry entry = _renderers[rendererIndex];
            for (int i = entry.DrawCallIndexStartInclusive; i < entry.DrawCallIndexEndExclusive; i++)
            {
                DrawCallData drawCall = _drawCalls[i];
                cmd.DrawRenderer(entry.Renderer, drawCall.Material, drawCall.SubmeshIndex, drawCall.ShaderPass);
            }
        }

        public void Clear()
        {
            _renderers.Clear();
            _drawCalls.Clear();
        }

        public void Add(Renderer renderer)
        {
            if (!renderer)
                return;

            int submeshes = int.MaxValue;
            if (renderer is SkinnedMeshRenderer skinned)
                submeshes = skinned.sharedMesh ? skinned.sharedMesh.subMeshCount : 0;
            else if (renderer is MeshRenderer && renderer.TryGetComponent<MeshFilter>(out var filter))
                submeshes = filter.sharedMesh ? filter.sharedMesh.subMeshCount : 0;
            if (submeshes == 0) return;

            int initialDrawCallCount = _drawCalls.Count;
            List<Material> materials = UnityEngine.Pool.ListPool<Material>.Get();
            try
            {
                renderer.GetSharedMaterials(materials);
                for (int i = 0; i < materials.Count; i++)
                {
                    Material material = materials[i];
                    if (material != null && TryGetShadowCasterPass(material, out int passIndex))
                        _drawCalls.Add(new DrawCallData(material, Mathf.Min(i, submeshes - 1), passIndex));
                }

                if (_drawCalls.Count > initialDrawCallCount)
                    _renderers.Add(new RendererEntry(renderer, initialDrawCallCount, _drawCalls.Count));
            }
            catch
            {
                _drawCalls.RemoveRange(initialDrawCallCount, _drawCalls.Count - initialDrawCallCount);
                throw;
            }
            finally
            {
                UnityEngine.Pool.ListPool<Material>.Release(materials);
            }
        }

        public ReadOnly AsReadOnly()
        {
            return new ReadOnly(this);
        }

        private static bool IsEntryEnabled(RendererEntry entry)
        {
            if (entry.DrawCallIndexEndExclusive <= entry.DrawCallIndexStartInclusive || !entry.Renderer)
                return false;

#if UNITY_EDITOR
            if (UnityEditor.SceneVisibilityManager.instance.IsHidden(entry.Renderer.gameObject))
                return false;
#endif

            return entry.Renderer.enabled
                && !entry.Renderer.forceRenderingOff
                && entry.Renderer.gameObject.activeInHierarchy
                && entry.Renderer.shadowCastingMode != ShadowCastingMode.Off;
        }

        private static Bounds ResolveCustomWorldBounds(Renderer renderObject, Bounds localBounds)
        {
            Matrix4x4 m = renderObject is SkinnedMeshRenderer skin && skin.rootBone
                ? skin.rootBone.localToWorldMatrix : renderObject.localToWorldMatrix;
            Vector3 e = localBounds.extents;
            Vector3 radius = new(
                Mathf.Abs(m.m00) * e.x + Mathf.Abs(m.m01) * e.y + Mathf.Abs(m.m02) * e.z,
                Mathf.Abs(m.m10) * e.x + Mathf.Abs(m.m11) * e.y + Mathf.Abs(m.m12) * e.z,
                Mathf.Abs(m.m20) * e.x + Mathf.Abs(m.m21) * e.y + Mathf.Abs(m.m22) * e.z);
            return new Bounds(m.MultiplyPoint3x4(localBounds.center), 2 * radius);
        }

        private static bool TryGetShadowCasterPass(Material material, out int passIndex)
        {
            Shader shader = material.shader;
            for (int i = 0; shader && i < shader.passCount; i++)
            {
                if (shader.FindPassTagValue(i, LightModeTag) == ShadowCasterTag && material.GetShaderPassEnabled("ShadowCaster"))
                {
                    passIndex = i;
                    return true;
                }
            }

            passIndex = -1;
            return false;
        }

        public readonly struct ReadOnly
        {
            private readonly TsukuyomiShadowRendererList _list;

            public float Priority => _list != null ? _list.Priority : 0.0f;

            internal ReadOnly(TsukuyomiShadowRendererList list)
            {
                _list = list;
            }

            public bool TryGetWorldBounds(out Bounds worldBounds, ICollection<int> outAppendRendererIndices = null)
            {
                if (_list == null)
                {
                    worldBounds = default;
                    return false;
                }

                return _list.TryGetWorldBounds(out worldBounds, outAppendRendererIndices);
            }

            internal Renderer At(int index) => _list._renderers[index].Renderer;

            internal bool Collect(out Bounds bounds, List<int> indices, int layers, uint shadowLayers)
            {
                bounds = default;
                return _list != null && _list.Collect(out bounds, indices, layers, shadowLayers);
            }

            public void Draw(RasterCommandBuffer cmd, int rendererIndex)
            {
                _list?.Draw(cmd, rendererIndex);
            }
        }
    }
}
