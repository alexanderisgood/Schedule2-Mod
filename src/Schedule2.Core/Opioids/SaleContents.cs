using System;
using System.Collections.Generic;

namespace Schedule2.Core.Opioids
{
    // Multiple stacks and packages form one handoff. Its most diluted product determines
    // the risk, so splitting one batch across several slots cannot change the odds.
    public sealed class SaleContents
    {
        private readonly Dictionary<string, int> _units = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, (OpioidTier Tier, int Cuts)> _batches =
            new Dictionary<string, (OpioidTier, int)>(StringComparer.OrdinalIgnoreCase);
        private double _referenceTotal;

        public IReadOnlyDictionary<string, int> Units => _units;
        public int Cuts { get; private set; }

        // A full region is 1.0. The reward is per paid handoff, even when
        // that handoff contains multiple stacks or several different products.
        public float InfluenceChange(float current, float payment) =>
            _units.Count != 0 && payment > 0 && float.IsFinite(payment) && current is > 0 and <= 1
                ? -Math.Min(.01f, current) : 0f;

        public void Add(string id, int quantity, string? generatedOpioidName = null, float otherMarketValue = 0,
            int compositionCuts = 0)
        {
            if (string.IsNullOrWhiteSpace(id) || quantity <= 0) return;
            _units.TryGetValue(id, out int previous);
            _units[id] = checked(previous + quantity);
            Cuts = Math.Max(Cuts, compositionCuts);
            if (OpioidCatalog.TryGetProduct(id, generatedOpioidName, out var spec, out int cuts))
            {
                _batches[id] = (spec.Tier, cuts);
                Cuts = Math.Max(Cuts, cuts);
                _referenceTotal += (double)spec.BasePrice * quantity;
            }
            else
                _referenceTotal += otherMarketValue > 0 ? (double)otherMarketValue * quantity : double.NaN;
        }

        // Only a shortfall of clean units replaced by the same number of cut units
        // of that tier is a substitution. Unrelated mistakes stay with the game.
        public bool SubstitutesForClean(SaleContents order)
        {
            if (Cuts == 0) return false;
            var missing = new Dictionary<OpioidTier, int>();
            foreach (var line in order._units)
            {
                _units.TryGetValue(line.Key, out int delivered);
                if (delivered >= line.Value) continue;
                if (!order._batches.TryGetValue(line.Key, out var batch) || batch.Cuts != 0) return false;
                missing.TryGetValue(batch.Tier, out int count);
                missing[batch.Tier] = checked(count + (line.Value - delivered));
            }
            if (missing.Count == 0) return false;
            foreach (var line in _units)
            {
                order._units.TryGetValue(line.Key, out int promised);
                int extra = line.Value - promised;
                if (extra <= 0) continue;
                if (!_batches.TryGetValue(line.Key, out var batch) || batch.Cuts == 0 ||
                    !missing.TryGetValue(batch.Tier, out int count) || count < extra) return false;
                if (count == extra) missing.Remove(batch.Tier);
                else missing[batch.Tier] = count - extra;
            }
            return missing.Count == 0;
        }

        // A bundle has a single negotiated total. Comparing with its quantity-weighted
        // clean value makes package size irrelevant. Unknown prices give no discount.
        public double RefusalChance(double payment, int standards)
        {
            double risk = OpioidEconomyRules.CutDetectionChance(Cuts);
            if (!(payment > 0 && payment < _referenceTotal) || double.IsInfinity(_referenceTotal)) return risk;
            double discount = Math.Min(.5, 1 - payment / _referenceTotal);
            // Lower-standard buyers value savings more. Even they retain some risk.
            double sensitivity = 1.5 - .25 * Math.Clamp(standards, 0, 4);
            return risk * (1 - discount * sensitivity);
        }

        public bool Detected(Func<double> roll) =>
            Cuts > 0 && roll() < OpioidEconomyRules.CutDetectionChance(Cuts);

        public bool CausesReaction(Func<double> roll) =>
            Cuts > 0 && roll() < OpioidEconomyRules.CutSideEffectChance(Cuts);
    }
}
