using System;
using System.Collections.Generic;
using System.Linq;

namespace Schedule2.Core.Market
{
    public enum CustomerPreference { Pure, Hybrid }

    public static class CustomerTaste
    {
        public static CustomerPreference For(string customerId)
        {
            // NPC IDs survive save/load. String.GetHashCode varies between runtimes.
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in customerId) hash = (hash ^ c) * 16777619;
                return ((hash ^ (hash >> 16)) & 1) == 0 ? CustomerPreference.Pure : CustomerPreference.Hybrid;
            }
        }

        internal static bool Matches(string customerId, BatchComposition batch) =>
            batch.Cuts == 0 && (batch.Substances.Count > 1) == (For(customerId) == CustomerPreference.Hybrid);

        // One review per handover. A weak item takes precedence over a named
        // blend, then use volume and a stable tie-breaker independent of slot order.
        public static (string ProductId, BatchComposition Batch)? ReviewProduct(
            IReadOnlyDictionary<string, int> units, Func<string, BatchComposition?> composition)
        {
            var choice = units.Where(line => line.Value > 0)
                .Select(line => (line.Key, line.Value, Batch: composition(line.Key)))
                .Where(line => line.Batch != null)
                .OrderByDescending(line => line.Batch!.Cuts)
                .ThenByDescending(line => BlendRecipe.SpecialName(line.Batch!) != null)
                .ThenByDescending(line => line.Value)
                .ThenBy(line => line.Key, StringComparer.Ordinal)
                .FirstOrDefault();
            return choice.Batch == null ? null : (choice.Key, choice.Batch);
        }

        public static double Preference(string customerId, string productId, BatchComposition batch,
            CustomerDependence? history, string? customerName = null)
        {
            double score = history?.Suitability(batch) ?? 0;
            if (batch.Cuts != 0) return score - .08 * Math.Min(3, batch.Cuts);
            if (HippieVisitors.Loves(productId) && HippieVisitors.Includes(customerId, customerName)) score += 1;
            else if (Matches(customerId, batch)) score += .24;
            if (batch.Substances.Count > 1)
                score += BlendRecipe.CompatibilityFor(batch) switch
                {
                    BlendCompatibility.Poor => -.18,
                    BlendCompatibility.Good => .04,
                    BlendCompatibility.Excellent => .08,
                    BlendCompatibility.Legendary => .12,
                    _ => 0
                };
            if (history?.FavouriteProductId == productId) score += .45;
            else if (history?.RecentProductId == productId) score += .12;
            return score;
        }
    }
}
