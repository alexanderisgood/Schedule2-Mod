using Schedule2.Core.Clinic;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public class PrescriptionPackagingTests
{
    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 4)]
    public void ClinicIssuesOneNativeBaggiePerBottle(bool bumped, int expected)
    {
        const OpioidTier tier = OpioidTier.Codeine;
        int yield = OpioidEconomyRules.GetClinicYield(tier, bumped);
        var bag = new object();
        var packages = new[] { (new object(), "jar", 5), (new object(), "mod:wrap", 1), (bag, "Baggie", 1) };
        Assert.True(PrescriptionPackaging.TryGive(tier, yield, packages, (count, package) =>
        {
            Assert.Same(bag, package);
            Assert.Equal(expected, count);
            return true;
        }));
    }

    [Fact]
    public void MissingBaggieOrFullInventoryLeavesWholeClaimAtReception()
    {
        const OpioidTier tier = OpioidTier.Codeine;
        var memory = new ClinicMemory();
        memory.ScriptsToClaim[tier] = 4;
        var packages = new List<(object, string, int)> { (new object(), "baggie", 5), (new object(), "jar", 1) };
        int attempts = 0;
        bool Reception(OpioidTier product, int units) =>
            PrescriptionPackaging.TryGive(product, units, packages, (count, bag) =>
            {
                Assert.NotNull(bag);
                Assert.Equal(4, count);
                return ++attempts == 2;
            });

        Assert.Equal(0, memory.ClaimScript(tier, Reception));
        Assert.Equal(0, attempts);
        packages.Add((new object(), "baggie", 1));
        packages.Add((new object(), "baggie", 1));
        Assert.Equal(0, memory.ClaimScript(tier, Reception));
        Assert.Equal(4, memory.PickupQuantity(tier));
        Assert.Equal(4, memory.ClaimScript(tier, Reception));
        Assert.Equal(0, memory.ClaimScript(tier, Reception));
        Assert.Equal(2, attempts);
    }

    [Theory]
    [InlineData(OpioidTier.Percs)]
    [InlineData(OpioidTier.Morphine)]
    public void OtherPrescriptionsStayLooseForExistingRecipes(OpioidTier tier)
    {
        Assert.True(PrescriptionPackaging.TryGive(tier, 1, new[] { (new object(), "baggie", 1) },
            (count, package) => count == 1 && package == null));
    }

    [Theory]
    [InlineData(OpioidTier.Codeine, 0)]
    [InlineData(OpioidTier.Codeine, -1)]
    [InlineData(OpioidTier.Heroin, 1)]
    [InlineData(OpioidTier.Fentanyl, 1)]
    public void InvalidClaimsNeverTouchInventory(OpioidTier tier, int units)
    {
        Assert.False(PrescriptionPackaging.TryGive(tier, units, new[] { (new object(), "baggie", 1) },
            (_, _) => throw new InvalidOperationException()));
    }
}
