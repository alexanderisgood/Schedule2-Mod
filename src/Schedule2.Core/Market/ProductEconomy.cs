using System;
using Schedule2.Core.Effects;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Market
{
    public readonly struct PriceBand
    {
        public float Base { get; }
        public float Good { get; }
        public float Maximum { get; }
        public float Previous { get; }

        public PriceBand(float basis, float good, float maximum, float previous = 0)
        {
            Base = basis;
            Good = good;
            Maximum = maximum;
            Previous = previous;
        }

        // Native property totals include all previous effects. Score the final set
        // once against the original base. A 2x native valuation reaches Good.
        public float WithEffects(float native)
        {
            if (!float.IsFinite(native) || native <= Base) return Base;
            double lift = Math.Min(4, native / Base - 1);
            double value = lift <= 1
                ? Base + (Good - Base) * Math.Sqrt(lift)
                : Good + (Maximum - Good) * (Math.Sqrt(lift) - 1);
            return ProductEconomy.Round(value);
        }
    }

    public static class ProductEconomy
    {
        public static PriceBand? For(string id)
        {
            if (OpioidCatalog.TryGetBatch(id, out var spec, out _))
            {
                var (good, previous) = spec.Tier switch
                {
                    OpioidTier.Codeine => (130, 42),
                    OpioidTier.Percs => (105, 92),
                    OpioidTier.Morphine => (240, 165),
                    OpioidTier.Heroin => (330, 320),
                    _ => (425, 465)
                };
                return new PriceBand(spec.BasePrice, good, spec.MaxPrice, previous);
            }
            return id switch
            {
                ProductEffect.Ecstasy => new PriceBand(35, 60, 85, 82),
                ProductEffect.Mdma => new PriceBand(110, 175, 230, 72),
                ProductEffect.TwoCb => new PriceBand(125, 200, 275, 95),
                ProductEffect.Lsd => new PriceBand(140, 220, 300, 125),
                _ => null
            };
        }

        internal static float Round(double value) => (float)Math.Max(1, Math.Round(value, MidpointRounding.AwayFromZero));

        // These are cumulative per-unit values, never a fresh 60% on every pass.
        // The first cut can pay for filler. Further cuts trade revenue for volume.
        private static double CutFactor(int depth) => depth switch
        {
            <= 0 => 1,
            1 => .60,
            2 => .31,
            _ => .13636 * Math.Pow(.4, depth - 3)
        };

        public static float CutValue(float original, int depth) => Round(original * CutFactor(depth));

        public static float NextCut(float current, int depth)
        {
            if (depth <= 0) return CutValue(current, 1);
            double ratio = depth >= 3 ? .4 : CutFactor(depth + 1) / CutFactor(depth);
            return Round(current * ratio);
        }

        // A native strain can carry eight properties. Leave its own valuation
        // alone. This fallback only bounds the native share of a custom recipe.
        private static PriceBand Reference(string id) => For(id) ?? id switch
        {
            "weed" => new PriceBand(45, 195, 500),
            "shrooms" => new PriceBand(75, 225, 500),
            "meth" => new PriceBand(70, 240, 500),
            _ => new PriceBand(150, 330, 550)
        };

        public static PriceBand ForBatch(BatchComposition batch)
        {
            if (batch.Substances.Count == 1 && batch.Cuts == 0 && For(batch.Primary) is { } single)
                return single;
            double basis = 0, good = 0, max = 0, strength = 0;
            foreach (var part in batch.Substances)
            {
                var band = Reference(part.Key);
                basis += band.Base * part.Value;
                good += band.Good * part.Value;
                max += band.Maximum * part.Value;
                strength += part.Value;
            }
            // A blend of strong and diluted inputs has its actual weighted
            // strength. Never restore 100% by giving it a new name or property.
            double scale = batch.Cuts <= 0 ? 1 : strength < .000001 ? 0 :
                batch.Substances.Count == 1 ? CutFactor(batch.Cuts) / strength :
                Math.Min(1.24, 1 / strength);
            double premium = batch.Substances.Count > 1
                ? BlendRecipe.Multiplier(BlendRecipe.CompatibilityFor(batch)) : 1;
            return new PriceBand(Round(Math.Min(max, basis * premium) * scale),
                Round(Math.Min(max, good * premium) * scale), Round(max * scale));
        }

        public static float Bound(BatchComposition batch, float price)
        {
            var band = ForBatch(batch);
            return float.IsFinite(price) ? Math.Clamp(Round(price), 1, band.Maximum) : band.Base;
        }

        public static float Restore(BatchComposition batch, float stored, bool pricedInputs)
        {
            if (pricedInputs || batch.Cuts == 0) return Bound(batch, stored);
            // Older descriptors sold two diluted units for the full price of one
            // each. The stored figure is the old clean basis, even on later cuts.
            if (batch.Substances.Count == 1 && For(batch.Primary) is { } single &&
                (stored == single.Previous || stored == single.Base))
                return CutValue(single.Base, batch.Cuts);
            return Bound(batch, CutValue(stored, batch.Cuts));
        }
    }
}
