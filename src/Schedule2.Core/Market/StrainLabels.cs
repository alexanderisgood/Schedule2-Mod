using System;
using System.Collections.Generic;
using System.Linq;

namespace Schedule2.Core.Market
{
    // A batch id identifies the contents. A strain id identifies the listing.
    // Never infer a strain by searching a product name or matching "weed".
    public sealed class StrainLabels
    {
        private readonly Dictionary<string, string> _labels = new(StringComparer.OrdinalIgnoreCase);

        public static bool IsPlainCut(BatchComposition batch) =>
            batch.Primary == "weed" && batch.Cuts > 0 && batch.Substances.Count == 1 &&
            batch.Substances.ContainsKey("weed");

        public bool Register(string batchId, BatchComposition batch, string template, string? origin)
        {
            // v126 used a generic OG Kush template for every second and later cut.
            // An ambiguous old batch cannot be attributed to that strain safely.
            if (!IsPlainCut(batch) || string.IsNullOrWhiteSpace(template) ||
                (origin == null ? batch.Cuts != 1 : !Same(origin, template)) ||
                !BatchTransfer.IsBatchId(batchId) || BatchTransfer.IsBatchId(template)) return false;
            _labels[batchId] = template;
            return true;
        }

        public bool Hidden(string id) => _labels.ContainsKey(id);
        public bool AnyListed(ISet<string> listings)
        {
            foreach (var strain in _labels.Values)
                if (listings.Contains(strain)) return true;
            return false;
        }

        public string Listing(string id) => _labels.TryGetValue(id, out string? strain) ? strain : id;
        public void Reset() => _labels.Clear();

        public double RefusalRisk(IReadOnlyDictionary<string, int> actual, double normal)
        {
            if (!actual.Keys.Any(Hidden)) return normal;
            string strain = Listing(actual.Keys.First());
            return actual.Keys.All(id => Same(strain, Listing(id))) ? normal * .8 : normal;
        }

        public static bool Same(string left, string right) =>
            string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

        // A single order can be filled with clean and cut packages of the same
        // strain. Compare totals after grouping, never quantities of stacks.
        public bool Fills(IReadOnlyDictionary<string, int> order, IReadOnlyDictionary<string, int> actual)
        {
            if (order.Count == 0 || !actual.Keys.Any(Hidden)) return false;
            var counts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in order)
            {
                if (entry.Value <= 0) return false;
                string key = Listing(entry.Key);
                counts.TryGetValue(key, out long n);
                counts[key] = n + entry.Value;
            }
            foreach (var entry in actual)
            {
                string key = Listing(entry.Key);
                if (entry.Value <= 0 || !counts.TryGetValue(key, out long n) || n < entry.Value) return false;
                counts[key] = n - entry.Value;
            }
            return counts.Values.All(n => n == 0);
        }

        public static int OutputGrade(int grade, bool plainWeed, int cuts) =>
            plainWeed && cuts == 1 && grade == 2 ? grade : Math.Max(0, grade - 1);
    }
}
