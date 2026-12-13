using System;
using System.Collections.Generic;

namespace Schedule2.Core.Market
{
    public sealed class SubstanceDependence
    {
        public double Level { get; set; }
        public double UsualStrength { get; set; }
        public int LastDay { get; set; } = -1;
        public double GainedToday { get; set; }
        public double Change { get; set; }
    }

    public sealed class CustomerDependence
    {
        public Dictionary<string, SubstanceDependence> Substances { get; set; } = new(StringComparer.Ordinal);
        public string LastPurchase { get; set; } = "";
        public string Seller { get; set; } = "";
        public int SellerStreak { get; set; }
        public int LastRivalDay { get; set; } = -1;
        public int Satisfaction { get; set; } = 50;
        public int WeakStreak { get; set; }
        public string FavouriteProductId { get; set; } = "";
        public string FavouriteName { get; set; } = "";
        public string RecentProductId { get; set; } = "";
        public int RepeatPurchases { get; set; }

        public double Level(string substance) => Substances.TryGetValue(substance, out var entry) ? entry.Level : 0;

        public void RecordCaught() => LastPurchase = "Refused an unexpected batch";

        public double Suitability(BatchComposition batch)
        {
            if (!Substances.TryGetValue(batch.Primary, out var entry)) return 0;
            return entry.Level * (1 - .65 * Math.Abs(entry.UsualStrength - batch.Share(batch.Primary)));
        }

        // Called once per paid handover. Substance history below is per product,
        // so a bundle of different products must not count as several visits.
        internal PurchaseOpinion Review(string customerId, string productId, string name, BatchComposition batch,
            bool clean, bool reaction, bool lovesProduct)
        {
            bool weak = batch.Cuts > 0;
            WeakStreak = weak ? Math.Min(4, WeakStreak + 1) : 0;
            bool poor = batch.Substances.Count > 1 && BlendRecipe.CompatibilityFor(batch) == BlendCompatibility.Poor;
            if (weak || !clean || reaction || poor)
            {
                RecentProductId = "";
                RepeatPurchases = 0;
                Satisfaction = Math.Max(0, Satisfaction - (reaction ? 24 : weak ? 6 * WeakStreak : 8));
                if (WeakStreak >= 2 && FavouriteProductId == productId)
                    FavouriteProductId = FavouriteName = "";
                LastPurchase = reaction ? "Last batch caused a reaction" :
                    WeakStreak > 1 ? "Weak again. Buying less for now" :
                    weak ? "Last batch felt weak" : !clean ? "Last batch felt different" : "Didn't like that blend";
                return weak ? PurchaseOpinion.Weak : !clean ? PurchaseOpinion.Different : PurchaseOpinion.PoorBlend;
            }

            bool match = lovesProduct || CustomerTaste.Matches(customerId, batch);
            Satisfaction = Math.Min(100, Satisfaction + (lovesProduct ? 15 : match ? 10 : 6));
            RepeatPurchases = RecentProductId == productId ? Math.Min(3, RepeatPurchases + 1) : 1;
            RecentProductId = productId;
            if (RepeatPurchases >= (match ? 2 : 3) && FavouriteProductId != productId)
            {
                FavouriteProductId = productId;
                FavouriteName = name;
                LastPurchase = "Found a new favourite";
                return PurchaseOpinion.NewFavourite;
            }
            // The existing handover card carries this short line to guests too.
            string taste = lovesProduct ? "Loves LSD and Ecstasy" : CustomerTaste.For(customerId) == CustomerPreference.Hybrid
                ? "Likes hybrids" : "Prefers pure batches";
            LastPurchase = FavouriteProductId == productId ? "Bought a favourite again" :
                $"{Satisfaction}% satisfied · {taste}";
            return PurchaseOpinion.Satisfied;
        }

        public void RecordPurchase(BatchComposition declared, BatchComposition actual, int day, string seller,
            Func<string, double> habitStrength, bool newVisit = true)
        {
            if (newVisit)
            {
                SellerStreak = Seller == seller ? SellerStreak + 1 : 1;
                Seller = seller;
            }

            bool mismatch = !declared.Matches(actual);
            string primary = declared.Primary;
            // The other half of an accurately advertised hybrid isn't a shortfall.
            bool tooWeak = (actual.Cuts > 0 || mismatch) && Substances.TryGetValue(primary, out var usual) &&
                actual.Share(primary) < usual.UsualStrength * .70;
            LastPurchase = tooWeak || mismatch && actual.Share(primary) < declared.Share(primary)
                ? "Last batch felt weak" : mismatch ? "Last batch felt different" : "Last batch met expectations";
            foreach (var part in declared.Substances)
            {
                if (!Substances.TryGetValue(part.Key, out var entry))
                {
                    entry = new SubstanceDependence { UsualStrength = part.Value };
                    Substances[part.Key] = entry;
                }
                if (day != entry.LastDay)
                {
                    entry.LastDay = day;
                    entry.GainedToday = 0;
                }
                double before = entry.Level;
                if (mismatch || part.Key == primary && tooWeak)
                {
                    double shortfall = Math.Max(part.Value, entry.UsualStrength) - actual.Share(part.Key);
                    entry.Level = Math.Max(0, before - .06 * Math.Max(0, shortfall));
                }
                else
                {
                    double gain = .12 * Math.Clamp(habitStrength(part.Key), .1, 1) * part.Value * (1 - before);
                    gain = Math.Min(Math.Max(0, .10 - entry.GainedToday), gain);
                    entry.Level = Math.Min(1, before + gain);
                    entry.GainedToday += entry.Level - before;
                    entry.UsualStrength += (actual.Share(part.Key) - entry.UsualStrength) * .12;
                }
                entry.Change = entry.Level - before;
            }
        }
    }
}
