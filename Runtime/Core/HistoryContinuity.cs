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

        internal bool Advance(UniversalCameraData data)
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
                && _projection == projection && (position - _position).sqrMagnitude <= 25f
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
