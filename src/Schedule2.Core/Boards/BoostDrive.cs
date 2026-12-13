using System;

namespace Schedule2.Core.Boards
{
    public enum JetMode { Coasting, Forward, Tilting, Lifting, Dismounted }

    // Button edges are sampled on render frames. The jump impulse is consumed
    // exactly once on a physics frame, even when several updates occur between them.
    public sealed class BoostDrive
    {
        public const float Cruise = 48f / 3.6f, Limit = 82f / 3.6f;
        public const float Burn = .6f, Cooldown = 1f, Recharge = Burn + Cooldown;
        public const float Hold = .35f, LiftTime = .42f, JumpRecharge = 3f;
        public const float LaunchSpeed = 16f, LandingSpeed = 7f;
        public const float MaxNoseDownDegrees = 25f;
        private float _forwardUntil, _liftUntil, _readyAt, _jumpReadyAt;
        private float? _pressedAt;
        private bool _pending, _leftGround, _repeat;

        public bool Airborne { get; private set; }
        public JetMode Mode { get; private set; }
        public float Tilt { get; private set; }
        // The rails show the last engine action. Its other function can be
        // ready independently, e.g. a jump in the gap between two bursts.
        public bool JumpGauge { get; private set; }
        public float Charge(float now) => Math.Clamp(1f - (JumpGauge
            ? (_jumpReadyAt - now) / JumpRecharge : (_readyAt - now) / Recharge), 0f, 1f);

        // A short landing may be visible to physics for just one tick. Don't
        // spend it on the stale grounded flag while the impulse is still queued.
        public void ObserveGround(float now, bool grounded)
        {
            if (!Airborne || _pending) return;
            if (!grounded) { _leftGround = true; return; }
            if (!_leftGround && now < _jumpReadyAt) return;
            Landed();
        }

        // OnLand is an edge, unlike isGrounded. It also covers a bounce
        // where the wheels make and lose contact between our samples.
        public void Landed()
        {
            if (!Airborne || _pending) return;
            Airborne = _leftGround = false;
            _jumpReadyAt = _liftUntil = 0;
            if (Mode == JetMode.Lifting)
            {
                Tilt = 0;
                Mode = JetMode.Coasting;
            }
        }

        public void Step(float now, bool enabled, bool grounded, bool shiftDown, bool spaceDown,
            bool spaceHeld, bool brake, bool shiftHeld = false)
        {
            ObserveGround(now, grounded);
            if (!enabled)
            {
                Cancel();
                return;
            }

            // Start a repeat only on a real press. A held key crossing a menu,
            // brake or dismount must not start the next burst by itself.
            if (!shiftHeld || brake) _repeat = false;
            if (brake) _forwardUntil = 0;
            if (shiftDown && !brake) _repeat = true;
            // A running burst can be redirected. A new charge must start on
            // the ground, but the stock jump may have left it by the time we fire.
            if (spaceDown && grounded && !Airborne && now >= _jumpReadyAt)
                _pressedAt = now;
            if (!spaceHeld) _pressedAt = null;
            // Forward thrust is planar even in the air. A fresh tap can swivel
            // the jets back immediately after takeoff. Held Shift waits for the
            // upward burn to finish. Neither case grants another jump.
            if (_repeat && !_pressedAt.HasValue && now >= _readyAt &&
                (now >= _liftUntil || shiftDown && !grounded))
            {
                _liftUntil = 0;
                _forwardUntil = now + Burn;
                _readyAt = now + Recharge;
                JumpGauge = false;
            }
            if (_pressedAt is float start && now >= start + Hold)
            {
                _pressedAt = null;
                _forwardUntil = 0;
                _liftUntil = now + LiftTime;
                _jumpReadyAt = now + JumpRecharge;
                JumpGauge = true;
                _pending = true;
                _leftGround = !grounded;
                Airborne = true;
            }
            Mode = now < _liftUntil ? JetMode.Lifting : _pressedAt.HasValue ? JetMode.Tilting :
                now < _forwardUntil ? JetMode.Forward : JetMode.Coasting;
            Tilt = _pressedAt.HasValue ? Math.Clamp((now - _pressedAt.Value) / Hold, 0, 1)
                : Mode == JetMode.Lifting ? 1 : 0;
        }

        public bool TakeLaunch()
        {
            bool launch = _pending;
            _pending = false;
            return launch;
        }

        // Retain the recharge deadline across dismounts and menu transitions.
        public void Cancel()
        {
            _repeat = false;
            _pending = false;
            _pressedAt = null;
            _forwardUntil = _liftUntil = Tilt = 0;
            Mode = JetMode.Coasting;
        }

        public void Dismount()
        {
            Cancel();
            Airborne = _leftGround = false;
        }

        // The board's local X axis is the axle. Measure pitch about it in
        // radians so yaw doesn't wrap the limit and a nose dive past vertical
        // can still recover onto the same heading.
        public static (float excess, float removeRate) NoseLimit(float forwardY, float upY,
            float pitchRate, float dt)
        {
            if (!float.IsFinite(forwardY) || !float.IsFinite(upY) || !float.IsFinite(pitchRate) ||
                !(dt > 0) || !float.IsFinite(dt) || Math.Abs(forwardY) + Math.Abs(upY) < .0001f)
                return default;
            float remaining = MaxNoseDownDegrees * (MathF.PI / 180f) - MathF.Atan2(-forwardY, upY);
            // Only trim pitch that would push the nose through the limit in
            // the next step. Keep any velocity that lifts the nose back up.
            return (Math.Max(0, -remaining), Math.Max(0, pitchRate - Math.Max(0, remaining) / dt));
        }

        // Return only the additional speed along the deck. Keep the lateral
        // component from steering and never add thrust past the planar limit.
        public static float Thrust(float forward, float lateral, bool boost, float dt)
        {
            float cap = boost ? Limit : Cruise;
            float room = MathF.Sqrt(Math.Max(0, cap * cap - lateral * lateral)) - forward;
            return Math.Clamp(room, 0, Math.Clamp(dt, 0, .1f) * (boost ? 23f : 6f));
        }
    }
}
