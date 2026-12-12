using Schedule2.Core.Effects;
using UnityEngine;

namespace Schedule2.Products
{
    internal sealed partial class EffectStage
    {
        private struct Flower
        {
            internal Vector3 Center, Normal;
            internal Quaternion Rotation;
            internal float Age, Size, Hue;
            internal bool Active, Attached;
            internal Transform? Surface;
            internal Vector3 LocalPoint;
            internal Quaternion LocalRotation;
        }

        private readonly Flower[] _flowers = new Flower[14];
        private Vector3 _gardenAim;

        private void WildBloom()
        {
            if (_next <= _time)
            {
                // The gaze lays down a trail. Rest on one spot to grow a spiral garden.
                bool still = Vector3.Dot(_gardenAim, _forward) > .992f;
                _gardenAim = _forward;
                int n = _sequence++;
                float turn = 2.39996f * n;
                float r = still ? .126f + .072f * (n % 6) : .028f;
                var dir = (_forward + (_right * Mathf.Cos(turn) + _up * Mathf.Sin(turn)) * r).normalized;
                ref var f = ref _flowers[n % _flowers.Length];
                if (Trace(_eye, dir, 14, out var hit))
                {
                    f.Normal = hit.normal;
                    f.Center = hit.point + hit.normal * .025f;
                    f.Rotation = Surface(hit.normal, Mathf.Abs(hit.normal.y) < .86f ? Up : _flat);
                    var surface = hit.collider.transform;
                    f.Attached = true;
                    f.Surface = surface;
                    f.LocalPoint = surface.InverseTransformPoint(f.Center);
                    f.LocalRotation = Quaternion.Inverse(surface.rotation) * f.Rotation;
                }
                else
                {
                    f.Attached = false;
                    f.Surface = null;
                    f.Normal = -dir;
                    f.Center = _eye + dir * (6 + n % 3);
                    f.Rotation = Quaternion.LookRotation(dir, _up);
                }
                f.Active = true;
                f.Size = Mathf.Clamp(Vector3.Distance(_eye, f.Center) * Range(.113f, .173f), .035f, 2.14f);
                f.Hue = Mathf.Repeat(n * .115f + .87f, 1);
                f.Age = 0;
                _next = _time + (_reduced ? .76f : still ? .445f : .22f);
                if (_time > _soundAt && (!still || n % 7 == 0))
                {
                    _audio.Play(EffectCue.Petals, Notes[n % 5] * .75f, .56f);
                    _soundAt = _time + 1.37f;
                }
            }
            for (int i = 0; i < _flowers.Length; ++i)
            {
                ref var f = ref _flowers[i];
                if (!f.Active) continue;
                f.Age += _dt;
                if (f.Age > 5.6f || f.Attached && (f.Surface == null || !f.Surface.gameObject.activeInHierarchy))
                {
                    f.Active = false;
                    f.Surface = null;
                    continue;
                }
                // Track the supporting surface without parenting effects to a native object.
                if (f.Attached)
                {
                    f.Center = f.Surface!.TransformPoint(f.LocalPoint);
                    f.Rotation = f.Surface.rotation * f.LocalRotation;
                    f.Normal = f.Rotation * Vector3.back;
                }
                float scale = EffectPlan.Ease(f.Age * 2.1f);
                float fade = Fade(f.Age, 5.6f, .19f, 1.75f);
                float angle = f.Age * (_reduced ? 3 : 22);
                float size = Mathf.Min(f.Size, Vector3.Distance(_eye, f.Center) * .31f) * scale;
                var ink = Hue(f.Hue + _time * .055f, .58f);
                _art.Draw(EffectMark.Mandala, f.Center, f.Rotation * Quaternion.AngleAxis(-angle, Vector3.forward),
                    size * 1.78f, ink, fade * .79f);
                _art.Draw(EffectMark.Flower, f.Center + f.Normal * .026f,
                    f.Rotation * Quaternion.AngleAxis(11 * Mathf.Sin(f.Age * 1.25f), Vector3.forward), size, White, fade * .91f);
                if (i % 2 != 0 || f.Age < .68f || _reduced) continue;
                float t = f.Age - .68f;
                var flight = f.Center + f.Normal * (.1f + .27f * t) +
                             (Up * (.29f * t) + _right * (.422f * Mathf.Sin(t * 3.49f))) * f.Size;
                float flap = .66f + .34f * Mathf.Sin(t * 16);
                Face(EffectMark.Butterfly, flight, size * .43f * flap, White,
                    fade * EffectPlan.Ease(t * 2), 25 * Mathf.Cos(t * 3.49f), 1 / flap);
            }
        }

        private sealed class Marble
        {
            internal Vector3 Position, Velocity, Impact, Normal;
            internal bool ReturnShot;
            internal float Life, Hue, Flash, SampleAt;
            internal int Bounces, Length;
            internal readonly Vector3[] Trail = new Vector3[9];
        }

        private readonly Marble[] _balls = { new(), new(), new() };
        private void Pinball()
        {
            if (_time >= _next)
            {
                int n = _sequence++;
                var fresh = _balls[n % _balls.Length];
                float side = n % 2 == 0 ? -1 : 1;
                fresh.Life = 3.86f;
                fresh.Length = fresh.Bounces = 0;
                fresh.ReturnShot = false;
                fresh.SampleAt = fresh.Flash = 0;
                fresh.Hue = Mathf.Repeat(.247f + n * .346f, 1);
                fresh.Position = InSight(View(.87f, .32f * side, -.27f), .125f);
                fresh.Velocity = (_forward - _right * (.05f * side) + _up * .23f).normalized * 7.82f;
                _next = _time + (_reduced ? 2.7f : 1.33f);
            }
            foreach (var m in _balls)
            {
                if (m.Life <= 0) continue;
                m.Life -= _dt;
                float delta = _dt;
                m.Velocity.y -= 4.86f * delta;
                // Sweep along the motion vector. After a reflection use the remaining
                // time for that frame, with a small separation to clear the surface.
                for (int i = 0; i < 3 && delta > .0001f && m.Bounces < 8; i++)
                {
                    Vector3 dir = m.Velocity.normalized;
                    float distance = m.Velocity.magnitude * delta;
                    if (!Trace(m.Position, dir, distance + .08f, out var hit))
                    {
                        m.Position += m.Velocity * delta;
                        break;
                    }
                    float traveled = Mathf.Max(0, Vector3.Distance(hit.point, m.Position) - .08f);
                    delta *= 1 - Mathf.Clamp01(traveled / Mathf.Max(.001f, distance));
                    m.Impact = hit.point + hit.normal * .022f;
                    m.Normal = hit.normal;
                    m.Position = hit.point + hit.normal * .091f;
                    m.Velocity = Vector3.Reflect(m.Velocity, hit.normal).normalized * 7.82f;
                    if (Mathf.Abs(hit.normal.y) < .43f) m.ReturnShot = true;
                    else if (m.ReturnShot && hit.normal.y > .79f)
                    {
                        // Treat the next floor strike as a pinball flipper. The player's
                        // current gaze aims the return instead of losing the ball behind them.
                        var returnAim = (_flat + _right * Mathf.Sin(m.Hue * 6.28f) * .39f).normalized;
                        m.Velocity = returnAim * 5.4f + Up * 4.58f;
                        m.ReturnShot = false;
                        Burst(EffectMark.Rays, m.Position, 2, .61f, _look.Light, .46f, .39f, -.42f);
                    }
                    m.Flash = .46f;
                    m.Bounces++;
                    m.Hue = Mathf.Repeat(m.Hue + .086f, 1);
                    Burst(EffectMark.Bolt, m.Position, 4, .214f, Hue(m.Hue), 1.5f, .52f);
                    if (_time >= _soundAt)
                    {
                        _soundAt = _time + .107f;
                        _audio.Play(EffectCue.Bumper, Notes[(m.Bounces - 1) % Notes.Length],
                            Mathf.Clamp01(1.2f - Vector3.Distance(m.Position, _eye) * .07f) * .64f);
                        _pulse = .51f;
                    }
                    // Sound is rate limited across balls. Score every visible rebound,
                    // including a pair of hits that happen in the same frame.
                    if (m.Bounces >= 3 && Vector3.Dot(_forward, m.Position - _eye) > 0)
                        Respond($"Ricochet   ×{m.Bounces}", .85f);
                    if (m.Bounces == 8) m.Life = Mathf.Min(m.Life, .39f);
                }
                Color ink = Hue(m.Hue, .79f);
                if (m.Flash > 0)
                {
                    m.Flash -= _dt;
                    var rot = Surface(m.Normal, Mathf.Abs(m.Normal.y) < .91f ? Up : _flat);
                    _art.Draw(EffectMark.Target, m.Impact, rot * Quaternion.AngleAxis(m.Flash * 154, Vector3.forward),
                        1.48f - m.Flash * 2.27f, ink, EffectPlan.Ease(m.Flash / .34f));
                }
                if (_time >= m.SampleAt)
                {
                    m.SampleAt = _time + .029f;
                    m.Length = Mathf.Min(m.Length + 1, m.Trail.Length);
                    for (int j = m.Length - 1; j > 0; j--) m.Trail[j] = m.Trail[j - 1];
                    m.Trail[0] = m.Position;
                }
                float fade = EffectPlan.Ease(m.Life / .36f);
                // A minimum angular size keeps the ball readable at the other end of a street.
                float width = Mathf.Clamp(Vector3.Distance(m.Position, _eye) * .071f, .276f, .74f);
                for (int j = 1; j < m.Length; j++)
                {
                    float v = 1 - j / (float)m.Trail.Length;
                    Face(EffectMark.Dot, m.Trail[j], .84f * width * v, Hue(m.Hue - .029f * j, .74f), .92f * v * fade);
                }
                Face(EffectMark.Glow, m.Position + _forward * .02f, width * 3, ink, .86f * fade);
                Face(EffectMark.Ball, m.Position, width, White, fade);
                Face(EffectMark.Ring, m.Position - _forward * .013f, width * .96f, ink, fade, _time * 122);
                Face(EffectMark.Spark, m.Position + (_right + _up) * (.235f * width) - _forward * .025f,
                    width * .46f, White, .9f * fade, -11);
            }
        }
    }
}
