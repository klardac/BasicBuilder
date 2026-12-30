using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Time spent in the steps of an edit (M5.7a), summed by name while <see cref="On"/> (a bench turns it on); off, a step
    /// costs a bool test.
    /// </summary>
    internal static class PlanTiming
    {
        public static bool On;
        public static readonly Dictionary<string, double> Ms = new Dictionary<string, double>();
        /// <summary>M9.8: with <see cref="Bytes"/> on too, the managed heap's growth in each step, summed (a step a GC ran in is left out).</summary>
        public static bool Bytes;
        public static readonly Dictionary<string, long> Allocated = new Dictionary<string, long>();

        public readonly struct Scope : IDisposable
        {
            readonly string name;
            readonly long start, heap;
            public Scope(string name) { this.name = name; start = Stopwatch.GetTimestamp(); heap = Bytes ? UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() : 0; }
            public void Dispose()
            {
                if (name == null) return;
                double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                Ms.TryGetValue(name, out double had);
                Ms[name] = had + ms;
                if (!Bytes) return;
                long grew = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - heap;
                if (grew <= 0) return;
                Allocated.TryGetValue(name, out long was);
                Allocated[name] = was + grew;
            }
        }

        public static Scope Time(string name) => On ? new Scope(name) : default;

        /// <summary>M9.4d: a step as a Profiler marker ("BB " and its name; made once a name, no garbage after).</summary>
        public static Unity.Profiling.ProfilerMarker.AutoScope Mark(string name)
        {
            if (!markers.TryGetValue(name, out var m)) markers[name] = m = new Unity.Profiling.ProfilerMarker("BB " + name);
            return m.Auto();
        }

        static readonly Dictionary<string, Unity.Profiling.ProfilerMarker> markers = new Dictionary<string, Unity.Profiling.ProfilerMarker>();
    }
}
