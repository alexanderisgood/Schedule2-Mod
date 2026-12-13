using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Items;
using S1API.Products;
using Schedule2.Core.Market;
using Schedule2.Market;

namespace Schedule2.Products
{
    internal static class ProductRecipes
    {
        // A recipe is a route to a definition. Keep it out of the definition's
        // hashed JSON so old stacks, reversed inputs and late joins still agree.
        private static readonly Dictionary<string, MixStep> Observed = new(StringComparer.Ordinal);
        private static readonly Dictionary<string, string[]> Received = new(StringComparer.Ordinal);
        private static string? _pending;
        private static string[][]? _parts;
        internal static int Revision { get; private set; }

        private static Dictionary<string, MixStep> Book =>
            GameBridge.IsHost && MarketSaveData.Recipes is { } saved ? saved : Observed;

        internal static void Record(string output, string source, string ingredient, int yield = 1, bool press = false)
        {
            if (MixHistory.Record(Book, output, new MixStep
                { Source = source, Ingredient = ingredient, Yield = yield, Press = press }))
            {
                Received.Remove(output);
                Revision++;
            }
        }

        internal static IReadOnlyList<string> Lines(string id)
        {
            if (!GameBridge.IsHost && id.Length is > 0 and <= 256)
            {
                if (Received.TryGetValue(id, out var lines)) return lines;
                _pending = id;
                _parts = null;
                BatchCatalog.RequestRecipe(id);
            }
            return LocalLines(id);
        }

        private static MixStep? Find(string id)
        {
            if (Book.TryGetValue(id, out var step) && step?.Valid(id) == true) return step;
            if (id.StartsWith(PillBatches.Prefix, StringComparison.Ordinal)) return MixHistory.PacketStep(Book, id);
            // Never infer historical order from the list of final effects.
            if (!BatchTransfer.IsBatchId(id) && NativeMixRecipes.TryInputs(id, out var source, out var ingredient))
            {
                Record(id, source, ingredient);
                return new MixStep { Source = source, Ingredient = ingredient };
            }
            return step;
        }

        private static string Label(string id)
        {
            string label = ItemManager.GetDefinition(id)?.Name ?? BatchIdentity.Name(id);
            return new string(label.Where(c => !char.IsControl(c)).Take(56).ToArray());
        }

        internal static string[] LocalLines(string id)
        {
            var lines = MixHistory.Describe(id, Find, Label,
                input => ItemManager.GetDefinition(input) is ProductDefinition ||
                         MarketSaveData.Compositions?.ContainsKey(input) == true,
                input => BatchTransfer.IsBatchId(input) || input.StartsWith(PillBatches.Prefix, StringComparison.Ordinal) ||
                         input.StartsWith("schedule2:mix/", StringComparison.Ordinal))
                .ToList();
            if (BatchProducts.Composition(id) is { } composition)
                lines.Add("Contents · " + BatchProducts.Describe(composition));
            return lines.ToArray();
        }

        internal const int RowsPerPage = 6;
        internal static void Receive(string id, int part, int count, string[] lines)
        {
            if (GameBridge.IsHost || id != _pending || count < 1 ||
                count > MixHistory.MaxLines / RowsPerPage + 1 || part < 0 || part >= count ||
                lines is not { Length: > 0 and <= RowsPerPage } ||
                lines.Any(line => line == null || line.Length > 240)) return;
            _parts ??= new string[count][];
            if (_parts.Length != count) return;
            _parts[part] = lines;
            if (_parts.Any(page => page == null)) return;
            Received[id] = _parts.SelectMany(page => page).ToArray();
            _pending = null;
            _parts = null;
            Revision++;
        }

        internal static void Reset()
        {
            Received.Clear();
            Observed.Clear();
            _parts = null;
            _pending = null;
            Revision++;
        }
    }
}
