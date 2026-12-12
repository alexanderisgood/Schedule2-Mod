using Schedule2.Core.Effects;
using UnityEngine;

namespace Schedule2.Products
{
    internal sealed partial class EffectStage
    {
        private struct Bubble
        {
            internal Vector3 Start;
            internal float Size, Age, Lifetime, Gaze, Sway;
        }

        private readonly Bubble[] _bubbles = new Bubble[11];
        private float _lastPop;
        private int _chain;

        private void SodaPop()
        {
            int total = _reduced ? 6 : _bubbles.Length;
            for (int i = 0; i < total; i++)
            {
                ref var b = ref _bubbles[i];
                if (b.Lifetime <= 0 || b.Age > b.Lifetime || (b.Start - _eye).sqrMagnitude > 64)
                {
                    // The first bubble passes close to the reticle, then the rest drift
                    // through the world independently of subsequent camera movement.
                    float x = i == 0 ? .105f : (i % 2 == 0 ? -1 : 1) * Range(.12f, .83f);
                    float y = i == 0 ? -.16f : Range(-.44f, .19f);
                    b.Start = InSight(View(Range(1.8f, 4.85f), x, y));
                    b.Lifetime = Range(3.2f, 6.5f);
                    b.Age = _time < .2f ? -i * .105f : 0;
                    b.Size = Range(.22f, .52f);
                    b.Sway = Range(0, 6.28f);
                    b.Gaze = 0;
                }
                b.Age += _dt;
                if (b.Age < 0) continue;
                Vector3 p = b.Start + Up * (b.Age * .335f) +
                            Vector3.right * (.14f * Mathf.Sin(b.Sway + b.Age * 1.7f));
                Vector3 gap = p - _eye;
                float depth = Vector3.Dot(gap, _forward);
                float target = b.Size * .55f + .025f * Mathf.Max(0, depth);
                bool focus = depth > 0 && (gap - _forward * depth).sqrMagnitude < target * target;
                b.Gaze = focus ? b.Gaze + _dt : 0;
                if ((b.Gaze >= .12f || gap.sqrMagnitude < .27f) && b.Age > .25f &&
                    _time >= _soundAt && !Trace(_eye, gap.normalized, gap.magnitude - .07f, out _))
                {
                    _chain = (_lastPop > 0 && _time - _lastPop < 2.6f ? _chain : 0) + 1;
                    _lastPop = _time;
                    _soundAt = _time + .09f;
                    _audio.Play(EffectCue.Pop, Notes[(_chain - 1) % Notes.Length]);
                    Burst(EffectMark.Dot, p, 9, .066f, Hue(b.Sway, .39f), 1.2f, .6f, 2.8f);
                    Burst(_chain % 4 == 0 ? EffectMark.Note : EffectMark.Twinkle, p, 4, .14f, White, .75f, .85f, -.5f);
                    Respond(_chain == 1 ? "Pop!" : $"Pop!  ×{_chain}");
                    b.Lifetime = 0;
                    continue;
                }
                float fade = Fade(b.Age, b.Lifetime);
                Face(EffectMark.Bubble, p, b.Size * (1 + b.Gaze), White, .94f * fade,
                    Mathf.Sin(b.Age * 2.4f + i) * 11);
                Face(EffectMark.Ring, p, b.Size * .97f, Hue(b.Sway + _time * .15f, .45f),
                    fade * .78f, 63 * b.Age);
            }
        }

        private readonly MoonJump _moon = new();
        private bool _boosted;

        private void MoonBoots(float elapsed)
        {
            Lift = _moon.Advance(elapsed, _grounded, _jump, false) * _plan.Strength;
            if (_moon.Started)
            {
                _boosted = true;
                Respond("Double jump!");
                _audio.Play(EffectCue.Spring);
                for (int side = -1; side <= 1; side += 2)
                {
                    var p = View(1.45f, .42f * side, -.24f);
                    Burst(EffectMark.Star, p, 6, .15f, White, 1.65f, .72f, -2.45f);
                    Burst(EffectMark.Streak, p, 7, .14f, _look.Light, 1.8f, .54f, 2.6f);
                }
            }
            if (_grounded && _boosted)
            {
                _boosted = false;
                _audio.Play(EffectCue.Pop, .67f, .63f);
                Burst(EffectMark.Spark, _feet + _flat * 1.6f + Up * .23f, 13, .17f, _look.Light, 1.9f, .73f, -.9f);
            }
            int count = _reduced ? 4 : 8;
            for (int i = 0; i < count; ++i)
            {
                float phase = Mathf.Repeat(_time * (_boosted ? 1f : .221f) + i * .393f, 1f);
                float x = (i % 2 == 0 ? -1 : 1) * (.38f + .35f * Mathf.Abs(Mathf.Sin(i * 2.2f + _time * .37f)));
                Vector3 p = View(1.78f, x, .43f - .82f * phase);
                float a = Mathf.Sin(phase * Mathf.PI);
                Face(i % 3 == 0 ? EffectMark.Star : EffectMark.Spark, p, i % 3 == 0 ? .15f : .065f,
                    i % 3 == 0 ? White : _look.Light, .93f * a, 35 * Mathf.Cos(phase * 6));
                if (!_reduced) Face(EffectMark.Streak, p + _up * .086f, .027f, _look.Light, a * .67f, 0, 5 + 9 * _pulse);
            }
            for (int i = -1; i <= 1; i += 2)
                Face(EffectMark.Chevron, View(1.3f, i * .314f, -.311f + .087f * _pulse), .115f,
                    _look.Light, _boosted ? _pulse : _grounded ? .31f : 1f);
        }

        private readonly RestCharge _rest = new();
        private readonly Vector3[] _ice = new Vector3[12];
        private int _iceCount;
        private void SnowGlobe()
        {
            float previous = _rest.Level;
            bool frozen = _rest.Ready;
            // LSD can grow ice but never grants morphine's recovery.
            _rest.Step(_dt, _grounded && !_moving, _plan.Strength, 0);
            float charge = _rest.Level;
            if (previous == 0 && charge > 0)
            {
                _iceCount = 0;
                for (int i = 0; i < _ice.Length; ++i)
                {
                    float a = 2 * Mathf.PI * i / _ice.Length;
                    Vector3 p = _feet + 2.65f * (_flat * Mathf.Cos(a) + _right * Mathf.Sin(a));
                    if (Floor(p, out var ground)) _ice[_iceCount++] = ground.point;
                }
            }
            if (!frozen && _rest.Ready)
            {
                Respond("Frozen   ·   Move to shatter", 2);
                _audio.Play(EffectCue.Ice);
                Burst(EffectMark.Snow, View(2, 0, -.21f), 8, .15f, White, 1, 1.6f, -.22f);
            }
            if (previous > .27f && charge == 0)
            {
                _audio.Play(EffectCue.Shatter, 1, previous);
                for (int i = 0; i < _iceCount; ++i)
                {
                    if (Vector3.Dot(_forward, _ice[i] - _eye) < .1f) continue;
                    Burst(EffectMark.Crystal, _ice[i] + Up * (.52f * previous), 5,
                        .19f, White, 1.78f, 1.02f, 1.34f);
                }
            }
            for (int i = 0; i < _iceCount && charge > 0; ++i)
            {
                float size = (.87f + .36f * Mathf.Cos(i * 4.9f)) * EffectPlan.Ease(charge);
                Vector3 basePoint = _ice[i];
                Face(EffectMark.Glow, basePoint + Up * .16f, size * 1.45f, _look.Light, .45f);
                if (!_art.Model(false, basePoint, Quaternion.Euler(0, i * 73, 0), size))
                    Face(EffectMark.Crystal, basePoint + Up * (size * .45f), size * .65f, White, .86f, 0, 1.53f);
                if (_rest.Ready)
                    Face(EffectMark.Spark, basePoint + Up * (size * .96f), .165f, White,
                        .6f + .38f * Mathf.Sin(_time * 3 + i), 30 * _time);
            }
            int flakes = _reduced ? 8 : 24;
            for (int i = 0; i < flakes; ++i)
            {
                float phase = Mathf.Repeat(i * .689f + _time * (.147f + .025f * (i % 4)), 1);
                float x = -.88f + 1.76f * Mathf.Repeat(i * .382f, 1) + .07f * Mathf.Sin(_time * 1.2f + i);
                if (Mathf.Abs(x) < .11f) x += .17f;
                var pos = View(1.4f + i % 5 * .54f, x, .58f - 1.2f * phase);
                Face(i % 3 == 0 ? EffectMark.Snow : EffectMark.Dot, pos, i % 3 == 0 ? .136f : .039f,
                    White, Mathf.Sin(phase * Mathf.PI) * .89f, i * 57 + _time * 33);
            }
        }
    }
}
