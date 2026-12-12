using System;

namespace Schedule2.Core.Effects
{
    /// <summary>One extra lift per actual jump. Never change global gravity or a saved player multiplier.</summary>
    public sealed class MoonJump
    {
        public const float Height = 1.22f;
        private const float RiseTime = .22f;
        private float _air, _grace;
        private float _rise;
        private bool _jumped, _armed;
        public bool Started { get; private set; }

        public void Cancel()
        {
            _air = _rise = _grace = 0;
            Started = _jumped = _armed = false;
        }

        public float Advance(float elapsed, bool grounded, bool pressed, bool blocked)
        {
            Started = false;
            if (elapsed <= 0) return 0;
            if (blocked || elapsed > .25f)
            {
                Cancel();
                return 0;
            }
            if (grounded)
            {
                // The controller may report grounded for a frame after pressing jump.
                float takeoff = pressed ? .16f : Math.Max(0, _grace - elapsed);
                Cancel();
                _grace = takeoff;
                return 0;
            }
            if (_air == 0 && (pressed || _grace > 0)) _jumped = true;
            _grace = 0;
            _air += elapsed;
            if (_jumped && !pressed) _armed = true;
            if (_armed && pressed && _air >= .06f && _air <= .85f)
            {
                Started = true;
                _armed = _jumped = false;
                _rise = RiseTime;
            }
            if (_rise <= 0) return 0;
            float before = _rise / RiseTime;
            _rise = Math.Max(0, _rise - elapsed);
            float after = _rise / RiseTime;
            return Height * (before * before - after * after);
        }
    }

    public sealed class RestCharge
    {
        private const float ChargeTime = 3f;
        public float Level { get; private set; }
        public bool Ready => Level >= 1;
        public int Recovered { get; private set; }
        public void ResetMovement() => Level = 0;

        public int Step(float dt, bool still, float strength, int missingHealth)
        {
            if (!still) { ResetMovement(); return 0; }
            if (Ready || dt <= 0) return 0;
            Level = Math.Min(1, Level + dt / ChargeTime);
            int limit = (int)(6 * ProductEffect.Fraction(strength));
            if (!Ready || missingHealth <= 0 || Recovered >= limit) return 0;
            int points = Math.Min(2, Math.Min(missingHealth, limit - Recovered));
            Recovered += points;
            return points;
        }
    }

    public enum ChaseEvent { None, Warning, Dodge, Tagged }

    public sealed class ShadowChase
    {
        private const float Warning = 1.65f, Catch = 2.95f;
        public float Idle { get; private set; }
        public int Dodges { get; private set; }
        public float Closing => Math.Clamp((Idle - Warning) / (Catch - Warning), 0, 1);
        public void Reset() => Idle = 0;

        public ChaseEvent Step(float dt, bool moving, bool contact)
        {
            if (dt <= 0) return ChaseEvent.None;
            bool warned = Idle >= Warning;
            if (moving && warned)
            {
                Reset();
                Dodges++;
                return ChaseEvent.Dodge;
            }
            Idle = moving ? 0 : Idle + dt;
            if (Idle >= Catch || contact)
            {
                Reset();
                Dodges = 0;
                return ChaseEvent.Tagged;
            }
            return !warned && Idle >= Warning ? ChaseEvent.Warning : ChaseEvent.None;
        }
    }

    public sealed class DanceBeat
    {
        public const float Period = .5f;
        private int _lastBeat = -1;
        private int _lastJump = -1;
        public int Streak { get; private set; }
        public float Groove { get; private set; }
        public bool Downbeat { get; private set; }
        public bool Hit { get; private set; }
        public int Index { get; private set; }
        public float Phase { get; private set; }

        public void Step(float age, float dt, bool moving, bool jump)
        {
            Downbeat = Hit = false;
            if (dt <= 0) return;
            float position = Math.Max(0, age) / Period;
            Index = (int)position;
            Phase = position - Index;
            // Drop missed beats on a slow frame. Replaying them would pile up audio voices.
            Downbeat = _lastBeat != Index;
            _lastBeat = Index;
            Groove = Math.Clamp(Groove + dt * (moving ? .36f : -.23f), 0f, 1f);
            if (Index - _lastJump > 5) Streak = 0;
            if (!jump) return;
            int nearest = (int)(position + .5f);
            if (nearest == _lastJump) return;
            if (Math.Abs(position - nearest) * Period > .125f) { Streak = 0; return; }
            _lastJump = nearest;
            Hit = true;
            Streak = Math.Min(8, Streak + 1);
        }
    }
}
