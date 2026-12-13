using System;

namespace Schedule2.Core.Market
{
    // One cursor per walker. A long walk, a conversation or a time skip never queues up extra trips.
    public sealed class CartelCircuit
    {
        private readonly int _districts;
        private int _leg;
        private int _nextDeparture;

        public CartelCircuit(int districts, bool oppositeSide)
        {
            if (districts <= 0) throw new ArgumentOutOfRangeException(nameof(districts));
            _districts = districts;
            _leg = oppositeSide ? districts / 2 : 0;
        }

        public bool Due(int minute) => minute >= _nextDeparture;

        public void Depart(int minute, Func<int, int, bool> tryWalk)
        {
            if (!Due(minute)) return;
            // Keep pathfinding bounded even on a map with missing or disconnected streets.
            _nextDeparture = minute + 10;
            for (int attempt = 0; attempt < Math.Min(2, _districts); ++attempt)
            {
                int leg = _leg++;
                if (!tryWalk(leg % _districts, leg / _districts)) continue;
                _nextDeparture = minute + 75;
                return;
            }
        }
    }
}
