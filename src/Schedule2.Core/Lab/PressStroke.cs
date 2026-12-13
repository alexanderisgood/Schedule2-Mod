using System;

namespace Schedule2.Core.Lab
{
    public enum PressPhase { AwaitRelease, Ready, Pulling, Returning, Complete, Cancelled }

    /// <summary>A single lever pull. All times use the same monotonic clock in seconds.</summary>
    public sealed class PressStroke
    {
        public const float Sweep = 1.6f, GreenStart = .625f, GreenEnd = .8125f;
        public const float Timeout = 15f, ReturnTime = .45f;
        private readonly float _opened;
        private float _started, _released, _travelAtRelease, _drag;

        public PressStroke(float now, bool alreadyHeld = false)
        {
            _opened = now;
            Phase = alreadyHeld ? PressPhase.AwaitRelease : PressPhase.Ready;
        }

        public PressPhase Phase { get; private set; }
        public float Pressure { get; private set; }
        public float Travel { get; private set; }
        public bool InGreen { get; private set; }

        // Return a result only on the frame that finishes the return stroke.
        // A cancellation never produces a result, even during the animation.
        public bool? Step(float now, bool pressed, bool held, bool valid = true, float drag = 0)
        {
            if (Phase is PressPhase.Complete or PressPhase.Cancelled) return null;
            if (!valid || !float.IsFinite(now) || now < _opened ||
                Phase != PressPhase.Returning && now >= _opened + Timeout)
            {
                Phase = PressPhase.Cancelled;
                return null;
            }

            switch (Phase)
            {
                case PressPhase.AwaitRelease:
                    // Don't inherit a mouse button held before entering the station.
                    if (!pressed && !held) Phase = PressPhase.Ready;
                    break;
                case PressPhase.Ready:
                    // The input frame that reports a click can be consumed by
                    // the game. A newly held primary button works on its own.
                    if (!pressed && !held) break;
                    _started = now;
                    Phase = PressPhase.Pulling;
                    goto case PressPhase.Pulling;
                case PressPhase.Pulling:
                    // Holding alone pulls the handle. Dragging down helps it
                    // along, and easing back up can recover an overshoot.
                    if (float.IsFinite(drag) && held)
                        _drag = Math.Clamp(_drag + Math.Clamp(drag, -.12f, .12f),
                            -(now - _started) / Sweep, 1f - (now - _started) / Sweep);
                    Pressure = Math.Clamp((now - _started) / Sweep + _drag, 0, 1);
                    // Compare clock deadlines directly so a non-zero start time
                    // doesn't round an exact boundary to the wrong side.
                    InGreen = now >= _started + (GreenStart - _drag) * Sweep &&
                              now <= _started + (GreenEnd - _drag) * Sweep;
                    Travel = Pressure * (2 - Pressure);
                    if (held) break;
                    _released = now;
                    _travelAtRelease = Travel;
                    Phase = PressPhase.Returning;
                    break;
                case PressPhase.Returning:
                    // The cam seats even on a quick tap, then springs back.
                    // Keep the pointer on the pressure sampled at release.
                    float elapsed = now - _released;
                    Travel = elapsed < .1f
                        ? _travelAtRelease + (1 - _travelAtRelease) * Ease(elapsed / .1f)
                        : 1 - Ease((elapsed - .16f) / (ReturnTime - .16f));
                    if (now < _released + ReturnTime) break;
                    Phase = PressPhase.Complete;
                    Travel = 0;
                    return InGreen;
            }
            return null;
        }

        private static float Ease(float value)
        {
            float t = Math.Clamp(value, 0, 1);
            return t * t * (3 - 2 * t);
        }
    }
}
