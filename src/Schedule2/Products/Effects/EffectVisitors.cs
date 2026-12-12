using S1API.Entities;
using Schedule2.Core.Effects;
using UnityEngine;

namespace Schedule2.Products
{
    internal sealed partial class EffectStage
    {
        internal Transform? PersonInSight(Transform camera, out float friendship)
        {
            friendship = 0;
            if (!Trace(camera.position, camera.forward, 9, out var hit)) return null;
            // Only resolve the first solid object under the reticle. Never scan every
            // NPC in town, and never display a relationship through a wall.
            for (var t = hit.transform; t != null; t = t.parent)
            {
                if (GameBridge.GetNativeComponent(t.gameObject, "ScheduleOne.NPCs.NPC") is not { } native) continue;
                if (GameBridge.GetMember(native, "ID") is string id && NPC.Get(id) is { } npc &&
                    npc.IsVisible && npc.IsConscious && !npc.IsInBuilding && !npc.IsInVehicle &&
                    npc.Relationship is { } relationship)
                {
                    friendship = Mathf.Clamp01(relationship.Normalized);
                    return npc.Transform;
                }
                break;
            }
            return null;
        }

        private Vector3 _cat;
        private float _catLife, _watched;
        private int _found;

        private void StrayCats()
        {
            if (_catLife <= 0 && _time >= _next)
            {
                float sign = _sequence++ % 2 == 0 ? -1 : 1;
                _next = _time + .32f;
                for (int i = 0; i < 5; i++)
                {
                    float depth = Range(3.1f, 5.3f) - .46f * i;
                    var p = _feet + (_flat + _right * (sign * Range(.26f, .64f))) * depth;
                    if (Floor(p, out var hit))
                    {
                        var delta = hit.point + Up * .58f - _eye;
                        if (!Trace(_eye, delta.normalized, delta.magnitude - .08f, out _))
                        {
                            _cat = hit.point;
                            _catLife = 7;
                            _watched = 0;
                            break;
                        }
                    }
                    sign *= -1;
                }
            }
            if (_catLife <= 0) return;
            _catLife -= _dt;
            float age = 7 - _catLife;
            float alpha = Fade(age, 7, .39f, .65f);
            var body = _cat + Up * (.491f + .014f * Mathf.Sin(_time * 2.4f));
            Vector3 sight = body + Up * .19f - _eye;
            float depthToCat = Vector3.Dot(_forward, sight);
            bool watching = depthToCat > 0 && (sight - _forward * depthToCat).magnitude < .39f + depthToCat * .049f;
            _watched = watching ? _watched + _dt : 0;
            if (age > .6f && (_watched > .19f || sight.sqrMagnitude < 1.94f) &&
                !Trace(_eye, sight.normalized, sight.magnitude - .07f, out _))
            {
                _found++;
                _catLife = 0;
                _next = _time + 1.4f;
                _audio.Play(EffectCue.Purr, .94f + .049f * (_found % 4), .67f);
                Burst(EffectMark.Moth, body, 14, .23f, White, 1.63f, 1.85f, -1.17f);
                Burst(EffectMark.Spark, body, 12, .144f, _look.Light, 1.07f);
                Respond(_found == 1 ? "Here, kitty!" : $"Cats spotted   ×{_found}");
                return;
            }
            Face(EffectMark.Glow, body + _forward * .06f, 1.67f, new Color(.84f, .4f, 1), .51f * alpha);
            Face(EffectMark.Cat, body, 1.08f, White, alpha);
            for (int i = 0; i < 4; i++)
            {
                float a = _time * 1.75f + i * 1.83f;
                var p = body + _right * (.67f * Mathf.Cos(a)) +
                        Up * (.22f + .41f * Mathf.Sin(2.27f * a)) + _flat * (.38f * Mathf.Sin(a));
                float flap = .7f + .3f * Mathf.Sin(14.2f * _time + i);
                Face(EffectMark.Moth, p, .189f * flap, White, alpha, 27 * Mathf.Sin(a), 1 / flap);
                Face(EffectMark.Spark, p - _right * .14f, .076f, _look.Light, alpha * flap, _time * 72);
            }
            if (_catLife <= 0 || sight.sqrMagnitude > 121)
            {
                _catLife = 0;
                _next = _time + .23f;
            }
        }

        private struct StepPrint
        {
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal float At;
        }

        private readonly StepPrint[] _path = new StepPrint[22];
        private int _stepCount;
        private readonly ShadowChase _chase = new();
        private bool _following;
        private Vector3 _lastStep, _ghost;

        private void ShadowTag()
        {
            Vector3 stride = Vector3.ProjectOnPlane(_feet - _lastStep, Up);
            if (_grounded && stride.sqrMagnitude > .218f)
            {
                Vector3 dir = stride.normalized;
                var step = _lastStep + Vector3.Cross(Up, dir) * (_stepCount % 2 == 0 ? .117f : -.117f);
                if (Floor(step, out var hit))
                {
                    ref var footprint = ref _path[_stepCount++ % _path.Length];
                    footprint.Position = hit.point + hit.normal * .026f;
                    footprint.Rotation = Surface(hit.normal, dir);
                    footprint.At = _time;
                }
                _lastStep = _feet;
            }
            for (int i = 0; i < Mathf.Min(_stepCount, _path.Length); i++)
            {
                ref var step = ref _path[i];
                float age = _time - step.At;
                if (age > 5) continue;
                float fade = Fade(age, 5, .13f, 2);
                _art.Draw(EffectMark.Foot, step.Position, step.Rotation, .344f, _look.Light, fade);
                _art.Draw(EffectMark.Glow, step.Position, step.Rotation, .69f, _look.Light, fade * .32f);
            }

            // When stationary the spirit comes around to peek. While walking it follows
            // previous footsteps, so turning around or backing up reveals the pursuit.
            if (!_following && _time >= _next)
            {
                _ghost = InSight(View(3.6f, _sequence++ % 2 == 0 ? .425f : -.43f, -.07f));
                _following = true;
                _chase.Reset();
            }
            if (_following)
            {
                Vector3 target = _ghost;
                if (_chase.Idle < .6f && _stepCount >= 4)
                {
                    var delayed = _path[(_stepCount - Mathf.Min(_stepCount, 8)) % _path.Length];
                    target = delayed.Position + Up * 1.25f;
                }
                else if (_chase.Idle > .65f)
                    target = View(2.35f - _chase.Closing * 1.23f,
                        .49f * Mathf.Sin(_time * 1.58f) * (1 - .71f * _chase.Closing), .01f);
                _ghost = Vector3.Lerp(_ghost, target, 1 - Mathf.Exp(-2f * _dt));
                var p = _ghost + Up * (.14f * Mathf.Sin(_time * 3.2f));
                Face(EffectMark.Glow, p + _forward * .1f, 1.55f, _look.Light, .35f);
                Face(EffectMark.Ghost, p, .71f, White, .93f, 7 * Mathf.Sin(_time * 2));
                Face(EffectMark.Pulse, p - Up * .398f, .54f, _look.Light, .7f, 0, .45f);
                for (int i = 0; i < 5; i++)
                {
                    float u = Mathf.Repeat(i * .2f + _time * .64f, 1);
                    Face(EffectMark.Dot, p - Up * (.25f + u * .61f) + _right * (.16f * Mathf.Cos(i * 9 + _time * 3)),
                        .084f * (1 - u), _look.Light, 1 - u);
                }
                var reaction = _chase.Step(_dt, _moving, _stepCount >= 5 && (_ghost - _eye).sqrMagnitude < 1.14f);
                if (_chase.Closing > 0)
                    Face(EffectMark.Ring, p, 1.39f - _chase.Closing * .59f,
                        Color.Lerp(_look.Light, new Color(1, .35f, .56f), _chase.Closing), .78f, 33 * _time);
                if (reaction == ChaseEvent.Warning)
                {
                    _audio.Play(EffectCue.Heartbeat, 1.17f, .8f);
                    Respond("Move to dodge!", 1.32f);
                }
                else if (reaction is ChaseEvent.Dodge or ChaseEvent.Tagged)
                {
                    bool dodged = reaction == ChaseEvent.Dodge;
                    _following = false;
                    _next = _time + 2.3f;
                    _audio.Play(dodged ? EffectCue.Bumper : EffectCue.Heartbeat, 1f, .79f);
                    Burst(EffectMark.Ghost, p, 4, .20f, White, 1.65f, 1.28f, -.44f);
                    Burst(EffectMark.Pulse, p, 6, .23f, _look.Light, 1.1f);
                    Respond(dodged ? $"Dodged!   ×{_chase.Dodges}" : "Tagged!");
                }
            }
            if (_following && _time > _soundAt && _moving && _stepCount >= 3)
            {
                _soundAt = _time + Mathf.Max(.76f, 1.64f - .11f * _speed);
                _audio.Play(EffectCue.Heartbeat, 1 + .022f * _speed, .42f);
                _pulse = .57f;
            }
        }
    }
}
