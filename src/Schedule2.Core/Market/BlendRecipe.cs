using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Effects;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Market
{
    public enum BlendCompatibility { Poor, Neutral, Good, Excellent, Legendary }

    public sealed class BlendSignature
    {
        public string Name { get; }
        public string Property { get; }
        public string[] Substances { get; }
        public BlendCompatibility Compatibility { get; }

        internal BlendSignature(string name, string property, BlendCompatibility compatibility, params string[] substances)
        {
            Name = name;
            Property = property;
            Compatibility = compatibility;
            Substances = substances;
        }

        internal bool Matches(BatchComposition batch) =>
            Substances.Length == batch.Substances.Count && Substances.All(id => batch.Share(id) > 0);
    }

    public sealed class BlendRecipe
    {
        public static IReadOnlyList<BlendSignature> Signatures { get; } = new BlendSignature[]
        {
            new("Sweet Leaf", "euphoric", BlendCompatibility.Good, "weed", ProductEffect.Mdma),
            new("Disco Bud", "energizing", BlendCompatibility.Good, "weed", ProductEffect.Ecstasy),
            new("Wonderland", "thoughtprovoking", BlendCompatibility.Excellent, "weed", ProductEffect.Lsd),
            new("Neon Haze", "glowie", BlendCompatibility.Good, "weed", ProductEffect.TwoCb),
            new("Fairy Ring", "brighteyed", BlendCompatibility.Excellent, "shrooms", ProductEffect.Mdma),
            new("Kaleidoscope", "electrifying", BlendCompatibility.Excellent, ProductEffect.Lsd, ProductEffect.TwoCb),
            new("Heartbeat", "refreshing", BlendCompatibility.Good, ProductEffect.Mdma, ProductEffect.Ecstasy),
            new("Aurora", "glowie", BlendCompatibility.Legendary, "weed", ProductEffect.TwoCb, ProductEffect.Lsd),
            new("Stardust", "brighteyed", BlendCompatibility.Legendary, "shrooms", ProductEffect.Mdma, ProductEffect.Lsd),
            new("Pulsewave", "electrifying", BlendCompatibility.Legendary, ProductEffect.Mdma, ProductEffect.Ecstasy, ProductEffect.TwoCb)
        };

        public BatchComposition Composition { get; }
        public bool IsCut { get; }
        public const int OutputPerPair = 2;
        public int Yield => OutputPerPair;
        public string? Name { get; }
        public string? Property { get; }
        public BlendCompatibility Compatibility { get; }

        private BlendRecipe(BatchComposition composition, bool cut, bool fresh)
        {
            Composition = composition;
            IsCut = cut;
            var signature = Signature(composition);
            Name = signature?.Name;
            Property = fresh ? signature?.Property : null;
            Compatibility = fresh ? CompatibilityFor(composition) : BlendCompatibility.Neutral;
        }

        private static BlendSignature? Signature(BatchComposition batch)
        {
            if (batch.Cuts != 0 || batch.Substances.Count is < 2 or > 3) return null;
            // Only exact 1:1 pairs and 2:1:1 triples qualify. All of these
            // fractions are exact binary values, including after a save round trip.
            if (batch.Substances.Count == 2 ? batch.Substances.Values.Any(v => v != .5) :
                batch.Substances.Values.Count(v => v == .5) != 1 ||
                batch.Substances.Values.Count(v => v == .25) != 2) return null;
            return Signatures.FirstOrDefault(s => s.Matches(batch));
        }

        public static string? SpecialName(BatchComposition batch) => Signature(batch)?.Name;

        public static BlendCompatibility CompatibilityFor(BatchComposition batch)
        {
            if (Signature(batch) is { } special) return special.Compatibility;
            if (batch.Cuts > 0 || batch.Substances.Count != 2 ||
                batch.Substances.Values.Any(v => v != .5)) return BlendCompatibility.Neutral;
            return (batch.Share("weed") > 0 && batch.Share("meth") > 0) ||
                   (batch.Share("shrooms") > 0 && batch.Share("cocaine") > 0)
                ? BlendCompatibility.Poor : BlendCompatibility.Neutral;
        }

        public static double Multiplier(BlendCompatibility rating) => rating switch
        {
            BlendCompatibility.Poor => .85,
            BlendCompatibility.Good => 1.10,
            BlendCompatibility.Excellent => 1.20,
            BlendCompatibility.Legendary => 1.30,
            _ => 1
        };

        public static BlendRecipe? For(BatchComposition source, string ingredientId, BatchComposition? ingredient)
        {
            if (ingredientId == OpioidCatalog.CuttingAgentId)
                return source.Cuts == int.MaxValue ? null : new BlendRecipe(source.Cut(), true, false);
            if (ingredient == null || source.Matches(ingredient)) return null;
            var mix = source.Blend(ingredient);
            if (mix.Substances.Count is < 2 or > 3) return null;
            // Canonical order matters: the save and join protocol hashes the whole
            // descriptor including dictionary order. The first slot must not change it.
            mix.Substances = mix.Substances.OrderBy(p => p.Key, StringComparer.Ordinal)
                .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
            mix.Primary = Signature(mix)?.Substances[0] ?? mix.Substances.OrderByDescending(p => p.Value).First().Key;
            bool fresh = !source.Substances.Keys.Any(ingredient.Substances.ContainsKey);
            return new BlendRecipe(mix, false, fresh);
        }

        public string[] Properties(IEnumerable<string> existing)
        {
            var combined = existing.Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
            if (Property != null && !combined.Contains(Property, StringComparer.OrdinalIgnoreCase))
            {
                if (combined.Count == 8) combined.RemoveAt(7);
                combined.Add(Property);
            }
            return combined.ToArray();
        }

        public float Price(float first, float second) => IsCut
            ? ProductEconomy.NextCut(first, Composition.Cuts - 1)
            : ProductEconomy.Round(((double)first + second) * .5 * Multiplier(Compatibility));
    }
}
