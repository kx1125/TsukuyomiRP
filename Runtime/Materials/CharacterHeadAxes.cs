using UnityEngine;

namespace Tsukuyomi.Rendering.CharacterNPR
{
    /// <summary>Supplies the face frame per renderer while preserving shared materials.</summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Rendering/Tsukuyomi/Character Head Axes")]
    public sealed class CharacterHeadAxes : MonoBehaviour
    {
        public Transform head;
        public Vector3 forwardLocal = Vector3.forward;
        public Vector3 upLocal = Vector3.up;
        public Renderer[] targets;

        static readonly int ForwardId = Shader.PropertyToID("_NprHeadForward");
        static readonly int RightId = Shader.PropertyToID("_NprHeadRight");
        MaterialPropertyBlock block;
        Renderer[] bound;
        Vector3 lastForward, lastRight;
        bool dirty;

        void OnEnable() => Refresh();
        void OnValidate() => dirty = true;
        void OnDisable() => Clear();
        void LateUpdate() => UpdateAxes();

        /// <summary>Reapply the axes after an external update to the renderer property block.</summary>
        public void Refresh()
        {
            dirty = true;
            UpdateAxes();
        }

        bool TargetsChanged()
        {
            if (bound == null || bound.Length != targets.Length) return true;
            for (int i = 0; i < targets.Length; i++)
                if (bound[i] != targets[i]) return true;
            return false;
        }

        void UpdateAxes()
        {
            if (!isActiveAndEnabled) return;
            if (!head || targets == null || targets.Length == 0)
            {
                Clear();
                return;
            }

            Vector3 forward = head.TransformDirection(forwardLocal).normalized;
            Vector3 right = Vector3.Cross(head.TransformDirection(upLocal), forward).normalized;
            if (forward.sqrMagnitude == 0 || right.sqrMagnitude == 0)
            {
                Clear();
                return;
            }

            if (TargetsChanged())
            {
                // The Inspector can replace an array element without replacing the array.
                Clear();
                bound = (Renderer[])targets.Clone();
                dirty = true;
            }
            if (!dirty && forward == lastForward && right == lastRight) return;
            Write(new Vector4(forward.x, forward.y, forward.z, 1), new Vector4(right.x, right.y, right.z, 1));
            lastForward = forward;
            lastRight = right;
            dirty = false;
        }

        void Write(Vector4 forward, Vector4 right)
        {
            block ??= new MaterialPropertyBlock();
            foreach (Renderer target in bound)
            {
                if (!target) continue;
                target.GetPropertyBlock(block);
                block.SetVector(ForwardId, forward);
                block.SetVector(RightId, right);
                target.SetPropertyBlock(block);
            }
        }

        void Clear()
        {
            if (bound == null) return;
            Write(Vector4.zero, Vector4.zero);
            bound = null;
        }
    }
}
