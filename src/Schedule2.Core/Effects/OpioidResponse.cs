using System;

namespace Schedule2.Core.Effects
{
    // A slow, interruptible idle pose. All values describe the current frame, never
    // a delta to be accumulated on the camera, player controller or avatar.
    public sealed class OpioidResponse
    {
        private readonly EffectKind _kind;
        private readonly Random _random;
        private float _idle, _wait, _fall, _hold, _rise, _depth, _side;
        private float _release, _fromPose, _fromSide;
        private bool _exhaled;
        public float Pose { get; private set; }
        public float Tilt { get; private set; }
        public bool Exhale { get; private set; }
        public float Lean => _kind == EffectKind.FentLean ? Pose : 0;
        public float Pitch => _kind == EffectKind.FentLean ? Pose * 8f : Pose * 1.65f;

        public OpioidResponse(EffectKind kind, Random random)
        {
            _kind = kind;
            _random = random;
            if (kind is EffectKind.HeavyLids or EffectKind.FentLean) Next();
        }

        private float Range(float min, float max) => min + (max - min) * (float)_random.NextDouble();

        private void Next()
        {
            bool lean = _kind == EffectKind.FentLean;
            _wait = lean ? Range(1.45f, 2.6f) : Range(2.6f, 5.1f);
            _fall = lean ? Range(2.25f, 3.6f) : Range(1.05f, 1.75f);
            _hold = lean ? Range(1.3f, 3.3f) : Range(.25f, .7f);
            _rise = lean ? Range(1.15f, 1.8f) : Range(.65f, 1.15f);
            _side = Range(-.75f, .75f);
            _depth = Range(.76f, 1);
            _idle = 0;
            _exhaled = false;
        }

        public void Reset()
        {
            _idle = _release = Pose = Tilt = 0;
            _exhaled = Exhale = false;
        }

        public void Step(float dt, bool atRest, float level)
        {
            Exhale = false;
            if (dt <= 0) return;
            if (dt > .3f || level <= 0 || _kind is not (EffectKind.FentLean or EffectKind.HeavyLids))
            {
                Reset();
                return;
            }
            if (!atRest && _idle > 0)
            {
                _fromPose = Pose;
                _fromSide = Tilt;
                _release = Pose > 0 ? .34f : 0;
                Next();
            }
            if (_release > 0)
            {
                _release = Math.Max(0, _release - dt);
                float fade = EffectPlan.Ease(_release / .34f);
                Pose = Math.Min(level, _fromPose * fade);
                Tilt = _fromSide * fade;
                return;
            }
            if (!atRest) return;
            _idle += dt;
            float t = _idle - _wait;
            float end = _fall + _hold + _rise;
            if (t >= end)
            {
                Pose = Tilt = 0;
                Next();
                return;
            }
            float wave = EffectPlan.Ease(t / _fall) * EffectPlan.Ease((end - t) / _rise);
            Pose = wave * _depth * level;
            Tilt = Pose * _side;
            if (!_exhaled && t >= .74f * _fall)
            {
                _exhaled = true;
                Exhale = true;
            }
        }
    }
}
