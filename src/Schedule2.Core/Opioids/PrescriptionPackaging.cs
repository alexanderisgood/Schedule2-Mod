using System;
using System.Collections.Generic;

namespace Schedule2.Core.Opioids
{
    public static class PrescriptionPackaging
    {
        // A packaged stack's quantity is the number of containers. Only a one-unit
        // Baggie preserves the prescription yield without multiplying its contents.
        public static bool TryGive<T>(OpioidTier tier, int units,
            IEnumerable<(T Package, string Id, int Capacity)> validPackaging,
            Func<int, T?, bool> give) where T : class
        {
            if (units <= 0 || !OpioidEconomyRules.IsClinicScammable(tier)) return false;
            if (tier != OpioidTier.Codeine) return give(units, null);

            foreach (var (package, id, capacity) in validPackaging)
            {
                if (package != null && capacity == 1 && string.Equals(id, "baggie", StringComparison.OrdinalIgnoreCase))
                    return give(units, package);
            }
            return false;
        }
    }
}
