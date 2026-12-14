namespace Schedule2.Core.Growing
{
    // The botanist uses a normalized watering threshold. GrowContainer's
    // SetMoistureAmount takes an absolute amount instead.
    public readonly struct MushroomBedReading
    {
        private readonly int _bed, _colony;
        private readonly float _moisture, _capacity;

        public MushroomBedReading(int bed, int colony, float moisture, float capacity)
        {
            _bed = bed;
            _colony = colony;
            _moisture = moisture;
            _capacity = capacity;
        }

        public bool NeedsMisting => _bed != 0 && _colony != 0 &&
            _moisture >= 0f && _moisture <= .30f && _capacity > 0f && !float.IsInfinity(_capacity);

        private bool SameColony(MushroomBedReading current) => NeedsMisting &&
            _bed == current._bed && _colony == current._colony &&
            _capacity == current._capacity;

        // The simulation can drain the bed while the employee is spraying.
        // Compare consecutive readings so even a partial refill after a drain wins.
        public bool StillDryWithoutGain(MushroomBedReading current) =>
            SameColony(current) && current.NeedsMisting && current._moisture <= _moisture;

        public bool WasWatered(MushroomBedReading current) =>
            SameColony(current) && current._moisture > _moisture && current._moisture <= 1f;

        public float BotanistAmount(float roll) => _capacity * (.90f + .10f * roll);
        public float Amount => _capacity * _moisture;
        public int Percent => (int)System.Math.Round(_moisture * 100);
    }

    // One spray of one bed. The game can return to idle between samples, or
    // stay in PerformingAction indefinitely without firing OnActionSuccess.
    public sealed class MistingProgress
    {
        public const float Interval = .2f;
        private readonly float _started, _duration;
        private float _last;
        public MushroomBedReading Reading { get; private set; }

        public MistingProgress(MushroomBedReading start, float now, float duration, float workSpeed)
        {
            _started = _last = now;
            Reading = start;
            _duration = (duration > 0 && float.IsFinite(duration) ? duration : 10f) /
                (workSpeed > 0 && float.IsFinite(workSpeed) ? workSpeed : 1f);
        }

        public bool Observe(MushroomBedReading current, float now)
        {
            if (!Reading.StillDryWithoutGain(current) || Expired(now)) return false;
            Reading = current;
            _last = now;
            return true;
        }

        public bool Expired(float now) => now < _last || now - _last > 1f;

        // The last frame of a spray is not guaranteed to run on the host.
        // Water during the final third, only on a fresh sample of sustained work.
        public float ObservedSeconds => _last - _started;
        public bool Sustained(float now) => now == _last && ObservedSeconds >= _duration * (2f / 3f);

        public bool Due(float now, bool active)
        {
            // Allow for the initial sample lag when the action ends, but
            // give a running action one more interval to complete normally.
            return _last > _started && !Expired(now) &&
                (active ? now - _started >= _duration + Interval :
                    now - _started >= _duration - Interval && _last - _started >= _duration - 2 * Interval);
        }
    }
}
