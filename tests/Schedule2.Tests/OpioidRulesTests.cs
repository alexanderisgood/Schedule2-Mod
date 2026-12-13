using Schedule2.Core.Opioids;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public class OpioidRulesTests
{
    [Fact]
    public void AllFiveTiersHaveHighAndIncreasingAddictiveness()
    {
        var tiers = OpioidCatalog.All;
        Assert.Equal(5, tiers.Count);
        Assert.Equal(5, tiers.Select(tier => tier.ProductId).Distinct().Count());
        Assert.All(tiers, tier =>
        {
            Assert.InRange(tier.BaseAddictiveness, OpioidEconomyRules.MinOpioidAddictiveness, 1f);
            Assert.InRange(tier.BasePrice, tier.MinPrice, tier.MaxPrice);
        });
        foreach (var (previous, current) in tiers.Zip(tiers.Skip(1)))
        {
            Assert.True(current.BaseAddictiveness > previous.BaseAddictiveness);
            Assert.True(current.RequiredRankIndex > previous.RequiredRankIndex);
            if (current.Tier != OpioidTier.Percs) Assert.True(current.BasePrice > previous.BasePrice);
        }
    }

    [Theory]
    [InlineData(OpioidTier.Codeine, 5, 0, 0, false, 0)]
    [InlineData(OpioidTier.Percs, 12, 15, 10, false, 1)]
    [InlineData(OpioidTier.Morphine, 16, 35, 25, false, 2)]
    [InlineData(OpioidTier.Heroin, 25, 55, 50, true, 0)]
    [InlineData(OpioidTier.Fentanyl, 35, 80, 75, true, 0)]
    public void EachTierEnforcesEveryProgressionGate(OpioidTier tier, int rank, int doctor, int dealer, bool quest, int scams)
    {
        Assert.True(OpioidEconomyRules.CanAccessTier(tier, rank, doctor, dealer, quest, scams));
        Assert.False(OpioidEconomyRules.CanAccessTier(tier, rank - 1, doctor, dealer, quest, scams));
        if (doctor > 0) Assert.False(OpioidEconomyRules.CanAccessTier(tier, rank, doctor - 1, dealer, quest, scams));
        if (dealer > 0) Assert.False(OpioidEconomyRules.CanAccessTier(tier, rank, doctor, dealer - 1, quest, scams));
        if (quest) Assert.False(OpioidEconomyRules.CanAccessTier(tier, rank, doctor, dealer, false, scams));
        if (scams > 0) Assert.False(OpioidEconomyRules.CanAccessTier(tier, rank, doctor, dealer, quest, scams - 1));
    }

    [Theory]
    [InlineData(OpioidTier.Codeine, 2, 4, 0)]
    [InlineData(OpioidTier.Percs, 2, 4, 18)]
    [InlineData(OpioidTier.Morphine, 1, 2, 24)]
    [InlineData(OpioidTier.Heroin, 0, 0, 0)]
    [InlineData(OpioidTier.Fentanyl, 0, 0, 0)]
    public void ClinicAvailabilityMatchesCatalog(OpioidTier tier, int one, int two, double hours)
    {
        Assert.Equal(one > 0, OpioidEconomyRules.IsClinicScammable(tier));
        Assert.Equal(one, OpioidEconomyRules.GetClinicYield(tier, false));
        Assert.Equal(two, OpioidEconomyRules.GetClinicYield(tier, true));
        Assert.Equal(hours, OpioidEconomyRules.GetTierCooldownHours(tier));
    }

    [Theory]
    [InlineData(OpioidTier.Codeine)]
    [InlineData(OpioidTier.Percs)]
    [InlineData(OpioidTier.Morphine)]
    public void IntroductoryTiersNeverHaveHotBatchRisk(OpioidTier tier)
    {
        var result = HotBatchCalculator.Evaluate(tier, 1, 0);
        Assert.Equal(0, result.OdProbability);
        Assert.Equal(0, result.HeatSpike);
    }

    [Theory]
    [InlineData(OpioidTier.Heroin, 0.75f, 0.38f, 0.25f)]
    [InlineData(OpioidTier.Fentanyl, 0.60f, 0.65f, 0.45f)]
    public void HotBatchRiskIsQuadraticAndSaferForStabilizedBatches(OpioidTier tier, float threshold, float scale, float heat)
    {
        Assert.Equal(0, HotBatchCalculator.Evaluate(tier, threshold, 0).OdProbability);
        var middle = HotBatchCalculator.Evaluate(tier, (threshold + 1) / 2, 0);
        var maximum = HotBatchCalculator.Evaluate(tier, 1, 0);
        var safer = HotBatchCalculator.Evaluate(tier, 1, 1);
        Assert.Equal(scale / 4, middle.OdProbability, 5);
        Assert.Equal(scale, maximum.OdProbability, 5);
        Assert.Equal(scale / 2, safer.OdProbability, 5);
        Assert.Equal(heat, maximum.HeatSpike);
        Assert.Equal(48, maximum.ScareDurationHours);
        Assert.Equal(1.45f, maximum.PriceMultiplier, 5);
        Assert.Equal(0.70f, HotBatchCalculator.Evaluate(tier, -1, 0).PriceMultiplier, 5);
        Assert.True(HotBatchCalculator.ShouldTriggerOverdose(maximum.OdProbability, maximum.OdProbability / 2));
        Assert.False(HotBatchCalculator.ShouldTriggerOverdose(maximum.OdProbability, maximum.OdProbability));
    }

    [Fact]
    public void MixPropertiesTradePurityForSaferBatches()
    {
        HotBatchCalculator.ComputeMixFactors(new[] { "Euphoric", "Hazard" }, out float potent, out float potentSafety);
        HotBatchCalculator.ComputeMixFactors(new[] { "Refreshing", "Calorie Dense" }, out float gentle, out float gentleSafety);
        Assert.True(potent > gentle);
        Assert.True(potentSafety < gentleSafety);
    }

    [Fact]
    public void ClinicFeesLeaveRoomForProfitAtFairPrices()
    {
        foreach (var tier in OpioidCatalog.All.Where(tier => tier.IsClinicScammable))
            Assert.InRange(OpioidEconomyRules.ClinicFee(tier.Tier), 1, (int)tier.BasePrice * tier.ClinicYield.StandardYield - 1);
    }

    [Fact]
    public void CutBatchesKeepTheirTierAndTradeLowerUnitValueForVolume()
    {
        foreach (var tier in OpioidCatalog.All)
        {
            string cutId = OpioidCatalog.CutId(tier.Tier);
            Assert.NotEqual(tier.ProductId, cutId);
            Assert.Equal(tier.Tier, OpioidCatalog.ResolveTier(cutId));
            float value = OpioidEconomyRules.CutMarketValue(tier.Tier);
            Assert.Equal(MathF.Round(.6f * tier.BasePrice, MidpointRounding.AwayFromZero), value);
            Assert.True(value * OpioidEconomyRules.CutYield - OpioidEconomyRules.FillerPrice > tier.BasePrice);
        }
    }

    [Fact]
    public void RepeatedCutsKeepSeparateBatchIdsAndHalvePurity()
    {
        const OpioidTier tier = OpioidTier.Codeine;
        Assert.Equal(OpioidCatalog.Codeine.ProductId + "_cut", OpioidCatalog.BatchId(tier, 1));
        Assert.Equal(2, OpioidEconomyRules.CutYield);
        double[] purities = { 1, .5, .25, .125 };
        int[] qualities = { 2, 1, 0, 0 };
        for (int cuts = 0; cuts < purities.Length; cuts++)
        {
            string id = OpioidCatalog.BatchId(tier, cuts);
            Assert.True(OpioidCatalog.TryGetBatch(id, out var spec, out int restoredCuts));
            Assert.Equal(tier, spec.Tier);
            Assert.Equal(cuts, restoredCuts);
            Assert.Equal(purities[cuts], OpioidEconomyRules.Purity(restoredCuts));
            Assert.Equal(qualities[cuts], OpioidEconomyRules.CutQuality(restoredCuts));
            Assert.Equal(new float[] { 85, 51, 26, 12 }[cuts], OpioidEconomyRules.CutMarketValue(tier, cuts));
        }
        Assert.False(OpioidCatalog.TryGetBatch(OpioidCatalog.Codeine.ProductId + "_cut_1", out _, out _));
        Assert.Equal("25%", OpioidEconomyRules.PurityLabel(2));
    }

    [Fact]
    public void GeneratedProductsRetainCutDepthAndPriceAcrossMixerAndSaveIds()
    {
        foreach (var tier in OpioidCatalog.All)
        {
            foreach (int depth in new[] { 1, 2, 3, 9, 256 })
            {
                string title = $"Cut {tier.DisplayName} · {depth}× cut · Example";
                Assert.True(OpioidCatalog.TryGetProduct("generated", title, out var restored, out var cuts));
                Assert.Equal(depth, cuts);
                Assert.Equal(tier.Tier, restored.Tier);
                Assert.Equal(ProductEconomy.CutValue(tier.BasePrice, depth), OpioidEconomyRules.CutMarketValue(restored.Tier, cuts));
            }
            Assert.True(OpioidCatalog.TryGetProduct("legacy", $"Cut {tier.DisplayName} · Example", out _, out int first));
            Assert.Equal(1, first);
            Assert.True(OpioidCatalog.TryGetProduct("pure", $"{tier.DisplayName} · Example", out _, out int pure));
            Assert.Equal(0, pure);
        }
        Assert.False(OpioidCatalog.TryGetProduct("vanilla", "Cut Something Else", out _, out _));
    }

    [Fact]
    public void AfterThreeCutsDetectionOutpacesTheDoublingOfOutput()
    {
        Assert.Equal(0, OpioidEconomyRules.CutDetectionChance(0));
        Assert.Equal(.20, OpioidEconomyRules.CutDetectionChance(1));
        Assert.Equal(.55, OpioidEconomyRules.CutDetectionChance(2));
        Assert.Equal(.85, OpioidEconomyRules.CutDetectionChance(3));
        Assert.Equal(.95, OpioidEconomyRules.CutDetectionChance(4), 10);
        for (int cuts = 4; cuts < 25; cuts++)
        {
            double pass = 1 - OpioidEconomyRules.CutDetectionChance(cuts);
            Assert.InRange(pass, 0, 1);
            Assert.True(pass * OpioidEconomyRules.CutYield < 1 - OpioidEconomyRules.CutDetectionChance(cuts - 1));
        }
        Assert.Equal(1, OpioidEconomyRules.CutDetectionChance(int.MaxValue));
    }

    [Fact]
    public void WholesaleCeilingAndRepeatRestocksScaleWithProgression()
    {
        Assert.Equal(300, OpioidEconomyRules.ComputeSupplierOrderLimit(0, 0));
        Assert.Equal(2500, OpioidEconomyRules.ComputeSupplierOrderLimit(100, 35));
        float mid = OpioidEconomyRules.ComputeSupplierOrderLimit(50, 20);
        Assert.True(OpioidEconomyRules.ComputeSupplierOrderLimit(51, 20) > mid);
        Assert.True(OpioidEconomyRules.ComputeSupplierOrderLimit(50, 21) > mid);
        Assert.True(OpioidEconomyRules.ComputeRepeatRestockMultiplier(.98f) > OpioidEconomyRules.ComputeRepeatRestockMultiplier(.62f));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, .25)]
    [InlineData(2, .375)]
    [InlineData(3, .4375)]
    public void SideEffectsBecomeMoreLikelyAsTheBatchIsDiluted(int cuts, double chance)
    {
        Assert.Equal(chance, OpioidEconomyRules.CutSideEffectChance(cuts));
    }
}
