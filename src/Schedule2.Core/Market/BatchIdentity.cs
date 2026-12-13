using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Effects;
using Schedule2.Core.Lab;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Market
{
    // S1API hashes the native template, the description and the original provider
    // JSON independently. No choice here can depend on which save loaded first.
    public static class BatchIdentity
    {
        // The source ID can name a player-created mix. That item arrives after
        // validation. Keep it in the recipe for strain sales and package art.
        public static string Template(string primary) => primary switch
        {
            "weed" => "ogkush",
            "cocaine" => "cocaine",
            _ => "meth"
        };

        public static string Name(string substance) => substance switch
        {
            "weed" => "Weed", "meth" => "Meth", "cocaine" => "Cocaine", "shrooms" => "Shrooms",
            ProductEffect.Mdma => LabRecipe.Ecstasy.InputName,
            ProductEffect.Ecstasy => LabRecipe.Ecstasy.Name,
            ProductEffect.Lsd => LabRecipe.Lsd.Name,
            ProductEffect.TwoCb => LabRecipe.TwoCb.Name,
            _ => OpioidCatalog.TryGetBatch(substance, out var spec, out _) ? spec.DisplayName : substance
        };

        public static string Describe(BatchComposition composition) => string.Join("  ·  ",
            composition.Substances.OrderByDescending(part => part.Value).ThenBy(part => part.Key, StringComparer.Ordinal)
                .Select(part => FormattableString.Invariant($"{Name(part.Key)} {part.Value:0.##%}")));

        // S1API gives ordinary follow-up mixes a generated descriptor without
        // provider data. Match its source segment to a verified recipe, following
        // both readable and length-bounded (SHA-256) IDs in any delivery order.
        public static IEnumerable<(string Id, BatchComposition Composition)> Descendants(
            IEnumerable<KeyValuePair<string, BatchComposition>> recipes, IEnumerable<string> generated)
        {
            const string owner = "schedule2:", prefix = owner + "mix/";
            var children = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (string id in generated)
            {
                if (id.Length > 256 || !id.StartsWith(prefix, StringComparison.Ordinal)) continue;
                int slash = id.Length - 65;
                if (slash <= prefix.Length || id[slash] != '/' ||
                    id.Substring(slash + 1).Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))) continue;
                string key = id.Substring(prefix.Length, slash - prefix.Length);
                if (!children.TryGetValue(key, out var ids)) children[key] = ids = new HashSet<string>();
                ids.Add(id);
            }
            if (children.Count == 0) yield break;
            // Snapshot the roots before the caller adds the restored children.
            var work = new Queue<KeyValuePair<string, BatchComposition>>(recipes.Where(r => BatchTransfer.IsBatchId(r.Key)));
            while (work.Count > 0 && children.Count > 0)
            {
                var parent = work.Dequeue();
                foreach (string key in new[] { parent.Key.Substring(owner.Length), BatchTransfer.Digest(parent.Key) })
                {
                    if (!children.Remove(key, out var ids)) continue;
                    foreach (string id in ids)
                    {
                        work.Enqueue(new KeyValuePair<string, BatchComposition>(id, parent.Value));
                        yield return (id, parent.Value);
                    }
                }
            }
        }
    }
}
