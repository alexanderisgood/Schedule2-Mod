using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public sealed class HippieVisitorTests
{
    [Theory]
    [InlineData("Amethyst Pidley")]
    [InlineData("Bodie Hunt")]
    [InlineData("Charlie Menson")]
    [InlineData("Dylan Roberts")]
    [InlineData("Jayne Lemons")]
    [InlineData("Krystal Bird")]
    [InlineData("Rose Welsh")]
    [InlineData("Samantha Spears")]
    public void OnlyTheTravellersGainStrongPreferencesForBothProducts(string name)
    {
        string id = name.Replace(' ', '_').ToLowerInvariant();
        Assert.True(HippieVisitors.Includes(id));
        Assert.True(HippieVisitors.Includes("opaque-id", name));
        Assert.True(HippieVisitors.Includes(name.Replace(" ", "").ToUpperInvariant()));
        Assert.False(HippieVisitors.Includes("hippie", name.Split(' ')[0]));
        Assert.False(HippieVisitors.Includes($"{id}_fan", $"Another {name}"));

        foreach (string product in new[] { ProductEffect.Lsd, ProductEffect.Ecstasy })
        {
            var batch = BatchComposition.Single(product);
            Assert.True(HippieVisitors.Loves(product));
            Assert.Equal(1, CustomerTaste.Preference(id, product, batch, null));
            Assert.Equal(1, CustomerTaste.Preference("opaque-id", product, batch, null, name));
            Assert.True(CustomerTaste.Preference("unrelated", product, batch, null, "Local Resident") < .3);
            Assert.True(CustomerTaste.Preference(id, product, batch.Cut(), null) < 0);
        }
        foreach (string other in new[] { "weed", "shrooms", ProductEffect.Mdma, ProductEffect.TwoCb, "other:lsd" })
        {
            var batch = BatchComposition.Single(other);
            Assert.False(HippieVisitors.Loves(other));
            Assert.Equal(CustomerTaste.Preference("opaque-id", other, batch, null),
                CustomerTaste.Preference("opaque-id", other, batch, null, name));
        }
    }

    [Theory]
    [InlineData(ProductEffect.Lsd, "LSD", 275f, 2)]
    [InlineData(ProductEffect.Ecstasy, "Ecstasy", 35f, 14)]
    public void GuestsCanOrderThePreferredProductWhilePresentWithoutOverridingPriceOrStock(
        string product, string name, float price, int limit)
    {
        var market = new MarketState { Joined = true, Reputation = 100 };
        var history = new CustomerDependence();
        const string buyer = "visiting_customer";
        const string fullName = "Jayne Lemons";
        var batch = BatchComposition.Single(product);
        market.RecordFeedback(buyer, history, product, name, batch, true, false, 50, fullName);
        Assert.Empty(market.Members);
        Assert.Empty(market.Reviews());
        Assert.Equal(65, history.Satisfaction);
        Assert.Contains("Loves LSD and Ecstasy", history.LastPurchase);
        market.SyncMembers(new Dictionary<string, string> { [buyer] = fullName });
        market.RecordFeedback(buyer, history, product, name, batch, true, false, 55);
        Assert.Equal(product, history.FavouriteProductId);
        Assert.Contains(name, Assert.Single(market.Reviews()).Text);
        market.RecordCleanSale(buyer);
        market.RecordCleanSale(buyer);
        market.RefreshPost(60, new[]
        {
            new MarketListing { ProductId = "weed", Price = 45, Stock = 20 },
            new MarketListing { ProductId = product, Price = price, Stock = 20 }
        });
        var order = market.NextOrder(60, _ => true, preference: (id, item) =>
            CustomerTaste.Preference(id, item, BatchComposition.Single(item), null, fullName))!;
        Assert.Equal(product, order.ProductId);
        Assert.Equal(price, order.Price);
        Assert.InRange(order.Quantity, 1, limit);
        Assert.False(order.Reservation);
        Assert.Equal(0, order.DueDay);
        market.SyncMembers(new Dictionary<string, string>());
        market.RefreshPost(1500, new[] { new MarketListing { ProductId = product, Price = price, Stock = 20 } });
        Assert.Null(market.NextOrder(1500, _ => true));
    }
}
