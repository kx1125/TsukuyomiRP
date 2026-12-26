using System;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.Scripting.APIUpdating;
using UnityEngine;

namespace Tsukuyomi.Rendering
{
    [Serializable, InjectionPoint(InjectionPoint.BeforePostProcess)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Tsukuyomi.Rendering", "Tsukuyomi.Rendering", "FirstPersonPlugin")]
    public sealed class FirstPersonPass : RenderPassDefinition
    {
        [UnityEngine.Range(1, 179)] public float FieldOfView = 60;
        [UnityEngine.Min(.001f)] public float NearClipPlane = .01f;
        [UnityEngine.Min(.002f)] public float FarClipPlane = 1000;
        public string CameraTag = "MainCamera";
        public UnityEngine.LayerMask CullingMask = 1 << 6;
        public bool RenderOpaque = true;
        public bool RenderTransparent = true;
        public bool UseOcclusionCulling = true;
        public override bool AllowMultiple => true;
        public FirstPersonPass() => InjectionPoint = InjectionPoint.BeforePostProcess;
        public override string Name => "First Person View";
        public override IRenderPassRuntime CreateRuntime()
            => new FirstPersonViewPass
            { FieldOfView = FieldOfView, NearClipPlane = NearClipPlane, FarClipPlane = FarClipPlane,
                CameraTag = CameraTag, CullingMask = CullingMask, RenderOpaque = RenderOpaque,
                RenderTransparent = RenderTransparent, UseOcclusionCulling = UseOcclusionCulling,
                InjectionPoint = InjectionPoint };
    }

    [System.Serializable]
    [InjectionPoint(InjectionPoint.BeforePostProcess)]
    [MovedFrom(true, "Tsukuyomi.Rendering", "Tsukuyomi.Rendering", "TsukuyomiFirstPersonViewPass")]
    internal sealed class FirstPersonViewPass : RenderObjectPass, IRecordedMaskViewProvider
    {
        [Range(1.0f, 179.0f)]
        public float FieldOfView = 60.0f;

        [Min(0.001f)]
        public float NearClipPlane = 0.01f;

        [Min(0.002f)]
        public float FarClipPlane = 1000.0f;

        public string CameraTag = "MainCamera";

        public override string Name => "FirstPersonViewPass";

        public override void PrepareRecording(in PassCameraContext context, ref RenderingData data) => ValidateSettings();

        [NonSerialized] private string _resolvedTag;
        [NonSerialized] private TagHandle _tag;
        [NonSerialized] private bool _tagValid;

        public override void ValidateSettings()
        {
            base.ValidateSettings();
            FieldOfView = Mathf.Clamp(FieldOfView, 1.0f, 179.0f);
            NearClipPlane = Mathf.Max(0.001f, NearClipPlane);
            FarClipPlane = Mathf.Max(NearClipPlane + 0.001f, FarClipPlane);
            CameraTag ??= string.Empty;
        }

        private bool Supports(UniversalCameraData data)
        {
            Camera camera = data?.camera;
            if (!camera || camera.cameraType != CameraType.Game || data.renderType != CameraRenderType.Base ||
                camera.stereoEnabled || !float.IsFinite(FieldOfView) || !float.IsFinite(NearClipPlane) ||
                !float.IsFinite(FarClipPlane) || FarClipPlane <= NearClipPlane)
                return false;

            if (string.IsNullOrEmpty(CameraTag)) return true;
            if (CameraTag != _resolvedTag)
            {
                _resolvedTag = CameraTag;
                _tagValid = false;
                try
                {
                    _tag = TagHandle.GetExistingTag(CameraTag);
                    _tagValid = true;
                }
                catch (UnityException)
                {
                    Debug.LogWarning($"Tsukuyomi: undefined First Person camera tag '{CameraTag}'. Skipping this view.");
                }
            }
            return _tagValid && camera.CompareTag(_tag);
        }

        protected override bool IsCameraSupported(in FrameContext frame) => Supports(frame.CameraData);

        private RenderObjectView CreateView(UniversalCameraData data, Rect viewport)
        {
            Matrix4x4 view = data.GetViewMatrix();
            Matrix4x4 projection = Matrix4x4.Perspective(FieldOfView, viewport.width / viewport.height,
                NearClipPlane, FarClipPlane);
            // URP stores temporal jitter separately from Camera.projectionMatrix. Apply it once,
            // in NDC, while keeping the union of the two frusta for edge visibility.
            Vector2 jitter = TsukuyomiCameraBridge.Jitter(data);
            Matrix4x4 draw = Matrix4x4.Translate(new Vector3(jitter.x, jitter.y, 0f)) * projection;
            projection.m00 /= 1f + Mathf.Abs(jitter.x);
            projection.m11 /= 1f + Mathf.Abs(jitter.y);
            return new RenderObjectView(view, draw, view.inverse.GetColumn(3), viewport)
            {
                CullingProjection = projection, Near = NearClipPlane, Far = FarClipPlane
            };
        }

        protected override bool Render(RenderObjectContext ctx)
        {
            ctx.SetView(CreateView(ctx.CameraData, ctx.DefaultViewport));
            return true;
        }

        void IRecordedMaskViewProvider.Publish(ContextContainer frame, in RenderObjectView view,
            CullingResults culling, TextureHandle depth, int mask)
        {
#if ENABLE_AMD && ENABLE_AMD_MODULE
            if (TsukuyomiFsr3MaskSupport.IsEnabled(frame.Get<UniversalCameraData>(), requireManual: true))
                frame.GetOrCreate<TsukuyomiFsr3FrameData>().Views[this] =
                    new RecordedMaskView { View = view, Culling = culling, Depth = depth, Mask = mask };
#endif
        }

        // Compatibility for third party consumers. The built-in manual mask pass reuses the
        // exact recorded view, culling results and depth, including subrects and dynamic resolution.
        public bool TryGetMaskView(UniversalCameraData cameraData, out RenderMaskView view)
        {
            view = default;
            ValidateSettings();
            if (!Enabled || !RenderTransparent || CullingMask.value == 0 || !Supports(cameraData)) return false;
            var desc = cameraData.cameraTargetDescriptor;
            var draw = CreateView(cameraData, new Rect(0, 0, Mathf.Max(1, desc.width), Mathf.Max(1, desc.height)));
            if (!draw.IsValid) return false;
            view = new RenderMaskView { View = draw.View, Projection = draw.Projection,
                LayerMask = CullingMask.value, UseOcclusionCulling = UseOcclusionCulling };
            return true;
        }
    }
}
