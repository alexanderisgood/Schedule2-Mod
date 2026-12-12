namespace Schedule2.Core.Opioids
{
    /// <summary>
    /// Five-tier opioid progression ladder for Schedule 2.
    /// </summary>
    public enum OpioidTier
    {
        Codeine = 1,
        Percs = 2,
        Morphine = 3,
        Heroin = 4,
        Fentanyl = 5
    }

    /// <summary>
    /// Clinic script acquisition yields for standard (1x) vs bumped/forged (2x) scripts.
    /// </summary>
    public readonly struct ClinicYieldSpec
    {
        public ClinicYieldSpec(int standardYield, int bumpedYield)
        {
            StandardYield = standardYield;
            BumpedYield = bumpedYield;
        }

        public int StandardYield { get; }
        public int BumpedYield { get; }

        public int GetYield(bool bumped) => bumped ? BumpedYield : StandardYield;
    }

    /// <summary>
    /// Immutable domain specification for one opioid product tier.
    /// </summary>
    public sealed class OpioidDefinitionSpec
    {
        public OpioidDefinitionSpec(
            OpioidTier tier,
            string productId,
            string displayName,
            string description,
            string rankName,
            int requiredRankOrdinal,
            int requiredRankTier,
            string region,
            float basePrice,
            float minPrice,
            float maxPrice,
            float baseAddictiveness,
            ClinicYieldSpec clinicYield,
            double cooldownHours,
            int clinicAuditHeatGain,
            bool requiresSecondOpinion,
            int requiredVanceTrust,
            int requiredDealerTrust,
            int requiredCompletedScams,
            string visualAssetName,
            string secondaryAssetName)
        {
            Tier = tier;
            ProductId = productId;
            DisplayName = displayName;
            Description = description;
            RankName = rankName;
            RequiredRankOrdinal = requiredRankOrdinal;
            RequiredRankTier = requiredRankTier;
            RequiredRankIndex = OpioidEconomyRules.GetRankIndex(requiredRankOrdinal, requiredRankTier);
            Region = region;
            BasePrice = basePrice;
            MinPrice = minPrice;
            MaxPrice = maxPrice;
            BaseAddictiveness = baseAddictiveness;
            ClinicYield = clinicYield;
            CooldownHours = cooldownHours;
            ClinicAuditHeatGain = clinicAuditHeatGain;
            RequiresSecondOpinion = requiresSecondOpinion;
            RequiredVanceTrust = requiredVanceTrust;
            RequiredDealerTrust = requiredDealerTrust;
            RequiredCompletedScams = requiredCompletedScams;
            VisualAssetName = visualAssetName;
            SecondaryAssetName = secondaryAssetName;
        }

        public OpioidTier Tier { get; }
        public string ProductId { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public string RankName { get; }
        public int RequiredRankOrdinal { get; }
        public int RequiredRankTier { get; }
        public int RequiredRankIndex { get; }
        public string Region { get; }
        public float BasePrice { get; }
        public float MinPrice { get; }
        public float MaxPrice { get; }
        public float BaseAddictiveness { get; }
        public ClinicYieldSpec ClinicYield { get; }
        public double CooldownHours { get; }
        public int ClinicAuditHeatGain { get; }
        public bool RequiresSecondOpinion { get; }
        public int RequiredVanceTrust { get; }
        public int RequiredDealerTrust { get; }
        public int RequiredCompletedScams { get; }
        public string VisualAssetName { get; }
        public string SecondaryAssetName { get; }

        public bool IsClinicScammable => ClinicYield.StandardYield > 0;
    }

    /// <summary>
    /// Deterministic output of Hot-Batch potency vs. cut safety evaluation.
    /// </summary>
    public readonly struct HotBatchResult
    {
        public HotBatchResult(
            float priceMultiplier,
            float odProbability,
            float heatSpike,
            int scareDurationHours,
            bool isHighRisk)
        {
            PriceMultiplier = priceMultiplier;
            OdProbability = odProbability;
            HeatSpike = heatSpike;
            ScareDurationHours = scareDurationHours;
            IsHighRisk = isHighRisk;
        }

        public float PriceMultiplier { get; }
        public float OdProbability { get; }
        public float HeatSpike { get; }
        public int ScareDurationHours { get; }
        public bool IsHighRisk { get; }
    }
}
