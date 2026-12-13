using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Effects;
using Schedule2.Core.Market;

namespace Schedule2.Core.Lab
{
    public static class MixedPress
    {
        // Convert only the loose share. A pressed tablet can never be fed back
        // as raw MDMA, even when the input already included some Ecstasy.
        public static BatchComposition? Convert(BatchComposition? source)
        {
            if (source == null || source.Share(ProductEffect.Mdma) <= 0 ||
                source.Substances.Values.Any(v => !double.IsFinite(v) || v < 0) ||
                source.Substances.Values.Sum() > 1.000001) return null;
            var parts = new Dictionary<string, double>(source.Substances, StringComparer.Ordinal);
            parts[ProductEffect.Ecstasy] = source.Share(ProductEffect.Ecstasy) + source.Share(ProductEffect.Mdma);
            parts.Remove(ProductEffect.Mdma);
            return new BatchComposition
            {
                Primary = ProductEffect.Ecstasy, Cuts = source.Cuts,
                Substances = parts.OrderBy(part => part.Key, StringComparer.Ordinal)
                    .ToDictionary(part => part.Key, part => part.Value, StringComparer.Ordinal)
            };
        }

        public static float TabletValue(BatchComposition source, BatchComposition result, float price)
        {
            var raw = ProductEconomy.For(ProductEffect.Mdma)!.Value;
            var tablet = ProductEconomy.For(ProductEffect.Ecstasy)!.Value;
            // Split the value between all four outputs. The usual pressing
            // premium applies only to the loose share, once per batch.
            double share = source.Share(ProductEffect.Mdma) / source.Substances.Values.Sum();
            double bonus = share * (LabRecipe.Ecstasy.Yield * tablet.Base / raw.Base - 1);
            return ProductEconomy.Bound(result, (float)(ProductEconomy.Bound(source, price) *
                (1 + bonus) / LabRecipe.Ecstasy.Yield));
        }
    }
}
