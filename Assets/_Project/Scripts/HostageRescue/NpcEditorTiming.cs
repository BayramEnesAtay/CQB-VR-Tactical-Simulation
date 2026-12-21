#if UNITY_EDITOR
using System;
using System.Diagnostics;

namespace CQB.Rescue
{
    // Inclusive main-thread timings; nested measurements are already included in Tick.
    public static class NpcEditorTiming
    {
        public enum Scope { Tick, Decision, NavRequest, NavPoll, Perception, Vision }
        public static Action<Scope, long, long> Report;

        public readonly struct Measurement : IDisposable
        {
            readonly Scope scope;
            readonly long start, bytes;
            readonly bool enabled;
            internal Measurement(Scope scope)
            {
                this.scope = scope;
                enabled = Report != null;
                bytes = enabled ? GC.GetAllocatedBytesForCurrentThread() : 0;
                start = enabled ? Stopwatch.GetTimestamp() : 0;
            }
            public void Dispose()
            {
                if (enabled)
                    Report(scope, Stopwatch.GetTimestamp() - start, GC.GetAllocatedBytesForCurrentThread() - bytes);
            }
        }
        public static Measurement Sample(Scope scope) => new Measurement(scope);
    }
}
#endif
