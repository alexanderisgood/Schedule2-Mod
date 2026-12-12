using System;
using System.Collections.Generic;
using System.Linq;

namespace Schedule2.Core.Market
{
    public sealed class BatchComposition
    {
        public string Primary { get; set; } = "";
        public Dictionary<string, double> Substances { get; set; } = new(StringComparer.Ordinal);
        public int Cuts { get; set; }

        public static BatchComposition Single(string substance, int cuts = 0) => new()
        {
            Primary = substance,
            Substances = new Dictionary<string, double>(StringComparer.Ordinal) { [substance] = Math.Pow(.5, cuts) },
            Cuts = cuts
        };

        public double Share(string substance) => Substances.TryGetValue(substance, out var share) ? share : 0;

        public BatchComposition Cut() => new()
        {
            Primary = Primary,
            Substances = Substances.ToDictionary(part => part.Key, part => .5 * part.Value, StringComparer.Ordinal),
            Cuts = Cuts + 1
        };

        public BatchComposition Blend(BatchComposition other)
        {
            var result = Cut();
            result.Cuts = Math.Max(Cuts, other.Cuts);
            foreach (var part in other.Substances)
                result.Substances[part.Key] = result.Share(part.Key) + .5 * part.Value;
            return result;
        }

        public bool Matches(BatchComposition other) => Difference(other) < .000001;

        public double Difference(BatchComposition other) => Substances.Keys.Union(other.Substances.Keys)
            .Sum(id => Math.Abs(Share(id) - other.Share(id)));

        public double SurpriseChance(BatchComposition actual, CustomerDependence baseline)
        {
            double difference = Difference(actual);
            if (difference < .000001) return 0;
            double unexpected = actual.Substances.Where(part => Share(part.Key) == 0 && baseline.Level(part.Key) < .1)
                .Sum(part => part.Value);
            return Math.Clamp(difference * (.33 + .33 * baseline.Level(Primary)) + unexpected * .34, .02, .95);
        }
    }
}
