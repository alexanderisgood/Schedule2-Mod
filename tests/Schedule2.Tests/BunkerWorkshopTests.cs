using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public sealed class BunkerWorkshopTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void WholeRacksFitBesideTheDoorBeneathTheFormerAcAndAlongTheRails(int level)
    {
        foreach (var (x, z) in new[] { (6.5f, 10.5f), (10.5f, 10.5f), (4.5f, 5f), (5f, 5.5f),
                     (8f, 8.5f), (7f, 1.5f), (12f, -7f), (12f, 6.5f), (4f, -9.5f) })
        foreach (int side in new[] { -1, 1 })
        for (int row = 0; row < 2; row++)
        for (int col = 0; col < 2; col++)
            Assert.True(BunkerLayout.CanBuild(level, side * (x + col * .5f), z + row * .5f));

        foreach (var (x, z) in new[] { (4f, 5f), (5f, 7f), (6.5f, 7.5f), (6f, 9f),
                     (7.5f, 2.5f), (2.5f, -6f), (3.5f, 11f), (0f, 9f) })
        foreach (int side in new[] { -1, 1 })
            Assert.False(BunkerLayout.CanBuild(level, side * x, z));
    }

    [Fact]
    public void OnlyTheOldB3ServicesAreRemoved()
    {
        Assert.True(BunkerLayout.LegacyServiceVertex(-9f, 2, 10.5f));
        Assert.True(BunkerLayout.LegacyServiceVertex(9f, 3.8f, 10.8f));
        Assert.False(BunkerLayout.LegacyServiceVertex(-9f, 2, 11.5f));
        Assert.False(BunkerLayout.LegacyServiceVertex(9f, 4.1f, 10.8f));
        Assert.False(BunkerLayout.LegacyServiceVertex(0, 0, 0));
    }

    [Fact]
    public void MovingALockerChangesTheWaitingDeck()
    {
        foreach (int level in new[] { 2, 0, 1, 2 })
        {
            float height = level * BunkerLayout.Rise;
            Assert.Equal(level, BunkerLayout.LockerLevel(height - .03f, 1));
            Assert.Equal(level, BunkerLayout.LockerLevel(height + 1.7f, 0));
        }
        Assert.Equal(1, BunkerLayout.LockerLevel(-20, 1));
        Assert.Equal(0, BunkerLayout.LockerLevel(float.NaN, 0));
    }

    [Fact]
    public void TunnelWorksInBothDirectionsIndependentlyOfShopHours()
    {
        Assert.True(MarketPassage.CanTravel(true, true, false, true, true, 2, 0));
        Assert.True(MarketPassage.CanTravel(true, true, true, false, true, 2, 0));
    }

    [Theory]
    [InlineData(false, true, 0, false)]
    [InlineData(true, false, 0, false)]
    [InlineData(true, true, 0, true)]
    [InlineData(true, true, 1600, true)]
    [InlineData(true, true, 1601, false)]
    [InlineData(true, true, float.NaN, false)]
    public void WarehouseHoursOnlyChangeDuringABunkerVisit(bool fromB3, bool owned, float distance, bool active)
    {
        Assert.Equal(active, MarketPassage.ContinueVisit(fromB3, owned, distance));
    }

    [Fact]
    public void TunnelRequiresOwnershipAValidLandingAndAnOnFootInteraction()
    {
        Assert.False(MarketPassage.CanTravel(false, true, true, true, true, 1, 0));
        Assert.False(MarketPassage.CanTravel(true, false, true, true, true, 1, 0));
        Assert.False(MarketPassage.CanTravel(true, true, false, false, true, 1, 0));
        Assert.False(MarketPassage.CanTravel(true, true, true, true, false, 1, 0));
        Assert.False(MarketPassage.CanTravel(true, true, true, true, true, 20, 0));
        Assert.False(MarketPassage.CanTravel(true, true, true, true, true, 1, 1));
        Assert.True(MarketPassage.Contains(0, .1f, MarketPassage.ReturnDepth));
        Assert.False(MarketPassage.Contains(0, 4f, MarketPassage.ReturnDepth));
        Assert.False(MarketPassage.Contains(0, 0, MarketPassage.Length + 1));
    }
}
