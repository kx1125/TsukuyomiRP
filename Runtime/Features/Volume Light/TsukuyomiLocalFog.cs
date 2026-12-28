using System.Collections.Generic;
using UnityEngine;

namespace Tsukuyomi.Rendering
{
    /// <summary>Oriented local medium. The Transform sets origin, rotation and inherited scale.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("Rendering/Tsukuyomi Local Fog")]
    public sealed class TsukuyomiLocalFog : MonoBehaviour
    {
        public enum Shape { Box, Ellipsoid }
        public enum Operation { Add, Clear }

        public Shape shape = Shape.Ellipsoid;
        public Operation operation;
        [Tooltip("Full local dimensions before Transform scale, in metres.")]
        public Vector3 size = new Vector3(36, 8, 24);
        [Range(0, 1), Tooltip("Fraction of each half-axis used for the soft boundary.")]
        public float feather = 0.55f;
        [Range(0, 8), Tooltip("Density halvings from the bottom of the volume to the top, in local Y.")]
        public float heightFalloff;
        [Range(0, 1), Tooltip("Added density, or fraction removed in Clear mode. Clear is applied after all additions.")]
        public float density = 0.08f;
        [ColorUsage(false), Tooltip("Linear scattering multiplier. Does not alter extinction.")]
        public Color tint = Color.white;
        [Range(0, 1)] public float noise = 0.65f;
        [Min(0.5f), Tooltip("Size in world metres of the largest features in the moving field.")]
        public float noiseScale = 12;
        [Range(0.5f, 8), Tooltip("Vertical frequency relative to horizontal. Raise to form low, layered wisps.")]
        public float stratification = 2;
        [Tooltip("Keep higher priority fog when more than 16 volumes are visible. Ties favour nearer bounds.")]
        public int priority;

        internal const int Limit = 16, Stride = 6;
        internal static readonly List<TsukuyomiLocalFog> Active = new();
        void OnEnable()
        {
            if (!Active.Contains(this)) Active.Add(this);
        }

        void OnDisable() => Active.Remove(this);

        internal bool Visible(Camera camera, Plane[] planes, Vector3 eye, float range, out Vector2 limits)
        {
            limits = default;
            if (!isActiveAndEnabled || density <= 0 || (camera.cullingMask & (1 << gameObject.layer)) == 0 ||
                !gameObject.scene.isLoaded || Mathf.Min(size.x, Mathf.Min(size.y, size.z)) < 0.001f)
                return false;
#if UNITY_EDITOR
            if (UnityEditor.SceneManagement.EditorSceneManager.IsPreviewSceneObject(gameObject) &&
                gameObject.scene != camera.gameObject.scene) return false;
#endif
            var m = transform.localToWorldMatrix;
            var a = m.MultiplyVector(Vector3.right * size.x);
            var b = m.MultiplyVector(Vector3.up * size.y);
            var c = m.MultiplyVector(Vector3.forward * size.z);
            Vector3 extent = Abs(a) + Abs(b) + Abs(c);
            if (!float.IsFinite(extent.sqrMagnitude) || Mathf.Abs(m.determinant) < 1e-10f) return false;
            var bounds = new Bounds(m.GetColumn(3), extent);
            float distance = bounds.SqrDistance(eye);
            if (!(distance < range * range) || !GeometryUtility.TestPlanesAABB(planes, bounds)) return false;
            limits = new Vector2(Mathf.Sqrt(distance), (Abs(bounds.center - eye) + bounds.extents).magnitude);
            return true;
        }

        static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        // These affine rows take a camera-relative ray into a unit box/ball. Include inherited
        // scale (also for rotated children of nonuniform parents) and avoid large GPU translations.
        internal void Pack(Vector4[] values, int i, Vector3 eye, float weather, float noiseWeight, Vector2 limits)
        {
            Matrix4x4 m = transform.worldToLocalMatrix;
            m.SetColumn(3, (Vector4)m.MultiplyPoint3x4(eye));
            values[i] = m.GetRow(0) * (2 / size.x);
            values[i + 1] = m.GetRow(1) * (2 / size.y);
            values[i + 2] = m.GetRow(2) * (2 / size.z);
            float strength = Mathf.Clamp01(density);
            values[i + 3] = new Vector4(operation == Operation.Clear ? -strength : strength * weather,
                Mathf.Clamp01(feather), Mathf.Max(0, heightFalloff), shape == Shape.Ellipsoid ? 1 : 0);
            values[i + 4] = new Vector4(Mathf.Max(0, tint.r), Mathf.Max(0, tint.g), Mathf.Max(0, tint.b),
                Mathf.Clamp01(noise) * noiseWeight);
            values[i + 5] = new Vector4(1 / Mathf.Max(0.5f, noiseScale), limits.x, limits.y, Mathf.Clamp(stratification, 0.5f, 8));
        }

        void OnDrawGizmosSelected()
        {
            var old = Gizmos.matrix;
            Color color = Gizmos.color;
            Gizmos.color = operation == Operation.Add ? new Color(0.32f, 0.87f, 1) : new Color(1, 0.67f, 0.25f);
            Gizmos.matrix = transform.localToWorldMatrix * Matrix4x4.Scale(size);
            Outline(1);
            Gizmos.color *= new Color(1, 1, 1, 0.45f);
            if (feather > 0 && feather < 1) Outline(1 - feather);
            Gizmos.matrix = old;
            Gizmos.color = color;
        }

        void Outline(float scale)
        {
            if (shape == Shape.Ellipsoid) Gizmos.DrawWireSphere(Vector3.zero, scale * 0.5f);
            else Gizmos.DrawWireCube(Vector3.zero, Vector3.one * scale);
        }
    }
}
