using System.Text.Json;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public class RivalMarketTests
{
    [Fact]
    public void RivalUsesCleanEquivalentForCutBatchesAndQualityAffectsTheDecision()
    {
        var tier = OpioidCatalog.Codeine;
        var listing = new MarketListing { ProductId = OpioidCatalog.BatchId(tier.Tier, 2), Name = "Cut batch" };
        var rival = new RivalProduct(listing, 12);
        Assert.Equal(tier.ProductId, rival.Id);
        Assert.Equal(tier.BasePrice, rival.Value);
        Assert.Equal("clean " + tier.DisplayName, rival.Name);
        Assert.Equal(.25f, rival.Purity);
        listing.ProductId = "generated";
        listing.Name = $"Cut {tier.DisplayName} · 2× cut · Custom";
        Assert.Equal(.25f, new RivalProduct(listing, 12, listing.Name).Purity);
        Assert.Equal(1, new RivalProduct(listing, 12).Purity);

        var dealer = new RivalMarketState().Westville;
        var buyer = new MarketMember { Unlocked = true };
        int Wins(float purity) => Enumerable.Range(0, 100).Count(day =>
            dealer.Wins("a", rival.Id, day, 42, 30, 50, buyer, purity));
        Assert.True(Wins(1) < Wins(.5f));
        Assert.True(Wins(.5f) < Wins(.25f));
    }

    [Theory]
    [InlineData("Westville", "Downtown", "Downtown")]
    [InlineData("Northtown", "Westville", "Northtown")]
    [InlineData("Downtown", "Docks", "Docks")]
    public void ASecondDistrictRequiresSalesInTwoDistinctAreas(string first, string second, string territory)
    {
        var rivals = new RivalMarketState();
        Assert.Same(rivals.Westville, rivals.InDistrict("Westville"));
        Assert.False(rivals.RecordSale(first));
        Assert.False(rivals.RecordSale(first));
        Assert.Empty(rivals.Cartel.District);
        Assert.True(rivals.RecordSale(second));
        Assert.Same(rivals.Cartel, rivals.InDistrict(territory));
        Assert.False(rivals.RecordSale("Uptown"));
        Assert.Equal(territory, rivals.Cartel.District);
    }

    [Fact]
    public void ObservationsStaySeparateFromCurrentPriceAndLeakedPricesGoStale()
    {
        var dealer = new RivalMarketState().Westville;
        var privateQuote = dealer.Quote("A", 100, 0);
        dealer.Observe("A", privateQuote, "buyer1", 0);
        dealer.HearPrice("A", 80, "buyer2", 0);
        Assert.Equal(76, dealer.Quote("A", 100, 2));
        Assert.Equal(privateQuote, dealer.Reports["A"].Price);
        Assert.Equal("buyer1", dealer.Reports["A"].BuyerId);
        Assert.Equal("buyer2", dealer.Leaks["A"].BuyerId);
        Assert.Equal(0, dealer.Reports["A"].Day);
        Assert.Equal(new RivalMarketState().Westville.Quote("A", 100, 3), dealer.Quote("A", 100, 3));
    }

    [Fact]
    public void BothCompetitivePricesAndCleanHistoryWinOrders()
    {
        var dealer = new RivalMarketState().Westville;
        var buyer = new MarketMember { Unlocked = true };
        var results = Enumerable.Range(0, 100).Select(day => dealer.Wins("a", "A", day, 100, 150, 50, buyer)).ToArray();
        Assert.Contains(true, results);
        Assert.Contains(false, results);
        var restored = JsonSerializer.Deserialize<RivalDealer>(JsonSerializer.Serialize(dealer))!;
        for (int day = 0; day < results.Length; day++)
        {
            Assert.Equal(results[day], restored.Wins("a", "A", day, 100, 150, 50, buyer));
            Assert.False(dealer.Wins("a", "A", day, 100, 70, 50, buyer));
        }
        buyer.Trust = 100;
        Assert.All(Enumerable.Range(0, 100), day =>
            Assert.False(dealer.Wins("a", "A", day, 100, 110, 100, buyer)));
        buyer.Lost = true;
        Assert.False(dealer.Wins("a", "A", 1, 100, 500, 0, buyer));
    }

    [Fact]
    public void RetaliationWaitsForTheRightDistrictAndSurvivesReload()
    {
        var rivals = new RivalMarketState();
        Assert.False(rivals.Attacked(rivals.Cartel, 100, "player1"));
        Assert.True(rivals.Attacked(rivals.Westville, 100, "player1"));
        Assert.False(rivals.Attacked(rivals.Westville, 101, "player1"));
        Assert.Equal(-1, rivals.RetaliationMinute);
        rivals.RecordSale("Westville");
        rivals.RecordSale("Downtown");
        Assert.True(rivals.Attacked(rivals.Cartel, 200, "player1"));
        rivals = JsonSerializer.Deserialize<RivalMarketState>(JsonSerializer.Serialize(rivals))!;
        Assert.False(rivals.Attacked(rivals.Cartel, 270, "player2"));
        Assert.Equal(290, rivals.RetaliationMinute);
        Assert.Equal("player1", rivals.RetaliationTarget);
    }
}
