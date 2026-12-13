using System;
using Schedule2.Core.Effects;
using UnityEngine;

namespace Schedule2.Products
{
    // A single local scene per active product. The game adapter supplies the actual
    // movement, jump button and relationship data. This class owns no input bindings.
    internal sealed partial class EffectStage : IDisposable
    {
        private static readonly Color White = Color.white;
        private static readonly Vector3 Up = Vector3.up;
        private static readonly float[] Notes = { 1f, 1.12246f, 1.25992f, 1.49831f, 1.68179f, 2f, 1.68179f, 1.49831f };
        private readonly EffectPlan _plan;
        private readonly EffectLook _look;
        private readonly EffectArt _art;
        private readonly EffectAudio _audio;
        private readonly HybridShow? _hybrid;
        // Each session gets fresh placements without advancing the game's random stream.
        private readonly System.Random _random;
        private readonly Transform _player;
        internal OpioidResponse Response { get; }
        private readonly Mote[] _motes = new Mote[34];
        private int _moteCursor, _sequence;
        private Vector3 _eye, _feet, _forward, _right, _up, _flat;
        private Quaternion _facing;
        private bool _placed, _reduced, _moving, _grounded, _jump;
        private float _time, _dt, _speed, _next, _pulse, _soundAt;
        private int _missingHealth;
        internal float Lift { get; private set; }
        internal int Recovery { get; private set; }
        internal float Pulse => _pulse;
        internal float Groove => _beat.Groove;

        internal EffectStage(EffectPlan plan, Transform player, GameObject root, EffectArt art,
            System.Random? random = null)
        {
            _random = random ?? new System.Random();
            _plan = plan;
            _player = player;
            _look = EffectLook.For(plan.Activity.Kind);
            if (plan.IsHybrid) _hybrid = new HybridShow(_random);
            Response = new OpioidResponse(plan.Activity.Kind, _random);
            _art = art;
            _audio = new EffectAudio(root);
        }

        public void Dispose() => _audio.Dispose();

        internal void Suspend()
        {
            _moon.Cancel();
            _hybrid?.Suspend();
            _rest.ResetMovement();
            Response.Reset();
            _walkTime = _settle = EdgePulse = 0;
            _audio.SetLevel(0);
            _placed = false;
            _pulse = _speed = 0;
            _catLife = _lastPop = _stepCount = 0;
            _following = false;
            _chase.Reset();
            _boosted = false;
            Lift = Recovery = 0;
            _next = _soundAt = _layoutAt = 0;
            _friend = null;
            Array.Clear(_motes, 0, _motes.Length);
            Array.Clear(_bubbles, 0, _bubbles.Length);
            Array.Clear(_flowers, 0, _flowers.Length);
            foreach (var ball in _balls) ball.Life = 0;
        }

        internal void HitCeiling() => _moon.Cancel();

        internal void Step(Transform camera, Vector3 feet, float age, float dt, bool grounded, bool jump,
            int missingHealth, bool reduced, bool sound, Transform? friend = null, float friendship = 0, bool busy = false)
        {
            Lift = Recovery = 0;
            if (dt <= 0) return;
            _dt = Mathf.Min(.1f, dt);
            _time = age;
            _reduced = reduced;
            _jump = jump;
            _grounded = grounded;
            _missingHealth = missingHealth;
            _pulse = Mathf.Max(0, _pulse - 2.25f * dt);
            var lastForward = _forward;
            _eye = camera.position;
            _facing = camera.rotation;
            _forward = _facing * Vector3.forward;
            _right = _facing * Vector3.right;
            _up = _facing * Up;
            _flat = Vector3.Cross(_right, Up).normalized;
            Vector3 shift = feet - _feet;
            if (_placed && (shift.sqrMagnitude > 16 || dt > .3f)) Suspend();
            if (!_placed)
            {
                _placed = true;
                _lastStep = feet;
                _speed = 0;
            }
            else
            {
                shift.y = 0;
                _speed = Mathf.Lerp(_speed, Mathf.Min(11, shift.magnitude / dt), Mathf.Min(1, dt * 14));
            }
            _feet = feet;
            _moving = _speed > .38f;
            float level = _plan.WorldLevel(age);
            _audio.SetLevel(sound ? level : 0);
            if (_plan.Main.IsOpioid)
            {
                // Aiming or even a short step should bring the head back up. Compare
                // unmodified camera directions so our own animation can't cancel itself.
                bool turning = (lastForward - _forward).sqrMagnitude > .055f * .055f * dt * dt;
                bool standing = grounded && !busy && !_moving && !turning &&
                                shift.sqrMagnitude < .12f * .12f * dt * dt;
                Opioid(standing);
                return;
            }
            // A quarter-share lead should still have readable sprites. Keep the
            // original fade envelope, timer, sound level and low screen tint.
            _art.Begin(_eye, _forward, _hybrid == null ? level : level / Mathf.Sqrt(_plan.Strength));
            if (_hybrid != null) DrawHybrid(_hybrid);
            else switch (_plan.Activity.Kind)
            {
                case EffectKind.Bubbles: SodaPop(); break;
                case EffectKind.MoonBoots: MoonBoots(dt); break;
                case EffectKind.SnowGlobe: SnowGlobe(); break;
                case EffectKind.AlleyCats: StrayCats(); break;
                case EffectKind.ShadowTag: ShadowTag(); break;
                case EffectKind.Bloom: WildBloom(); break;
                case EffectKind.Pinball: Pinball(); break;
                case EffectKind.DanceFloor: DanceFloor(); break;
                case EffectKind.Hearts: HeartToHeart(friend, friendship); break;
            }
            if (_plan.Accent is { IsOpioid: false } accent) Accent(EffectLook.For(accent.Kind));
            DrawMotes();
            _art.End();
        }

        private void TriggerPulse() => _pulse = 1;

        private void Accent(EffectLook look)
        {
            // Keep the secondary ingredient at the edges. Its share controls its visibility.
            float visibility = Mathf.Sqrt(_plan.AccentStrength);
            float cycle = _time * (_reduced ? .24f : .53f);
            for (int i = 0; i < 2; i++)
            {
                float phase = cycle + i * Mathf.PI;
                Vector3 position = View(1.9f, (i == 0 ? -.72f : .72f) + .09f * Mathf.Cos(phase),
                    .24f * Mathf.Sin(phase));
                Face(look.Icon, position, .17f + .06f * _pulse, White, visibility * (.55f + .4f * _pulse),
                    12 * Mathf.Sin(phase));
            }
        }

        private float Range(float min, float max) => min + (float)_random.NextDouble() * (max - min);
        private static Color Hue(float t, float saturation = .65f) =>
            Color.HSVToRGB(Mathf.Repeat(t, 1), saturation, 1);
        private static float Fade(float age, float life, float intro = .25f, float outro = .5f) =>
            EffectPlan.Ease(age / intro) * EffectPlan.Ease((life - age) / outro);

        private Vector3 View(float depth, float x, float y) =>
            _eye + depth * (_forward + _right * x + _up * y);

        private void Face(EffectMark mark, Vector3 point, float size, Color color, float alpha,
            float spin = 0, float aspect = 1) =>
            _art.Draw(mark, point, spin == 0 ? _facing : _facing * Quaternion.AngleAxis(spin, Vector3.forward),
                size, color, alpha, aspect);

        private static Quaternion Surface(Vector3 normal, Vector3 up) =>
            Quaternion.LookRotation(-normal, Vector3.ProjectOnPlane(up, normal));

        private bool Trace(Vector3 start, Vector3 direction, float distance, out RaycastHit hit)
        {
            const int layers = Physics.DefaultRaycastLayers;
            // Ignore our own character and the oversized tree sound volumes on the map.
            for (int i = 0; i < 4 && distance > .01f; i++)
            {
                if (!Physics.Raycast(start, direction, out hit, distance, layers, QueryTriggerInteraction.Ignore)) return false;
                var t = hit.transform;
                if (!t.IsChildOf(_player) && GameBridge.MapTreeSound(t) == null) return true;
                float skip = hit.distance + .02f;
                distance -= skip;
                start += direction * skip;
            }
            hit = default;
            return false;
        }

        private bool Floor(Vector3 position, out RaycastHit hit) =>
            Trace(position + Up * 1.15f, Vector3.down, 2.65f, out hit) && hit.normal.y > .68f;

        private Vector3 InSight(Vector3 point, float clearance = .32f)
        {
            var gap = point - _eye;
            return Trace(_eye, gap.normalized, gap.magnitude, out var hit)
                ? hit.point - gap.normalized * Mathf.Min(clearance, Vector3.Distance(hit.point, _eye) * .32f)
                : point;
        }

        private struct Mote
        {
            internal EffectMark Mark;
            internal Vector3 Position, Velocity;
            internal Color Color;
            internal float Size, Spin, Life, Duration, Gravity;
        }

        private void Burst(EffectMark mark, Vector3 origin, int count, float size, Color color,
            float speed = 1, float life = .75f, float gravity = 1.3f)
        {
            if (_reduced) count = Mathf.Max(1, count / 3);
            for (int i = 0; i < count; ++i)
            {
                float angle = 2 * Mathf.PI * (i + Range(-.24f, .24f)) / count;
                var dir = _right * Mathf.Cos(angle) + _up * Mathf.Sin(angle) + _forward * Range(-.42f, .42f);
                ref var p = ref _motes[_moteCursor++ % _motes.Length];
                p.Mark = mark;
                p.Position = origin;
                p.Velocity = dir * (speed * Range(.55f, 1.28f)) + Up * (.24f * speed);
                p.Color = color;
                p.Size = size * Range(.73f, 1.24f);
                p.Spin = Range(-165, 165);
                p.Life = p.Duration = life * Range(.72f, 1.25f);
                p.Gravity = gravity;
            }
        }

        private void DrawMotes()
        {
            for (int i = 0; i < _motes.Length; i++)
            {
                ref var p = ref _motes[i];
                if (p.Life <= 0) continue;
                p.Life -= _dt;
                p.Position += p.Velocity * _dt;
                p.Velocity.y -= p.Gravity * _dt;
                float u = p.Life / p.Duration;
                float flap = p.Mark is EffectMark.Moth or EffectMark.Butterfly
                    ? .65f + .35f * Mathf.Cos(p.Life * 26) : 1;
                Face(p.Mark, p.Position, p.Size * flap * (.5f + .5f * u), p.Color,
                    EffectPlan.Ease(u * 2.1f), p.Spin * (1 - u) * .55f, 1 / flap);
            }
        }
    }
}
