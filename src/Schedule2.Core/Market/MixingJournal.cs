using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Lab;

namespace Schedule2.Core.Market
{
    // A definition can exist before the station starts. Only the save's
    // discovered products, matched to their actual composition, unlock entries.
    public sealed class MixingJournal
    {
        public sealed class Entry
        {
            public string Id { get; }
            public string Name { get; }
            public BatchComposition Composition { get; }
            public string? Signature { get; }
            public BlendCompatibility Compatibility => BlendRecipe.CompatibilityFor(Composition);
            public float Price { get; }
            public float? InputValue { get; }
            public int Yield { get; }
            public float? ProfitPerBatch => Yield * Price - InputValue;

            internal Entry(string id, string name, BatchComposition composition, float price, float? inputs, bool fromPress)
            {
                Yield = fromPress ? LabRecipe.Ecstasy.Yield : BlendRecipe.OutputPerPair;
                Id = id;
                Name = name;
                Composition = composition;
                Signature = BlendRecipe.SpecialName(composition);
                Price = ProductEconomy.Round(price);
                if (inputs is float value && float.IsFinite(value) && value > 0)
                    InputValue = ProductEconomy.Round(value);
            }
        }

        public IReadOnlyList<Entry> Blends { get; }
        public IReadOnlyList<Entry?> Signatures { get; }
        public int Found => Signatures.Count(entry => entry != null);

        public MixingJournal(IEnumerable<(string Id, string Name, float Price)> discovered,
            IReadOnlyDictionary<string, BatchComposition> compositions, Func<string, float?> inputValue,
            Func<string, bool>? fromPress = null)
        {
            var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
            foreach (var (id, name, price) in discovered)
            {
                if (!compositions.TryGetValue(id, out var batch) || batch?.Substances is not { Count: > 1 } ||
                    entries.ContainsKey(id)) continue;
                entries[id] = new Entry(id, name, batch, price, inputValue(id), fromPress?.Invoke(id) == true);
            }
            Blends = entries.Values.OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.Id, StringComparer.Ordinal).ToArray();

            // Opposite mixing orders, strains and old names can all describe
            // the same signature. Keep each variant in the full product list.
            Signatures = BlendRecipe.Signatures.Select(signature => Blends
                .Where(entry => entry.Signature == signature.Name)
                .OrderByDescending(entry => entry.InputValue.HasValue)
                .ThenByDescending(entry => entry.Name == entry.Signature)
                .FirstOrDefault()).ToArray();
        }
    }
}
