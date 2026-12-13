using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Market;

namespace Schedule2.Core.Products
{
    // The game's mixer map is shared by products that must never share an
    // output. Use IDs, not a localised display name or the presentation donor.
    public static class MixIdentity
    {
        private const string Owner = "schedule2:";
        private const string Generated = Owner + "mix/";
        public static bool Custom(string? id) => id?.StartsWith(Owner, StringComparison.OrdinalIgnoreCase) == true;

        public static bool CanReuse(string? source, string? result)
        {
            if (string.IsNullOrEmpty(result)) return false;
            if (string.Equals(source, result, StringComparison.OrdinalIgnoreCase)) return true;
            if (source == null || !Custom(source)) return !Custom(result);
            if (!result.StartsWith(Generated, StringComparison.OrdinalIgnoreCase)) return false;

            // S1API stores either the source path or its digest in long chains.
            int slash = result.LastIndexOf('/');
            if (slash <= Generated.Length || slash == result.Length - 1) return false;
            string parent = result.Substring(Generated.Length, slash - Generated.Length);
            return parent.Equals(source.Substring(Owner.Length), StringComparison.OrdinalIgnoreCase) ||
                parent.Length == 64 && parent.Equals(BatchTransfer.Digest(source.ToLowerInvariant()), StringComparison.OrdinalIgnoreCase);
        }

        // Property order can differ between discovery and a restored save.
        public static bool SameEffects(IReadOnlyCollection<string> expected, IReadOnlyCollection<string> actual) =>
            expected.Count == actual.Count && !expected.Any(string.IsNullOrEmpty) &&
            expected.OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                .SequenceEqual(actual.OrderBy(id => id, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
    }
}
