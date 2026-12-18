using System.Collections.Generic;
using UnityEngine;

namespace Tsukuyomi.Rendering
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Renderer))]
    public sealed class TsukuyomiPlanarReflectionPlane : MonoBehaviour
    {
        internal const string PlanarReflectionKeyword = "_TSUKUYOMI_PLANAR_REFLECTION";

        private static readonly List<TsukuyomiPlanarReflectionPlane> s_ActivePlanes = new();
        private static bool s_WarnedMultiplePlanes;

        public bool enabledInScene = true;

        [Tooltip("Detect the reflection plane normal from the thinnest axis of the Renderer mesh bounds. Plane Transform still controls the plane position when assigned.")]
        public bool autoDetectPlane = true;

        [Tooltip("Manual plane transform used when Auto Detect Plane is disabled. Its local Y axis is the plane normal.")]
        public Transform planeTransform;

        [Tooltip("Moves the detected or manual plane along its normal in world units.")]
        public float planeOffset;

        public int priority;

        [Min(0.0f)]
        public float clipPlaneOffset = 0.07f;

        public bool TryGetPlane(out Vector3 position, out Vector3 normal)
        {
            if (autoDetectPlane && TryGetMeshBounds(out Bounds localBounds))
            {
                Vector3 scaledSize = Vector3.Scale(localBounds.size, Abs(transform.lossyScale));
                position = planeTransform ? planeTransform.position : transform.position;

                if (scaledSize.x <= scaledSize.y && scaledSize.x <= scaledSize.z)
                    normal = transform.right;
                else if (scaledSize.y <= scaledSize.z)
                    normal = transform.up;
                else
                    normal = transform.forward;

                normal.Normalize();
                position += normal * planeOffset;
                return true;
            }

            Transform source = planeTransform ? planeTransform : transform;
            position = source.position;
            normal = source.up.normalized;
            position += normal * planeOffset;
            return normal.sqrMagnitude > 0.0f;
        }

        private bool TryGetMeshBounds(out Bounds bounds)
        {
            if (TryGetComponent(out MeshFilter meshFilter) && meshFilter.sharedMesh)
            {
                bounds = meshFilter.sharedMesh.bounds;
                return true;
            }

            if (TryGetComponent(out SkinnedMeshRenderer skinnedMeshRenderer) && skinnedMeshRenderer.sharedMesh)
            {
                bounds = skinnedMeshRenderer.localBounds;
                return true;
            }

            bounds = default;
            return false;
        }

        private static Vector3 Abs(Vector3 value)
        {
            return new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        }

        private void OnEnable()
        {
            if (!s_ActivePlanes.Contains(this))
                s_ActivePlanes.Add(this);
        }

        private void OnDisable() => s_ActivePlanes.Remove(this);

        private void OnValidate() => clipPlaneOffset = Mathf.Max(0.0f, clipPlaneOffset);

        internal static bool Supports(Material source)
            => source && source.shader && source.shader.keywordSpace.FindKeyword(PlanarReflectionKeyword).isValid
                && !source.IsKeywordEnabled("_ENVIRONMENTREFLECTIONS_OFF");

        private bool CanReceive(Camera camera, Plane[] frustum, List<Material> slots)
        {
            if (!TryGetComponent(out Renderer target) || !target.enabled || target.forceRenderingOff
                || !TryGetMeshBounds(out _) || !TryGetPlane(out var position, out var normal)
                || !float.IsFinite(position.sqrMagnitude) || !(normal.sqrMagnitude > 0.0f))
                return false;

            target.GetSharedMaterials(slots);
            bool visible = (camera.cullingMask & (1 << gameObject.layer)) != 0
                && GeometryUtility.TestPlanesAABB(frustum, target.bounds);
            foreach (var source in slots)
            {
                // A manually opted-in material may also have receivers outside this renderer.
                if (Supports(source) && (visible || source.IsKeywordEnabled(PlanarReflectionKeyword)))
                    return true;
            }
            return false;
        }

        public static bool TryGetActivePlane(out TsukuyomiPlanarReflectionPlane plane)
            => TrySelect(null, null, null, out plane);

        internal static bool TrySelect(Camera camera, Plane[] frustum, List<Material> slots,
            out TsukuyomiPlanarReflectionPlane plane)
        {
            plane = null;
            int activeCount = 0;
            if (camera && s_ActivePlanes.Count > 0)
                GeometryUtility.CalculateFrustumPlanes(camera, frustum);

            for (int i = s_ActivePlanes.Count - 1; i >= 0; i--)
            {
                TsukuyomiPlanarReflectionPlane candidate = s_ActivePlanes[i];
                if (!candidate)
                {
                    s_ActivePlanes.RemoveAt(i);
                    continue;
                }

                if (!candidate.enabledInScene || !candidate.isActiveAndEnabled || !candidate.gameObject.activeInHierarchy)
                    continue;

                if (camera && !candidate.CanReceive(camera, frustum, slots))
                    continue;

                activeCount++;
                if (plane == null || candidate.priority > plane.priority)
                    plane = candidate;
            }

            if (activeCount > 1 && !s_WarnedMultiplePlanes)
            {
                Debug.LogWarning("Tsukuyomi planar reflection V1 supports one active plane. The highest priority plane will be used.");
                s_WarnedMultiplePlanes = true;
            }

            return plane != null;
        }
    }

    // A single camera owns these slots until EndCamera. Other users of the same asset are untouched.
    internal sealed class PlanarReceiver : System.IDisposable
    {
        private const string Keyword = TsukuyomiPlanarReflectionPlane.PlanarReflectionKeyword;
        private readonly List<Material> _slots = new();
        private readonly List<Material> _originals = new();
        private readonly List<Material> _installed = new();
        private readonly Dictionary<Material, Material> _copies = new();
        private readonly List<Material> _unused = new();
        private readonly Plane[] _frustum = new Plane[6];
        private Renderer _owner;

        internal bool Bind(Camera camera, ResourceHub resources, out TsukuyomiPlanarReflectionPlane plane)
        {
            Restore();
            bool selected = TsukuyomiPlanarReflectionPlane.TrySelect(camera, _frustum, _slots, out plane);
            _slots.Clear();
            if (selected)
            {
                var target = plane.GetComponent<Renderer>();
                target.GetSharedMaterials(_slots);
                _originals.AddRange(_slots);
                bool changed = false;
                for (int i = 0; i < _slots.Count; i++)
                {
                    Material source = _slots[i];
                    if (!TsukuyomiPlanarReflectionPlane.Supports(source) || source.IsKeywordEnabled(Keyword))
                        continue;
                    if (!_copies.TryGetValue(source, out var copy) || !copy || copy.shader != source.shader)
                    {
                        if (copy) resources.Retire(copy);
                        copy = new Material(source) { hideFlags = HideFlags.HideAndDontSave, name = source.name + " (Planar)" };
                        _copies[source] = copy;
                    }
                    else
                        copy.CopyPropertiesFromMaterial(source);

                    copy.EnableKeyword(Keyword);
                    _slots[i] = copy;
                    changed = true;
                }
                if (changed)
                {
                    _owner = target;
                    _installed.AddRange(_slots);
                    target.SetSharedMaterials(_slots);
                }
            }

            foreach (var pair in _copies)
            {
                if (!_slots.Contains(pair.Value))
                    _unused.Add(pair.Key);
            }
            foreach (var key in _unused)
            {
                resources.Retire(_copies[key]);
                _copies.Remove(key);
            }
            _unused.Clear();
            return selected;
        }

        internal void Restore()
        {
            if (_owner)
            {
                _owner.GetSharedMaterials(_slots);
                bool changed = false;
                int count = Mathf.Min(_slots.Count, _installed.Count);
                for (int i = 0; i < count; i++)
                {
                    if (_slots[i] != _installed[i] || _installed[i] == _originals[i])
                        continue;
                    _slots[i] = _originals[i];
                    changed = true;
                }
                if (changed) _owner.SetSharedMaterials(_slots);
            }
            _owner = null;
            _slots.Clear();
            _originals.Clear();
            _installed.Clear();
        }

        public void Dispose()
        {
            Restore();
            foreach (var copy in _copies.Values) UnityEngine.Rendering.CoreUtils.Destroy(copy);
            _copies.Clear();
        }
    }
}
