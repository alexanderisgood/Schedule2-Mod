using System;
using System.Collections.Generic;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Effects
{
    // Keep the first nine values in product order. FromBatch uses this order to break ties.
    public enum EffectKind
    {
        Warmth, SlowPulse, Relief, HeavyLids, FentLean, Bloom, Pinball, DanceFloor, Hearts,
        Bubbles, MoonBoots, SnowGlobe, AlleyCats, ShadowTag,
        SweetLeaf, DiscoBud, Wonderland, NeonHaze, FairyRing, Kaleidoscope, Heartbeat,
        Aurora, Stardust, Pulsewave
    }

    public sealed class EffectActivity
    {
        public EffectKind Kind { get; }
        public string Name { get; }
        public string Hint { get; }

        internal EffectActivity(EffectKind kind, string name, string hint)
        {
            Kind = kind;
            Name = name;
            Hint = hint;
        }
    }

    // This is also the source for the product descriptions and the native effect timers.
    public sealed class ProductEffect
    {
        public const string Lsd = "schedule2:lsd";
        public const string TwoCb = "schedule2:2cb";
        public const string Ecstasy = "schedule2:ecstasy";
        public const string Mdma = "schedule2:mdma";

        public static IReadOnlyList<ProductEffect> All { get; } = Array.AsReadOnly(new[]
        {
            new ProductEffect(OpioidCatalog.Codeine.ProductId, EffectKind.Warmth, "Warmth",
                "A faint warmth comes and goes with each breath.", 43, 13, 15),
            new ProductEffect(OpioidCatalog.Percs.ProductId, EffectKind.SlowPulse, "Slow Pulse",
                "Pause after walking to hear your pulse settle.", 54, 11, 19),
            new ProductEffect(OpioidCatalog.Morphine.ProductId, EffectKind.Relief, "Pain Relief",
                "Rest for three seconds to recover a little health.", 65, 7, 22),
            new ProductEffect(OpioidCatalog.Heroin.ProductId, EffectKind.HeavyLids, "Heavy Lids",
                "Your eyelids get heavy when you stay still.", 59, 3.5f, 21),
            new ProductEffect(OpioidCatalog.Fentanyl.ProductId, EffectKind.FentLean, "Fent Lean",
                "You slump forward at rest. Move to straighten up.", 39, 2, 15),
            new ProductEffect(Lsd, EffectKind.Bloom, "Wild Bloom",
                "Look around to paint the town with flowers.", 112, 17, 31),
            new ProductEffect(TwoCb, EffectKind.Pinball, "Pinball",
                "Look towards a wall to start a chain of ricochets.", 66, 10, 19),
            new ProductEffect(Ecstasy, EffectKind.DanceFloor, "Disco Fever",
                "Walk to build the beat. Jump on the beat for a flourish.", 54, 9, 18),
            new ProductEffect(Mdma, EffectKind.Hearts, "Heart to Heart",
                "Look at people to see how close you are.", 61, 12, 21)
        });

        public string Id { get; }
        public EffectActivity Signature { get; }
        public EffectKind Kind => Signature.Kind;
        public string Name => Signature.Name;
        public string Hint => Signature.Hint;
        public bool IsOpioid => Kind is EffectKind.Warmth or EffectKind.SlowPulse or EffectKind.Relief
            or EffectKind.HeavyLids or EffectKind.FentLean;
        public string Description => Id switch
        {
            Lsd => "The trip varies. Flowers, cats, bubbles or ice.",
            TwoCb => "The trip varies. Pinball, bubbles, a ghost or Moon Boots.",
            _ => Name + " — " + Hint
        };
        public int Seconds { get; }
        public float Onset { get; }
        public float Tail { get; }

        private ProductEffect(string id, EffectKind kind, string name, string hint, int seconds, float onset, float tail)
        {
            Id = id;
            Signature = new EffectActivity(kind, name, hint);
            Seconds = seconds;
            Onset = onset;
            Tail = tail;
        }

        public static ProductEffect? Find(string? id)
        {
            if (OpioidCatalog.TryGetBatch(id, out var spec, out _)) id = spec.ProductId;
            foreach (var effect in All)
                if (string.Equals(id, effect.Id, StringComparison.OrdinalIgnoreCase)) return effect;
            return null;
        }

        public static ProductEffect For(OpioidTier tier) => Find(OpioidCatalog.GetSpec(tier).ProductId)!;

        internal static float Fraction(double value) => value > 0 && !double.IsInfinity(value)
            ? (float)Math.Min(value, 1) : 0;

        public int Duration(float strength) => Math.Max(1, (int)Math.Round(Seconds * Fraction(strength)));
    }

    public readonly struct EffectPlan
    {
        public ProductEffect Main { get; }
        public EffectActivity Activity { get; }
        public bool IsHybrid { get; }
        public float Strength { get; }
        public int Seconds => Main.Duration(Strength);
        public ProductEffect? Accent { get; }
        public float AccentStrength { get; }

        public EffectPlan(ProductEffect main, float strength = 1, ProductEffect? accent = null, float accentStrength = 0)
        {
            Main = main;
            Activity = main.Signature;
            IsHybrid = false;
            Strength = ProductEffect.Fraction(strength);
            Accent = accent != main && accentStrength > 0 ? accent : null;
            AccentStrength = Accent == null ? 0 : ProductEffect.Fraction(accentStrength);
        }

        private EffectPlan(ProductEffect main, float strength, EffectActivity hybrid) : this(main, strength)
        {
            Activity = hybrid;
            IsHybrid = true;
        }

        internal EffectPlan(EffectPlan source, EffectActivity activity)
        {
            this = source;
            Activity = activity;
        }

        // Keep the original product's identity and potency. The strongest other custom
        // ingredient adds a visual signature, never a second set of movement or health effects.
        public static EffectPlan? FromBatch(BatchComposition batch)
        {
            ProductEffect? primary = ProductEffect.Find(batch.Primary), first = null, other = null;
            double a = 0, b = 0;
            foreach (var part in batch.Substances)
            {
                var next = ProductEffect.Find(part.Key);
                double share = ProductEffect.Fraction(part.Value);
                if (next == null || share <= 0) continue;
                if (next == primary || first == null || (first != primary && Better(next, share, first, a)))
                {
                    other = first;
                    b = a;
                    first = next;
                    a = share;
                }
                else if (Better(next, share, other, b))
                {
                    other = next;
                    b = share;
                }
            }
            if (first == null) return null;
            // Keep the original timer, but play just the special scene. Neither ingredient
            // can roll a second trip, add an accent or grant a movement bonus.
            return HybridShow.Find(BlendRecipe.SpecialName(batch)) is { } hybrid
                ? new EffectPlan(first, (float)a, hybrid)
                : new EffectPlan(first, (float)a, other, (float)b);

            static bool Better(ProductEffect candidate, double share, ProductEffect? current, double previous) =>
                share > previous || share == previous && (current == null || candidate.Kind < current.Kind);
        }

        public float Level(float age)
        {
            if (age <= 0 || age >= Seconds) return 0;
            float easeIn = Math.Min(Main.Onset, Seconds * .43f);
            float easeOut = Math.Min(Main.Tail, Seconds * .55f);
            return Strength * Ease(age / easeIn) * Ease((Seconds - age) / easeOut);
        }

        // Give the player something to discover while the slower screen tint builds.
        public float WorldLevel(float age) => Strength * Ease(age / Math.Min(.8f, Seconds * .33f)) *
            Ease((Seconds - age) / Math.Min(4, Seconds * .44f));

        public static float Ease(float t)
        {
            t = Math.Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }
    }
}
