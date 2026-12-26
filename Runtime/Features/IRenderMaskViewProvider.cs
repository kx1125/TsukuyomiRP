using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    /// <summary>Optional view capability consumed by reactive-mask passes, without knowing the producing pass type.</summary>
    public interface IRenderMaskViewProvider
    {
        bool TryGetMaskView(UniversalCameraData camera, out RenderMaskView view);
    }
    // Internal, optional extension for views that can provide same-frame culling and depth.
    // A failed or disabled view has no entry and must not reserve layers in the default list.
    internal interface IRecordedMaskViewProvider : IRenderMaskViewProvider
    {
        void Publish(ContextContainer frame, in RenderObjectView view, CullingResults culling,
            TextureHandle depth, int mask);
    }

    public struct RenderMaskView
    {
        public Matrix4x4 View, Projection;
        public int LayerMask;
        public bool UseOcclusionCulling;
    }
}
