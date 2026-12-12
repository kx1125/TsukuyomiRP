using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    public enum UpscalingMode { Quality, CustomScaling, Native }
    public enum UpscalingQuality { Quality, NativeAA, Balanced, Performance, UltraPerformance }
    public enum UpscalingObservation { Unknown, Bypassed, Recorded, Executed }

    public readonly struct UpscalingRequest
    {
        public readonly string Id;
        public readonly UpscalingMode Mode;
        public readonly UpscalingQuality Quality;
        public readonly float Scale;

        public UpscalingRequest(string id, UpscalingQuality quality = UpscalingQuality.Quality,
            UpscalingMode mode = UpscalingMode.Quality, float scale = 2f / 3f)
        {
            Mode = mode;
            Id = mode == UpscalingMode.Native ? "" : id;
            Quality = mode == UpscalingMode.Native ? UpscalingQuality.Quality : quality;
            Scale = mode == UpscalingMode.Native ? 1 : mode == UpscalingMode.CustomScaling ? scale : 2f / 3f;
        }

        // URP truncates width * scale. Round 5/6 upward by one float step at exact pixel boundaries.
        public const float UltraQualityScale = 0.8333334f;
        public static UpscalingRequest Native => new("", mode: UpscalingMode.Native);
        internal bool Same(in UpscalingRequest other) =>
            Id == other.Id && Mode == other.Mode && Scale == other.Scale && Quality == other.Quality;
    }

    public readonly struct UpscalerCapability
    {
        public readonly string Id;
        public readonly bool Registered, Supported, HasQualityMode, Sharpening, Temporal, DualMask;
        public readonly ReactiveMaskSource Mask;
        public readonly string Reason;
        internal UpscalerCapability(string id)
        {
            Id = id;
            Registered = UpscalerRegistry.s_RegisteredUpscalers.ContainsKey(id);
            Supported = NativeOptions.Check(id, out var api, out Reason);
            HasQualityMode = api?.hasQualityMode == true;
            Sharpening = api?.supportsSharpening == true;
            Temporal = api?.isTemporal == true;
            Mask = api?.reactiveMaskSource ?? ReactiveMaskSource.None;
            DualMask = Registered && id == "tsukuyomi.fsr3.enhanced";
        }
    }

    public readonly struct UpscalingResult
    {
        public readonly bool Accepted, Pending;
        public readonly string Reason;
        internal UpscalingResult(string reason, bool pending = false)
        { Reason = reason; Accepted = reason == null; Pending = pending; }
    }

    public struct UpscalingStatus
    {
        public string RequestedId { get; internal set; }
        public string ActiveId { get; internal set; }
        public string CameraId { get; internal set; }
        public Vector2Int Input { get; internal set; }
        public Vector2Int Output { get; internal set; }
        public UpscalingQuality? Quality { get; internal set; }
        public UpscalingObservation Observation { get; internal set; }
        public string Reason { get; internal set; }
        public bool Pending { get; internal set; }
        public int Frame { get; internal set; }
    }
}
