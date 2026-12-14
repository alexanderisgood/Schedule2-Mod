using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public sealed class StrainAndSaleTests
{
    private const string Gdp = "granddaddypurple";
    private static readonly string Cut = BatchTransfer.DescriptorId(BatchTransfer.Prefix, "first");
    private static readonly string Recut = BatchTransfer.DescriptorId(BatchTransfer.Prefix, "second");
    private static readonly Dictionary<string, int> Order = new() { [Gdp] = 7 };

    [Fact]
    public void DealerStockScanOnlyNeedsCurrentlyAdvertisedStrains()
    {
        var labels = new StrainLabels();
        Assert.True(labels.Register(Cut, BatchComposition.Single("weed", 1), Gdp, null));
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Cut, "ogkush" };
        Assert.False(labels.AnyListed(listed));
        listed.Add(Gdp.ToUpperInvariant());
        Assert.True(labels.AnyListed(listed));
        listed.Remove(Gdp);
        Assert.False(labels.AnyListed(listed));
        listed.Add(Gdp);
        labels.Reset();
        Assert.False(labels.AnyListed(listed));
    }

    [Fact]
    public void OldSingleCutsAndNewRecutsKeepOneLabel()
    {
        var labels = new StrainLabels();
        Assert.True(labels.Register(Cut, BatchComposition.Single("weed", 1), Gdp, null));
        Assert.True(labels.Register(Recut, BatchComposition.Single("weed", 2), Gdp, Gdp));
        Assert.Equal(Gdp, labels.Listing(Cut));
        Assert.Equal(Gdp, labels.Listing(Recut));
        Assert.True(labels.Fills(Order, new Dictionary<string, int> { [Gdp] = 1, [Cut] = 5, [Recut] = 1 }));
        labels.Reset();
        Assert.False(labels.Hidden(Cut));
    }

    [Fact]
    public void AmbiguousRecipesNeverBecomeOgKush()
    {
        var labels = new StrainLabels();
        Assert.False(labels.Register(Cut, BatchComposition.Single("weed", 2), "ogkush", null));
        Assert.False(labels.Register(Cut, BatchComposition.Single("weed", 2), "ogkush", Gdp));
        Assert.False(labels.Register(Cut, BatchComposition.Single("weed").Blend(BatchComposition.Single("meth")).Cut(), Gdp, Gdp));
        Assert.False(labels.Register(Cut, BatchComposition.Single("weed"), Gdp, Gdp));
        Assert.False(labels.Register(Cut, BatchComposition.Single("cocaine", 1), Gdp, null));
        Assert.False(labels.Register("otherproduct", BatchComposition.Single("weed", 1), Gdp, null));
        Assert.Equal(Cut, labels.Listing(Cut));
    }

    [Theory]
    [InlineData("granddaddypurple", 7, true)]
    [InlineData("granddaddypurple", 6, false)]
    [InlineData("granddaddypurple", 8, false)]
    [InlineData("ogkush", 7, false)]
    public void QuantityAndExactStrainRequired(string strain, int units, bool allowed)
    {
        var labels = new StrainLabels();
        labels.Register(Cut, BatchComposition.Single("weed", 1), strain, strain);
        Assert.Equal(allowed, labels.Fills(Order, new Dictionary<string, int> { [Cut] = units }));
    }

    [Fact]
    public void FirstStandardCutHasSmallBenefitWithoutImprovingPoorOrRecut()
    {
        var labels = new StrainLabels();
        labels.Register(Cut, BatchComposition.Single("weed", 1), Gdp, Gdp);
        Assert.Equal(.16, labels.RefusalRisk(new Dictionary<string, int> { [Cut] = 2 }, .2), 6);
        Assert.Equal(.2, labels.RefusalRisk(new Dictionary<string, int> { [Cut] = 1, ["meth"] = 1 }, .2), 6);
        Assert.Equal(.2, labels.RefusalRisk(Order, .2));
        Assert.Equal(2, StrainLabels.OutputGrade(2, true, 1));
        Assert.Equal(1, StrainLabels.OutputGrade(2, true, 2));
        Assert.Equal(0, StrainLabels.OutputGrade(1, true, 1));
        Assert.Equal(1, StrainLabels.OutputGrade(2, false, 1));
    }

    [Fact]
    public void OnlyASubmittedMatchingWalkUpPaysOnce()
    {
        var offer = new WalkUpOffer();
        Assert.Equal(0, offer.Confirm("customer", 400, Order, 1));
        offer.Submit("customer", 400, Order, 1);
        Assert.Equal(0, offer.Confirm("someoneElse", 400, Order, 2));
        Assert.Equal(0, offer.Confirm("customer", 399, Order, 2));
        Assert.Equal(0, offer.Confirm("customer", 400, new Dictionary<string, int> { [Gdp] = 1 }, 2));
        Assert.Equal(0, offer.Confirm("customer", 400, new Dictionary<string, int> { [Cut] = 7 }, 2));
        Assert.Equal(20, offer.Confirm("customer", 400, Order, 2));
        Assert.Equal(0, offer.Confirm("customer", 400, Order, 2));
    }

    [Fact]
    public void CancelledExpiredAndInvalidOffersPayNothing()
    {
        var offer = new WalkUpOffer();
        offer.Submit("c", 500, Order, 1);
        offer.Clear();
        Assert.Equal(0, offer.Confirm("c", 500, Order, 2));
        offer.Submit("c", 500, Order, 3);
        Assert.Equal(0, offer.Confirm("c", 500, Order, 16));
        offer.Submit("c", float.NaN, Order, 1);
        Assert.Equal(0, offer.Confirm("c", float.NaN, Order, 2));
    }

    [Fact]
    public void PatrolRotationSkipsUnavailableOfficersAndDoesNotRefillOnReload()
    {
        var all = Enumerable.Repeat(true, 9).ToArray();
        Assert.Equal(new[] { 0 }, PatrolRotation.OnFoot(0, all));
        Assert.Equal(new[] { 2, 3 }, PatrolRotation.OnFoot(1, all));
        all[2] = false;
        Assert.Equal(new[] { 3, 4 }, PatrolRotation.OnFoot(1, all));
        Assert.Single(PatrolRotation.OnFoot(5, new[] { false, true }));
        Assert.Empty(PatrolRotation.OnFoot(5, new[] { false, false }));
        var ledger = new Dictionary<string, int> { ["a"] = 2 };
        Assert.False(PatrolRotation.Due(2, "a", ledger));
        Assert.True(PatrolRotation.Due(3, "a", ledger));
        Assert.True(PatrolRotation.Due(2, "b", ledger));
    }
}
