using System;
using System.Collections.Generic;

namespace Schedule2.Core.Opioids
{
    /// <summary>
    /// Deterministic Tier 4-5 Hot-Batch potency, price multiplier, and quadratic OD risk math.
    /// </summary>
    public static class HotBatchCalculator
    {
        public const float HeroinSafeThreshold = 0.75f;
        public const float HeroinBaseScale = 0.38f;
        public const float HeroinHeatSpike = 0.25f;

        public const float FentanylSafeThreshold = 0.60f;
        public const float FentanylBaseScale = 0.65f;
        public const float FentanylHeatSpike = 0.45f;

        public const float MaxOdProbability = 0.85f;
        public const int DefaultScareDurationHours = 48;

        public const float MinPriceMultiplier = 0.70f;
        public const float PriceMultiplierSpan = 0.75f;

        private static readonly HashSet<string> PotencyPropertyTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "euphoric",
            "focused",
            "toxic",
            "lethal",
            "electrifying",
            "energizing",
            "cyclopean",
            "thoughtprovoking",
            "thought_provoking",
            "explosive",
            "schizophrenic"
        };

        private static readonly HashSet<string> CutSafetyPropertyTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "calming",
            "sedating",
            "refreshing",
            "sneaky",
            "athletic",
            "caloriedense",
            "calorie_dense",
            "slippery"
        };

        private static readonly HashSet<string> VolatilePropertyTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "paranoia",
            "disorienting",
            "seizure",
            "zombifying"
        };

        /// <summary>
        /// Evaluates sale price multiplier, OD probability, police heat spike, and buyer scare duration.
        /// </summary>
        public static HotBatchResult Evaluate(OpioidTier tier, float purityRatio, float cutSafety)
        {
            float clampedPurity = Math.Clamp(purityRatio, 0f, 1f);
            float clampedCutSafety = Math.Clamp(cutSafety, 0f, 1f);
            float priceMultiplier = MinPriceMultiplier + (PriceMultiplierSpan * clampedPurity);

            if (tier != OpioidTier.Heroin && tier != OpioidTier.Fentanyl)
            {
                return new HotBatchResult(
                    priceMultiplier: priceMultiplier,
                    odProbability: 0f,
                    heatSpike: 0f,
                    scareDurationHours: 0,
                    isHighRisk: false);
            }

            float threshold = tier == OpioidTier.Heroin ? HeroinSafeThreshold : FentanylSafeThreshold;
            float baseScale = tier == OpioidTier.Heroin ? HeroinBaseScale : FentanylBaseScale;
            float tierHeatSpike = tier == OpioidTier.Heroin ? HeroinHeatSpike : FentanylHeatSpike;

            if (clampedPurity <= threshold)
            {
                return new HotBatchResult(
                    priceMultiplier: priceMultiplier,
                    odProbability: 0f,
                    heatSpike: 0f,
                    scareDurationHours: 0,
                    isHighRisk: false);
            }

            float excess = (clampedPurity - threshold) / (1f - threshold);
            float rawOd = baseScale * excess * excess * (1f - (0.50f * clampedCutSafety));
            float odProbability = Math.Clamp(rawOd, 0f, MaxOdProbability);

            return new HotBatchResult(
                priceMultiplier: priceMultiplier,
                odProbability: odProbability,
                heatSpike: odProbability > 0f ? tierHeatSpike : 0f,
                scareDurationHours: odProbability > 0f ? DefaultScareDurationHours : 0,
                isHighRisk: odProbability > 0f);
        }

        /// <summary>
        /// Evaluates whether a uniform random roll in [0, 1) triggers an overdose.
        /// </summary>
        public static bool ShouldTriggerOverdose(float odProbability, double roll)
        {
            if (odProbability <= 0f || double.IsNaN(roll))
            {
                return false;
            }

            return roll >= 0.0 && roll < odProbability;
        }

        /// <summary>
        /// Derives deterministic purityRatio and cutSafety from mixed product property IDs/names.
        /// </summary>
        public static void ComputeMixFactors(
            IEnumerable<string>? propertyTokens,
            out float purityRatio,
            out float cutSafety)
        {
            float purity = 0.72f;
            float safety = 0.20f;

            if (propertyTokens != null)
            {
                foreach (string rawToken in propertyTokens)
                {
                    if (string.IsNullOrWhiteSpace(rawToken))
                    {
                        continue;
                    }

                    string normalized = rawToken.Trim().Replace(" ", string.Empty).Replace("-", string.Empty);
                    if (PotencyPropertyTokens.Contains(normalized) || PotencyPropertyTokens.Contains(rawToken.Trim()))
                    {
                        purity += 0.08f;
                    }
                    else if (CutSafetyPropertyTokens.Contains(normalized) || CutSafetyPropertyTokens.Contains(rawToken.Trim()))
                    {
                        purity -= 0.06f;
                        safety += 0.18f;
                    }
                    else if (VolatilePropertyTokens.Contains(normalized) || VolatilePropertyTokens.Contains(rawToken.Trim()))
                    {
                        purity += 0.05f;
                        safety -= 0.10f;
                    }
                }
            }

            purityRatio = Math.Clamp(purity, 0f, 1f);
            cutSafety = Math.Clamp(safety, 0f, 1f);
        }
    }
}
