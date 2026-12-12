using System;

namespace Schedule2.Core.Effects
{
    // Local to the player. Selection happens when an effect starts, never while
    // looking at inventory, estimating a batch, resuming a pause or drawing a frame.
    public sealed class TripSelector
    {
        private static readonly EffectActivity Bubbles = new(EffectKind.Bubbles, "Soda Pop",
            "Look at a bubble to pop it. Chain pops play a tune.");
        private readonly Pool _lsd = new(Bubbles,
            new EffectActivity(EffectKind.AlleyCats, "Stray Cats", "Catch a cat looking at you and watch it scatter."),
            new EffectActivity(EffectKind.SnowGlobe, "Snow Globe", "Stand still to grow ice. Move to shatter it."));
        private readonly Pool _twoCb = new(Bubbles,
            new EffectActivity(EffectKind.ShadowTag, "Shadow Tag", "Move when the ghost gets close to dodge it."),
            new EffectActivity(EffectKind.MoonBoots, "Moon Boots", "Jump again in the air for a second lift."));
        private readonly Random _random;

        public TripSelector(Random random) => _random = random;

        public EffectPlan Draw(EffectPlan plan)
        {
            if (plan.Strength <= 0 || plan.Activity != plan.Main.Signature) return plan;
            var pool = plan.Main.Id switch
            {
                ProductEffect.Lsd => _lsd,
                ProductEffect.TwoCb => _twoCb,
                _ => null
            };
            return pool == null ? plan : new EffectPlan(plan, pool.Draw(_random, plan.Main.Signature));
        }

        private sealed class Pool
        {
            private readonly EffectActivity[] _choices;
            private int _remaining, _signatureRun;
            private bool _played;

            internal Pool(params EffectActivity[] choices) => _choices = choices;

            internal EffectActivity Draw(Random random, EffectActivity signature)
            {
                // Keep the original activity common, but guarantee variety by the third use.
                if (_signatureRun < 2 && random.Next(100) < 60)
                {
                    ++_signatureRun;
                    return signature;
                }
                _signatureRun = 0;
                // Deal each surprise once per round. The last draw ends up at slot
                // zero, so skip it on the first draw of the next round.
                bool restart = _remaining == 0;
                int first = restart && _played ? 1 : 0;
                if (restart) _remaining = _choices.Length;
                _played = true;
                int pick = random.Next(first, _remaining);
                int end = --_remaining;
                (_choices[pick], _choices[end]) = (_choices[end], _choices[pick]);
                return _choices[end];
            }
        }
    }
}
