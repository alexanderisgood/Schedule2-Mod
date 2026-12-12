using Schedule2.Core.Effects;
using UnityEngine;

namespace Schedule2.Products
{
    internal sealed partial class EffectStage
    {
        private float _walkTime, _settle;
        internal float EdgePulse { get; private set; }

        // No particle stage, targets or movement abilities for these products, even
        // in a blend. The only active mechanic here is the existing capped recovery.
        private void Opioid(bool standing)
        {
            EdgePulse = 0;
            switch (_plan.Activity.Kind)
            {
                case EffectKind.Warmth:
                    EdgePulse = .5f + .5f * Mathf.Sin(_time * 1.22f);
                    if (standing && _time >= 1.45f && _time >= _soundAt)
                    {
                        _soundAt = _time + Range(11, 16);
                        _audio.Play(EffectCue.Breath, Range(.93f, 1.06f), .18f);
                    }
                    break;
                case EffectKind.SlowPulse:
                    if (_moving)
                    {
                        _walkTime += _dt;
                        _settle = 0;
                    }
                    else if (_walkTime >= .85f && _grounded)
                    {
                        _walkTime = 0;
                        _settle = 3.4f;
                        _next = _time;
                    }
                    _settle = Mathf.Max(0, _settle - _dt);
                    if (_settle > 0 && _time >= _next)
                    {
                        _soundAt = _time;
                        _next = _time + 1.44f - .12f * _settle;
                        _audio.Play(EffectCue.Heartbeat, .77f + .05f * _settle, .14f * _settle);
                    }
                    EdgePulse = _settle / 3.4f * Mathf.Exp(-3 * (_time - _soundAt));
                    break;
                case EffectKind.Relief:
                    Recovery = _rest.Step(_dt, _grounded && !_moving, _plan.Strength, _missingHealth);
                    EdgePulse = _rest.Level;
                    if (Recovery > 0)
                    {
                        Respond($"+{Recovery} HP");
                        _audio.Play(EffectCue.Breath, 1.08f, .27f);
                    }
                    break;
                case EffectKind.HeavyLids:
                case EffectKind.FentLean:
                    Response.Step(_dt, standing, _plan.Level(_time));
                    if (Response.Exhale) _audio.Play(EffectCue.Breath, Range(.81f, .94f), .32f);
                    break;
            }
        }
    }
}
