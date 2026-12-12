using System;

namespace Schedule2.Core.Arcade
{
    public enum ArcadeItem { None, Uzi, Rpg }

    /// <summary>Scaled game time. Never carry a press through a menu or into a different item.</summary>
    public sealed class ArcadeCycle
    {
        public const int UziCapacity = 24;
        public const float UziRecovery = 1.45f;
        public const float RpgRecovery = 2.8f;
        private const float TapInterval = .105f;

        private ArcadeItem _last;
        private bool _repeat;
        private int _left = UziCapacity;
        private float _nextTap;
        private float _nextRpg;

        public float Charge(ArcadeItem item, float now) => item switch
        {
            ArcadeItem.Rpg => Math.Clamp(1f - (_nextRpg - now) / RpgRecovery, 0f, 1f),
            ArcadeItem.Uzi when _left == 0 => Math.Clamp(1f - (_nextTap - now) / UziRecovery, 0f, 1f),
            ArcadeItem.Uzi => _left / (float)UziCapacity,
            _ => 0f
        };

        public bool Recovering(ArcadeItem item, float now) =>
            item == ArcadeItem.Rpg ? now < _nextRpg : item == ArcadeItem.Uzi && _left == 0 && now < _nextTap;

        public bool Step(ArcadeItem item, float now, bool enabled, bool pressed, bool held)
        {
            if (now >= _nextTap && _left == 0) _left = UziCapacity;
            bool switched = _last != item;
            _last = item;
            if (!enabled || switched || item == ArcadeItem.None)
            {
                _repeat = false;
                return false;
            }

            if (item == ArcadeItem.Rpg)
            {
                if (!pressed || now < _nextRpg) return false;
                _nextRpg = now + RpgRecovery;
                return true;
            }

            _repeat = pressed || (_repeat && held);
            if (!_repeat || now < _nextTap) return false;
            _nextTap = now + (--_left == 0 ? UziRecovery : TapInterval);
            return true;
        }
    }

    /// <summary>Quantize a fire animation to the same number of health events at every frame rate.</summary>
    public sealed class BurnClock
    {
        public const int Ticks = 8;
        public const float Duration = 4f;
        private int _delivered;
        public float Age { get; private set; }
        public bool Finished => _delivered == Ticks;

        public int Advance(float elapsed)
        {
            if (elapsed <= 0 || Finished) return 0;
            Age = Math.Min(Age + elapsed, Duration);
            int due = (int)(Age * (Ticks / Duration)) - _delivered;
            _delivered += due;
            return due;
        }
    }
}
