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

        struct Binding
        {
            public Renderer target;
            public bool ownsBlock;
            public Vector4 previousForward, previousRight;
        }

        MaterialPropertyBlock block;
        Binding[] bound;
        Vector3 lastForward, lastRight;
        bool dirty;

        void OnEnable() => UpdateAxes();
        void OnValidate() => dirty = true;
        void OnDisable() => Clear();
        void LateUpdate() => UpdateAxes();

        /// <summary>Call after another writer updates a renderer's property block.
        /// Shared blocks are retained when the axes are removed.</summary>
        public void Refresh() => UpdateAxes(externalWrite: true);

        bool TargetsChanged()
        {
            if (bound == null || bound.Length != targets.Length) return true;
            for (int i = 0; i < targets.Length; i++)
                if (bound[i].target != targets[i]) return true;
            return false;
        }

        void UpdateAxes(bool externalWrite = false)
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

            bool bind = TargetsChanged();
            if (bind)
            {
                // The Inspector can replace an array element without replacing the array.
                Clear();
                block ??= new MaterialPropertyBlock();
                bound = new Binding[targets.Length];
            }
            if (!bind && !dirty && !externalWrite && forward == lastForward && right == lastRight) return;

            var forwardValue = new Vector4(forward.x, forward.y, forward.z, 1);
            var rightValue = new Vector4(right.x, right.y, right.z, 1);
            for (int i = 0; i < bound.Length; i++)
            {
                var target = targets[i];
                if (!target) continue;
                target.GetPropertyBlock(block);
                if (bind || !block.HasVector(ForwardId))
                {
                    bound[i] = new Binding
                    {
                        target = target,
                        ownsBlock = block.isEmpty,
                        previousForward = block.GetVector(ForwardId),
                        previousRight = block.GetVector(RightId)
                    };
                }
                else if (externalWrite)
                {
                    // Unity cannot enumerate arbitrary properties added by another writer.
                    bound[i].ownsBlock = false;
                }
                block.SetVector(ForwardId, forwardValue);
                block.SetVector(RightId, rightValue);
                target.SetPropertyBlock(block);
            }
            lastForward = forward;
            lastRight = right;
            dirty = false;
        }

        void Clear()
        {
            if (bound == null) return;
            foreach (var binding in bound)
            {
                var target = binding.target;
                if (!target) continue;
                target.GetPropertyBlock(block);
                // Do not overwrite a replacement block or another head driver.
                var forward = block.GetVector(ForwardId);
                var right = block.GetVector(RightId);
                if (forward.w != 1 || right.w != 1 || (Vector3)forward != lastForward || (Vector3)right != lastRight)
                    continue;
                if (binding.ownsBlock)
                    target.SetPropertyBlock(null);
                else
                {
                    block.SetVector(ForwardId, binding.previousForward);
                    block.SetVector(RightId, binding.previousRight);
                    target.SetPropertyBlock(block);
                }
            }
            bound = null;
        }
    }
}
