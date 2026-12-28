using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    // One instance per history, not per Time.frameCount. A camera can render twice in the same frame.
    internal struct HistoryContinuity
    {
        private Camera _camera;
        private int _frame, _width, _height, _revision, _path;
        private float _scale;
        private Vector3 _position;
        private Quaternion _rotation;
        private Matrix4x4 _projection;

        // Opt in only for histories that map world positions through the previous
        // projection. Keep exact projection continuity for screen-space clients.
        bool GradualZoom(Matrix4x4 next)
        {
            if (_projection.m32 != -1 || _projection.m00 <= 0 || _projection.m11 <= 0) return false;
            float x = next.m00 / _projection.m00, y = next.m11 / _projection.m11;
            if (Mathf.Abs(x - 1) > 0.02f || Mathf.Abs(y - x) > 0.0001f) return false;
            next.m00 = _projection.m00;
            next.m11 = _projection.m11;
            return next == _projection;
        }

        internal bool Advance(UniversalCameraData data, bool allowGradualZoom = false)
        {
            Camera camera = data.camera;
            var target = data.cameraTargetDescriptor;
            var transform = camera.transform;
            var position = transform.position;
            var rotation = transform.rotation;
            var projection = camera.projectionMatrix;
            int path = TsukuyomiCameraBridge.TemporalPath(data);
            int frame = Time.frameCount;
            bool valid = ReferenceEquals(_camera, camera) && _frame == frame - 1
                && _width == target.width && _height == target.height && _scale == data.renderScale
                && _path == path && _revision == UpscalingController.Revision(camera)
                && (_projection == projection || (allowGradualZoom && GradualZoom(projection)))
                && (position - _position).sqrMagnitude <= 25f
                && Quaternion.Angle(rotation, _rotation) <= 45f
                && !TsukuyomiCameraBridge.HistoryReset(data);
            _camera = camera;
            _frame = frame;
            _width = target.width;
            _height = target.height;
            _scale = data.renderScale;
            _path = path;
            _revision = UpscalingController.Revision(camera);
            _projection = projection;
            _position = position;
            _rotation = rotation;
            return valid;
        }
    }
}
