using System;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Effects
{
    // A guest can observe one use through both the native player call and the
    // profile callback. Pair them once. The next use can be the same product.
    public static class EffectUse
    {
        public static bool TryPair(string? activeId, ref bool? firstWasFallback, string id, bool guestFallback)
        {
            if (!firstWasFallback.HasValue || firstWasFallback.Value == guestFallback ||
                !string.Equals(activeId, id, StringComparison.OrdinalIgnoreCase)) return false;
            firstWasFallback = null;
            return true;
        }

        // A known product needs no native wrapper. Opaque IDs need the actual
        // recipe, including the proportions of any custom ingredients.
        public static BatchComposition? GuestRecipe(string id, Func<string, BatchComposition?> lookup)
        {
            if (OpioidCatalog.TryGetBatch(id, out var spec, out int cuts))
                return BatchComposition.Single(spec.ProductId, cuts);
            return ProductEffect.Find(id) is { } lab ? BatchComposition.Single(lab.Id) : lookup(id);
        }
    }
}
