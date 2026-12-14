using System;

namespace Schedule2.Core.Performance
{
    public enum FrameArea
    {
        None, Gameplay, Coop, Phone, Bunker, LateUpdate, BoardPhysics, Dispatch, Equipment,
        Clinic, Recipes, MarketScan, MarketCommit, MarketOrders, DealerStock, Patrol, Cartel, Discovery
    }

    public struct FrameReport
    {
        public int Frames, Hitches, OneSecondIntervals, SlowWithGc, SlowWithTick;
        public double ElapsedMs, WorstGapMs, TrackedAtWorstMs, PeakSectionMs;
        public FrameArea PeakSection;
    }

    // One sample covers the interval between two Update starts. Only attribute
    // work actually timed inside that interval. Unity rendering, native game
    // systems and other mods are deliberately outside the tracked total.
    public sealed class FrameWindow
    {
        private readonly double[] _areas = new double[(int)FrameArea.Discovery + 1];
        private FrameReport _report;
        private double _baseline, _tracked, _lastHitch = double.NegativeInfinity;
        private bool _tick, _first = true;

        // A caller may wait one frame for a better slot, never wait in a loop.
        public bool Busy => _tick || _tracked >= 1;

        public void Record(FrameArea area, double elapsedMs)
        {
            _areas[(int)area] += elapsedMs;
            _tracked += elapsedMs;
            if (area == FrameArea.Discovery) _tick = true;
        }

        public void Reset()
        {
            _report = default;
            _first = true;
            _baseline = 0;
            _lastHitch = double.NegativeInfinity;
            ClearFrame();
        }

        private void ClearFrame()
        {
            _tick = false;
            _tracked = 0;
            Array.Clear(_areas, 0, _areas.Length);
        }

        public bool Advance(double gapMs, bool collected, out FrameReport report)
        {
            report = default;
            // Do not turn a suspended process or a clock reset into a hitch.
            if (!(gapMs > 0 && gapMs < 2000))
            {
                Reset();
                return false;
            }
            _report.Frames++;
            _report.ElapsedMs += gapMs;
            if (gapMs > _report.WorstGapMs)
            {
                _report.WorstGapMs = gapMs;
                _report.TrackedAtWorstMs = _tracked;
            }

            // Adapt to lower sustained frame rates while limiting the effect
            // of an occasional long frame on the normal frame time.
            if (_baseline == 0) _baseline = gapMs;
            bool slow = gapMs > Math.Max(_baseline + 7, _baseline * 1.5);
            _baseline += (Math.Min(gapMs, _baseline * 1.5) - _baseline) * .05;
            if (slow)
            {
                double since = _report.ElapsedMs - _lastHitch;
                if (since >= 200)
                {
                    _report.Hitches++;
                    if (since >= 750 && since <= 1250) _report.OneSecondIntervals++;
                    if (collected) _report.SlowWithGc++;
                    if (_tick) _report.SlowWithTick++;
                    _lastHitch = _report.ElapsedMs;
                }
                for (int i = 1; i < _areas.Length; i++)
                    if (_areas[i] > _report.PeakSectionMs)
                    {
                        _report.PeakSectionMs = _areas[i];
                        _report.PeakSection = (FrameArea)i;
                    }
            }
            ClearFrame();
            if (_report.ElapsedMs < (_first ? 20000 : 60000)) return false;
            report = _report;
            _lastHitch -= report.ElapsedMs;
            _report = default;
            bool emit = _first || report.Hitches >= 3;
            _first = false;
            return emit;
        }
    }
}
