using System;
using Schedule2.Core.Market;

namespace Schedule2.Core.Opioids
{
    /// <summary>
    /// Pure-C# dual-balance economy rules, progression gates, clinic yields, cooldowns,
    /// prescription audit heat, supplier ceilings, and repeat-buyer tolerance multipliers.
    /// </summary>
    public static class OpioidEconomyRules
    {
        // Shared Percs and Morphine scripts. Codeine has a separate daily bottle limit per patient.
        public const int MaxClinicScriptsPerDay = 2;
        public const int AuditHeatMax = 100;
        public const int AuditHeatThreshold = 60;
        public const int AuditHeatDailyDecay = 15;
        public const int HighAuditSuspicionPenalty = 20;

        public const float MinOpioidAddictiveness = 0.60f;
        public const float MissedDeliveryRelationshipPenalty = -0.35f;
        public const float MinSupplierOrderLimit = 300f;
        public const float MaxSupplierOrderLimit = 2500f;
        public const int FillerPrice = 8;
        public const int CutYield = 2;

        public static int ClinicFee(OpioidTier tier) => tier switch
        {
            OpioidTier.Codeine => 45,
            OpioidTier.Percs => 100,
            OpioidTier.Morphine => 95,
            _ => 0
        };

        public static double Purity(int cuts) => Math.Pow(0.5, Math.Max(0, cuts));

        public static double CutSideEffectChance(int cuts) => .50 * (1 - Purity(cuts));

        public static string PurityLabel(int cuts)
        {
            double percent = 100 * Purity(cuts);
            return percent >= .01 ? $"{percent:0.##}%" : "<0.01%";
        }

        public static float CutMarketValue(OpioidTier tier, int cuts = 1) =>
            ProductEconomy.CutValue(OpioidCatalog.GetSpec(tier).BasePrice, cuts);

        public static double CutDetectionChance(int cuts) => cuts switch
        {
            <= 0 => 0,
            1 => .20,
            2 => .55,
            // After the third cut, each doubling leaves a third of the previous chance of passing.
            _ => 1 - .15 * Math.Pow(1.0 / 3, cuts - 3)
        };

        // Matches the game's quality ordinals. Its five grades cannot distinguish very dilute batches.
        public static int CutQuality(int cuts) => Math.Max(0, 2 - cuts);

        /// <summary>
        /// Computes the linear rank index matching S1API.Leveling.FullRank.GetRankIndex()
        /// without referencing S1API in Schedule2.Core.
        /// </summary>
        public static int GetRankIndex(int rankOrdinal, int tier)
        {
            int clampedOrdinal = Math.Max(0, rankOrdinal);
            int clampedTier = Math.Max(1, tier);
            return (clampedOrdinal * 5) + (clampedTier - 1);
        }

        /// <summary>
        /// Evaluates dual-balance progression gates combining Hyland Point rank, Dr. Vance trust,
        /// dealer network trust, Second Opinion quest completion, and clinic scam experience.
        /// </summary>
        public static bool CanAccessTier(
            OpioidTier tier,
            int currentRankIndex,
            int vanceTrust,
            int dealerTrust,
            bool secondOpinionCompleted,
            int completedScams)
        {
            OpioidDefinitionSpec spec = OpioidCatalog.GetSpec(tier);

            if (currentRankIndex < spec.RequiredRankIndex)
            {
                return false;
            }

            if (vanceTrust < spec.RequiredVanceTrust)
            {
                return false;
            }

            if (dealerTrust < spec.RequiredDealerTrust)
            {
                return false;
            }

            if (spec.RequiresSecondOpinion && !secondOpinionCompleted)
            {
                return false;
            }

            if (completedScams < spec.RequiredCompletedScams)
            {
                return false;
            }

            return true;
        }

        public static bool IsClinicScammable(OpioidTier tier)
        {
            return OpioidCatalog.GetSpec(tier).IsClinicScammable;
        }

        public static double GetTierCooldownHours(OpioidTier tier)
        {
            return OpioidCatalog.GetSpec(tier).CooldownHours;
        }

        public static int GetClinicAuditHeatGain(OpioidTier tier)
        {
            return OpioidCatalog.GetSpec(tier).ClinicAuditHeatGain;
        }

        public static int GetClinicYield(OpioidTier tier, bool bumped)
        {
            return OpioidCatalog.GetSpec(tier).ClinicYield.GetYield(bumped);
        }

        /// <summary>
        /// Computes Act II wholesale supplier order ceiling ($300 base up to $2,500 max),
        /// scaling monotonically with Dr. Vance trust and Hyland Point rank.
        /// </summary>
        public static float ComputeSupplierOrderLimit(int vanceTrust, int currentRankIndex)
        {
            float trustFactor = Math.Clamp(vanceTrust, 0, 100) / 100f;
            float rankFactor = Math.Clamp(currentRankIndex, 0, 35) / 35f;
            float combined = (0.65f * trustFactor) + (0.35f * rankFactor);
            float limit = MinSupplierOrderLimit + ((MaxSupplierOrderLimit - MinSupplierOrderLimit) * combined);
            return Math.Clamp(limit, MinSupplierOrderLimit, MaxSupplierOrderLimit);
        }

        /// <summary>
        /// Computes restock frequency multiplier for hooked opioid customers.
        /// Higher addictiveness drives faster repeat orders.
        /// </summary>
        public static float ComputeRepeatRestockMultiplier(float addictiveness)
        {
            float clamped = Math.Clamp(addictiveness, 0f, 1f);
            return 1.0f + (0.85f * clamped * clamped);
        }

        /// <summary>
        /// Applies daily decay to Prescription Audit Heat and clamps to [0, 100].
        /// </summary>
        public static int DecayAuditHeat(int currentAuditHeat, int daysElapsed)
        {
            if (daysElapsed <= 0)
            {
                return Math.Clamp(currentAuditHeat, 0, AuditHeatMax);
            }

            int decayed = currentAuditHeat - (AuditHeatDailyDecay * daysElapsed);
            return Math.Clamp(decayed, 0, AuditHeatMax);
        }
    }
}
