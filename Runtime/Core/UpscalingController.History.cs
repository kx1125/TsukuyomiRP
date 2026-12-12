using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    // Internal only while the legacy temporal consumers are validated alongside native URP.
    internal enum UpscalerBackend { Off, FSR3, DLSS }
    internal static class TsukuyomiUpscaling
    {
        internal static int Revision => UpscalingController.GlobalRevision;
    }

    public static partial class UpscalingController
    {
        private sealed class Epoch { public int Value; }
        private static readonly ConditionalWeakTable<Camera, Epoch> Epochs = new();
        private static int s_All, s_Next;
        internal static int GlobalRevision => s_All;

        internal static int Revision(Camera camera) =>
            Epochs.TryGetValue(camera, out var epoch) ? System.Math.Max(epoch.Value, s_All) : s_All;

        public static void ResetHistory(Camera camera = null)
        {
            if (camera)
            {
                Epochs.GetOrCreateValue(camera).Value = ++s_Next;
                if (camera.TryGetComponent<UniversalAdditionalCameraData>(out var extra) && !extra.resetHistory) extra.resetHistory = true;
            }
            else if (ReferenceEquals(camera, null))
            {
                s_All = ++s_Next;
                foreach (var extra in Object.FindObjectsByType<UniversalAdditionalCameraData>(FindObjectsInactive.Include))
                    if (!extra.resetHistory) extra.resetHistory = true;
            }
        }
    }
}
