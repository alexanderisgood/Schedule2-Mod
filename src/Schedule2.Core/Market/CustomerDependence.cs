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

        public double Level(string substance) => Substances.TryGetValue(substance, out var entry) ? entry.Level : 0;

        public void RecordCaught() => LastPurchase = "Refused an unexpected batch";

        public double Suitability(BatchComposition batch)
        {
            if (!Substances.TryGetValue(batch.Primary, out var entry)) return 0;
            return entry.Level * (1 - .65 * Math.Abs(entry.UsualStrength - batch.Share(batch.Primary)));
        }

        public void RecordPurchase(BatchComposition declared, BatchComposition actual, int day, string seller,
            Func<string, double> habitStrength)
        {
            if (Seller == seller) SellerStreak++;
            else
            {
                Seller = seller;
                SellerStreak = 1;
            }

            bool mismatch = !declared.Matches(actual);
            string primary = declared.Primary;
            bool tooWeak = Substances.TryGetValue(primary, out var usual) &&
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
