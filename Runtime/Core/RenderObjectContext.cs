using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

namespace Tsukuyomi.Rendering
{
    public sealed class RenderObjectContext
    {
        public Camera Camera => CameraData.camera;
        public UniversalCameraData CameraData { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public float Aspect => (float)Width / Height;

        internal bool HasView { get; private set; }
        internal bool UsesCameraView { get; private set; }
        internal Rect DefaultViewport { get; private set; }
        internal RenderObjectView DrawView { get; private set; }

        internal RenderObjectContext() { }

        internal void Reset(UniversalCameraData cameraData, Rect viewport)
        {
            CameraData = cameraData;
            DefaultViewport = viewport;
            Width = Mathf.Max(1, Mathf.RoundToInt(viewport.width));
            Height = Mathf.Max(1, Mathf.RoundToInt(viewport.height));
            DrawView = default;
            HasView = UsesCameraView = false;
        }

        // Draw with URP's camera cull results, active depth and current GPU matrices.
        public void UseCameraView()
        {
            SetViewProjectionMatrices(CameraData.GetViewMatrix(), CameraData.GetProjectionMatrix(), CameraData.worldSpaceCameraPos);
            UsesCameraView = true;
        }

        public void SetViewProjectionMatrices(Matrix4x4 viewMatrix, Matrix4x4 projectionMatrix, Vector3 cameraPosition)
            => SetViewProjectionMatrices(viewMatrix, projectionMatrix, cameraPosition, DefaultViewport);

        public void SetViewProjectionMatrices(Matrix4x4 viewMatrix, Matrix4x4 projectionMatrix,
            Vector3 cameraPosition, Rect viewport)
            => SetView(new RenderObjectView(viewMatrix, projectionMatrix, cameraPosition, viewport));

        internal void SetView(in RenderObjectView view)
        {
            DrawView = view;
            HasView = true;
            UsesCameraView = false;
        }
    }

    // Value type copied into graph pass data. No camera or graph handle survives in the view.
    internal struct RenderObjectView
    {
        internal Matrix4x4 View, Projection, CullingProjection;
        internal Vector3 Position;
        internal Rect Viewport;
        internal float Near, Far;

        internal RenderObjectView(Matrix4x4 view, Matrix4x4 projection, Vector3 position, Rect viewport)
        {
            View = view;
            Projection = CullingProjection = projection;
            Position = position;
            Viewport = viewport;
            Near = Far = 0;
        }

        internal bool IsValid => Viewport.width > 0 && Viewport.height > 0 &&
            float.IsFinite(Viewport.xMax) && float.IsFinite(Viewport.yMax) &&
            float.IsFinite(Position.sqrMagnitude) && Invertible(View) && Invertible(Projection) &&
            Invertible(CullingProjection);

        private static bool Invertible(Matrix4x4 matrix)
        {
            float determinant = matrix.determinant;
            return float.IsFinite(determinant) && determinant != 0;
        }

        internal bool TryCull(Camera camera, CullContextData cull, int mask, bool occlusion,
            Plane[] planes, out CullingResults results, Camera viewCamera = null)
        {
            results = default;
            if (mask == 0 || !IsValid || !camera.TryGetCullingParameters(out var parameters))
                return false;
            // The camera's original planes and LOD projection survive a cullingMatrix assignment.
            var vp = CullingProjection * View;
            if (viewCamera)
            {
                // Retain the source camera's scene mask, layer distances and culling flags.
                // Changing lodParameters alone still reuses the world's LOD in Unity 6.7.
                viewCamera.CopyFrom(camera);
                viewCamera.enabled = false;
                viewCamera.targetTexture = null;
                viewCamera.transform.SetPositionAndRotation(Position, camera.transform.rotation);
                viewCamera.cullingMask = mask;
                viewCamera.orthographic = Projection.m33 == 1f;
                if (Far > Near && Near > 0f)
                {
                    viewCamera.nearClipPlane = Near;
                    viewCamera.farClipPlane = Far;
                }
                viewCamera.worldToCameraMatrix = View;
                viewCamera.projectionMatrix = CullingProjection;
                viewCamera.cullingMatrix = vp;
                if (!viewCamera.TryGetCullingParameters(out var isolated)) return false;
                parameters.cameraProperties = isolated.cameraProperties;
            }
            parameters.cullingMatrix = vp;
            GeometryUtility.CalculateFrustumPlanes(vp, planes);
            parameters.cullingPlaneCount = planes.Length;
            for (int i = 0; i < planes.Length; ++i)
                parameters.SetCullingPlane(i, planes[i]);
            parameters.origin = Position;
            parameters.cullingMask = unchecked((uint)mask);
            // Preserve the legacy CPU visibility opt-out. GRD occlusion is configured separately.
#pragma warning disable CS0618
            if (!occlusion) parameters.cullingOptions &= ~CullingOptions.OcclusionCull;
#pragma warning restore CS0618

            var lod = parameters.lodParameters;
            lod.cameraPosition = Position;
            lod.cameraPixelHeight = Mathf.Max(1, Mathf.RoundToInt(Viewport.height));
            lod.isOrthographic = parameters.isOrthographic = CullingProjection.m33 == 1f;
            float halfHeight = 1f / Mathf.Abs(Projection.m11);
            if (lod.isOrthographic) lod.orthoSize = halfHeight;
            else lod.fieldOfView = 2 * Mathf.Atan(halfHeight) * Mathf.Rad2Deg;
            parameters.lodParameters = lod;
            results = cull.Cull(ref parameters);
            return true;
        }
    }

    internal struct RenderObjectState
    {
        internal RenderObjectView View;
        internal Rect RestoreViewport;
        internal UniversalCameraData Camera;
        internal UniversalGlobalShaderData Globals;
        internal TextureHandle Target;

        internal bool Begin(RasterGraphContext graph)
        {
            bool flipped = TsukuyomiCameraBridge.TargetFlipped(graph, Target);
            graph.cmd.SetViewport(View.Viewport);
            float near = View.Near, far = View.Far;
            if (far <= near)
            {
                var planes = View.Projection.decomposeProjection;
                near = planes.zNear;
                far = planes.zFar;
            }
            TsukuyomiCameraBridge.BeginObjectView(graph.cmd, Globals, View.View, View.Projection,
                View.Position, near, far, flipped);
            return flipped;
        }

        internal void End(RasterGraphContext graph, bool flipped)
        {
            TsukuyomiCameraBridge.EndObjectView(graph, Globals, Camera, flipped);
            graph.cmd.SetViewport(RestoreViewport);
        }
    }
}
