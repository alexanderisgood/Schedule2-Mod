using System;
using System.Diagnostics;
using S1API.Logging;
using Schedule2.Core.Performance;

namespace Schedule2
{
    // Main-thread only. Keep scopes separate and finish each before yielding.
    internal static class FrameTiming
    {
        private static readonly FrameWindow Window = new();
        private static readonly double Milliseconds = 1000d / Stopwatch.Frequency;
        private static long _readyAt, _previous;
        private static int _collections;

        internal static void Reset(bool loaded = false)
        {
            Window.Reset();
            _readyAt = loaded ? Stopwatch.GetTimestamp() + 5 * Stopwatch.Frequency : 0;
            _previous = 0;
        }

        internal static void BeginFrame(Log log)
        {
            if (_readyAt == 0) return;
            long now = Stopwatch.GetTimestamp();
            if (now < _readyAt) return;
            long previous = _previous;
            _previous = now;
            int collections = GC.CollectionCount(0);
            bool collected = collections != _collections;
            _collections = collections;
            if (previous == 0 || !Window.Advance((now - previous) * Milliseconds, collected, out var r)) return;
            log.Msg($"Frame pacing ({(GameBridge.IsHost ? "host" : "guest")}) over {r.ElapsedMs / 1000:F0}s, " +
                $"{r.Frames} frames, mean {r.ElapsedMs / r.Frames:F1}ms, worst {r.WorstGapMs:F1}ms " +
                $"({r.TrackedAtWorstMs:F2}ms tracked), hitches {r.Hitches}, near 1s apart {r.OneSecondIntervals}, " +
                $"with game tick {r.SlowWithTick}, with managed GC {r.SlowWithGc}, " +
                $"peak tracked section on slow frames {r.PeakSection} {r.PeakSectionMs:F2}ms.");
        }

        internal static Scope Measure(FrameArea area) => _previous == 0 ? default : new Scope(area);

        internal static bool Busy => Window.Busy;

        internal readonly struct Scope : IDisposable
        {
            private readonly FrameArea _area;
            private readonly long _start;

            internal Scope(FrameArea area)
            {
                _area = area;
                _start = Stopwatch.GetTimestamp();
            }

            internal bool OverBudget => _area != FrameArea.None &&
                (Stopwatch.GetTimestamp() - _start) * Milliseconds >= .75;

            public void Dispose()
            {
                if (_area != FrameArea.None && _start >= _previous && _previous != 0)
                    Window.Record(_area, (Stopwatch.GetTimestamp() - _start) * Milliseconds);
            }
        }
    }
}
