using System;
using Unity.Profiling;

namespace Tsukuyomi.Rendering
{
    // CPU samples are inclusive. Managed deltas count only the recording thread, never other cameras' jobs.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class PassProfiling
    {
        internal static readonly Marker Enqueue = new("Tsukuyomi.AddRenderPasses");
        internal static readonly Marker Requests = new("Tsukuyomi.CollectRequirements");
        internal static readonly Marker Record = new("Tsukuyomi.Bridge.Record");

        internal readonly struct Marker
        {
            private readonly ProfilerMarker _time;
#if UNITY_EDITOR
            private readonly ProfilerCounterValue<long> _bytes;
#endif
            internal Marker(string name)
            {
                _time = new ProfilerMarker(ProfilerCategory.Render, name);
#if UNITY_EDITOR
                _bytes = new ProfilerCounterValue<long>(ProfilerCategory.Memory, name + ".GC", ProfilerMarkerDataUnit.Bytes,
                    ProfilerCounterOptions.FlushOnEndOfFrame | ProfilerCounterOptions.ResetToZeroOnFlush);
#endif
            }
            internal Scope Measure() => new(this);

            internal readonly struct Scope : IDisposable
            {
                private readonly ProfilerMarker.AutoScope _sample;
#if UNITY_EDITOR
                private readonly ProfilerCounterValue<long> _bytes;
                private readonly long _start;
#endif
                internal Scope(Marker marker)
                {
                    _sample = marker._time.Auto();
#if UNITY_EDITOR
                    _bytes = marker._bytes;
                    _start = GC.GetAllocatedBytesForCurrentThread();
#endif
                }
                public void Dispose()
                {
#if UNITY_EDITOR
                    _bytes.Value += GC.GetAllocatedBytesForCurrentThread() - _start;
#endif
                    _sample.Dispose();
                }
            }
        }
    }
}
