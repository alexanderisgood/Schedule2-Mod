using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Effects;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Market
{
    // A unit of each product makes one new unit. Only the actual cutting
    // agent is a diluent. Expensive input stacks never change this ratio.
    public sealed class BlendRecipe
    {
        public BatchComposition Composition { get; }
        public bool IsCut { get; }
        public int Yield => IsCut ? 2 : 1;
        public string? Name { get; }
        public string? Property { get; }

        private BlendRecipe(BatchComposition composition, bool cut)
        {
            Composition = composition;
            IsCut = cut;
            // Do not grant the bonus to trace amounts or repeated cuts.
            if (cut || composition.Cuts != 0 || composition.Substances.Count != 2 ||
                composition.Substances.Values.Any(share => share != .5)) return;
            bool Pair(string a, string b) => composition.Share(a) == .5 && composition.Share(b) == .5;
            if (Pair("weed", ProductEffect.Mdma)) (Name, Property) = ("Sweet Leaf", "euphoric");
            else if (Pair("weed", ProductEffect.Ecstasy)) (Name, Property) = ("Disco Bud", "energizing");
            else if (Pair("weed", ProductEffect.Lsd)) (Name, Property) = ("Moon Garden", "thoughtprovoking");
            else if (Pair("weed", ProductEffect.TwoCb)) (Name, Property) = ("Neon Haze", "glowie");
            else if (Pair("shrooms", ProductEffect.Mdma)) (Name, Property) = ("Fairy Ring", "brighteyed");
            else if (Pair(ProductEffect.Lsd, ProductEffect.TwoCb)) (Name, Property) = ("Kaleidoscope", "electrifying");
            else if (Pair(ProductEffect.Mdma, ProductEffect.Ecstasy)) (Name, Property) = ("Heartbeat", "refreshing");
        }

        public static BlendRecipe? For(BatchComposition source, string ingredientId, BatchComposition? ingredient)
        {
            if (ingredientId == OpioidCatalog.CuttingAgentId) return new BlendRecipe(source.Cut(), true);
            if (ingredient == null) return null;
            return new BlendRecipe(source.Blend(ingredient), false);
        }

        public string[] Properties(IEnumerable<string> existing)
        {
            var combined = existing.Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
            if (Property != null && combined.Count < 8 && !combined.Contains(Property, StringComparer.OrdinalIgnoreCase))
                combined.Add(Property);
            return combined.ToArray();
        }

        // A named blend gets a premium once. A subsequent blend uses the
        // ordinary average, so re-mixing cannot compound it indefinitely.
        public float Price(float first, float second) => Name == null
            ? (first + second) * .5f
            : (float)Math.Round(Math.Max(first, second) + .35f * Math.Min(first, second));
    }
}
