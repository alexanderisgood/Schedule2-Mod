using System.Text.Json;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public class CustomerDependenceTests
{
    [Fact]
    public void RecuttingHalvesEachSubstanceAndPreservesThePrimary()
    {
        var original = BatchComposition.Single("codeine").Blend(BatchComposition.Single("weed"));
        var twiceCut = original.Cut().Cut();
        Assert.Equal("codeine", twiceCut.Primary);
        Assert.Equal(.125, twiceCut.Share("codeine"));
        Assert.Equal(.125, twiceCut.Share("weed"));
        Assert.Equal(2, twiceCut.Cuts);
        Assert.Equal(.5, original.Share("codeine"));
    }

    [Fact]
    public void ASmallUnexpectedIngredientIsHarderToNoticeAndCannotBuildHiddenAddiction()
    {
        var buyer = new CustomerDependence();
        var ordered = BatchComposition.Single("weed");
        var blend = ordered.Blend(BatchComposition.Single("codeine"));
        var subtleBlend = ordered.Blend(blend);

        buyer.RecordPurchase(ordered, ordered, 1, "player", _ => .8);
        double initial = buyer.Level("weed");
        Assert.True(ordered.SurpriseChance(subtleBlend, buyer) < ordered.SurpriseChance(blend, buyer));
        buyer.RecordPurchase(ordered, blend, 2, "player", _ => .8);
        Assert.True(buyer.Level("weed") < initial);
        Assert.False(buyer.Substances.ContainsKey("codeine"));

        buyer.RecordPurchase(blend, blend, 3, "player", _ => .8);
        Assert.True(buyer.Level("codeine") > 0);
    }

    [Fact]
    public void DailyProgressAndSellerHistorySurviveReload()
    {
        var buyer = new CustomerDependence();
        var disclosed = BatchComposition.Single("weed").Blend(BatchComposition.Single("codeine"));
        for (int i = 0; i < 5; i++) buyer.RecordPurchase(disclosed, disclosed, 1, "player", _ => 1);
        var restored = JsonSerializer.Deserialize<CustomerDependence>(JsonSerializer.Serialize(buyer))!;
        Assert.Equal(.10, restored.Level("weed"), 8);
        Assert.Equal(.10, restored.Level("codeine"), 8);
        restored.RecordPurchase(disclosed, disclosed, 1, "player", _ => 1);
        Assert.Equal(.10, restored.Level("codeine"), 8);
        restored.RecordPurchase(disclosed, disclosed, 2, "rival", _ => 1);
        Assert.True(restored.Level("codeine") > .10);
        Assert.Equal(1, restored.SellerStreak);
        Assert.Equal("rival", restored.Seller);
    }

    [Fact]
    public void OrderPrefersFamiliarStrengthAndKeepsItsOriginalPromise()
    {
        var market = new MarketState();
        Assert.True(market.Join(7));
        market.SyncMembers(new Dictionary<string, string> { ["buyer"] = "Buyer" });
        Assert.True(market.RefreshPost(60, new[]
        {
            new MarketListing { ProductId = "weak", Price = 8, Stock = 10 },
            new MarketListing { ProductId = "usual", Price = 12, Stock = 10 }
        }));
        var clean = BatchComposition.Single("weed");
        var weak = clean.Cut();
        var buyer = new CustomerDependence();
        for (int day = 1; day <= 12; day++) buyer.RecordPurchase(clean, clean, day, "player", _ => 1);
        BatchComposition Stock(string product) => product == "usual" ? clean : weak;
        var order = Assert.IsType<MarketOrder>(market.NextOrder(60, _ => true,
            preference: (_, product) => buyer.Suitability(Stock(product)), composition: Stock));
        Assert.Equal("usual", order.ProductId);
        var restored = JsonSerializer.Deserialize<MarketState>(JsonSerializer.Serialize(market))!;
        Assert.Equal(1, restored.Orders.Single().PromisedBatch!.Share("weed"));
    }
}
