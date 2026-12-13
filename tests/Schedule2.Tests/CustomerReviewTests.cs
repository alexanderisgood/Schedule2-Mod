using System.Text.Json;
using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public sealed class CustomerReviewTests
{
    private static readonly BatchComposition Plain = BatchComposition.Single("weed");
    private static readonly BatchComposition Blend = Plain.Blend(BatchComposition.Single(ProductEffect.Mdma));

    private static string Buyer(CustomerPreference preference) => Enumerable.Range(0, 100)
        .Select(i => $"buyer-{i}").First(id => CustomerTaste.For(id) == preference);

    private static MarketState Group(params string[] ids)
    {
        var group = new MarketState { Joined = true };
        group.SyncMembers(ids.ToDictionary(id => id, id => $"Name of {id}"));
        return group;
    }

    private static MarketListing Item(string product, float price = 100) =>
        new() { ProductId = product, Name = product, Price = price, Stock = 200 };

    private static T Reload<T>(T input) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(input))!;

    [Theory]
    [InlineData(CustomerPreference.Pure, "one")]
    [InlineData(CustomerPreference.Hybrid, "two")]
    public void BuyersHaveTastesBeforeTheirFirstOrder(CustomerPreference preference, string expected)
    {
        var id = Buyer(preference);
        var group = Group(id);
        group.RefreshPost(60, new[] { Item("one"), Item("two") });
        BatchComposition Batch(string product) => product == "one" ? Plain : Blend;
        var order = Reload(group).NextOrder(60, _ => true,
            preference: (buyer, product) => CustomerTaste.Preference(buyer, product, Batch(product), null),
            composition: Batch);
        Assert.Equal(expected, order!.ProductId);
        Assert.True(order.PromisedBatch!.Matches(Batch(expected)));
    }

    [Fact]
    public void FavouriteCanStartBeforeJoiningAndSurvivesReload()
    {
        var id = Buyer(CustomerPreference.Hybrid);
        var history = JsonSerializer.Deserialize<CustomerDependence>("{}")!;
        var group = new MarketState();
        double initial = CustomerTaste.Preference(id, "one", Blend, history);
        group.RecordFeedback(id, history, "one", "Old label", Blend, true, false, 60);
        Assert.Empty(history.FavouriteProductId);
        Assert.Empty(group.Reviews());
        group.Join(7);
        group.SyncMembers(new Dictionary<string, string> { [id] = "Pat" });
        history = Reload(history);
        group.RecordFeedback(id, history, "one", "Old label", Blend, true, false, 120);
        history = Reload(history);
        Assert.Equal("one", history.FavouriteProductId);
        Assert.Equal("Sweet Leaf", history.FavouriteName);
        Assert.True(history.Satisfaction > 50);
        Assert.True(CustomerTaste.Preference(id, "one", Blend, history) > initial);
        Assert.Equal(initial, CustomerTaste.Preference(id, "other", Blend, history));
        Assert.Equal(1, group.Members[id].CleanSales);
        Assert.Equal(53, group.Reputation);
        var review = Assert.Single(GroupFeed.Capture(Reload(group), 0).Reviews);
        Assert.Equal("Pat", review.Sender);
        Assert.Contains("Sweet Leaf", review.Text);
        Assert.Contains("favourite", review.Text);
        Assert.Equal("one", review.ProductId);
    }

    [Fact]
    public void WeakCutsDelayFutureRequestsWithoutChangingAcceptedOrders()
    {
        var id = Buyer(CustomerPreference.Pure);
        var group = Group(id);
        var history = new CustomerDependence();
        group.RefreshPost(60, new[] { Item("strain") });
        var order = group.NextOrder(60, _ => true)!;
        Assert.True(group.Respond(order.Id, true, 61));
        group.RecordFeedback(id, history, "strain", "Green", Plain, true, false, 62);
        group.RecordFeedback(id, history, "strain", "Green", Plain, true, false, 63);
        Assert.Equal("strain", history.FavouriteProductId);
        group.RecordFeedback(id, history, "strain", "Green", Plain.Cut(), false, false, 64);
        int first = history.Satisfaction;
        int cooldown = group.Members[id].NextOrderMinute;
        group = Reload(group);
        history = Reload(history);
        group.RecordFeedback(id, history, "strain", "Green", Plain.Cut(), false, false, 65);
        Assert.True(group.Members[id].NextOrderMinute > cooldown);
        Assert.Equal(MarketOrderStatus.Accepted, Assert.Single(group.Orders).Status);
        Assert.Equal(order.Quantity, group.Reserved("strain"));
        Assert.Equal(2, history.WeakStreak);
        Assert.True(history.Satisfaction < first);
        Assert.Empty(history.FavouriteProductId);
        Assert.Contains("weak again", group.Reviews().First().Text);
        Assert.Equal(2, group.Members[id].CleanSales);
        group.RefreshPost(1440 + 70, new[] { Item("strain") });
        Assert.Null(group.NextOrder(1440 + 70, _ => true));
        group.RefreshPost(2880 + 70, new[] { Item("strain") });
        Assert.NotNull(group.NextOrder(2880 + 70, _ => true));
        group.RecordFeedback(id, history, "strain", "Green", Plain, true, false, 2880 + 71);
        Assert.Equal(0, history.WeakStreak);
    }

    [Fact]
    public void ADisclosedHybridIsNotAWeakCut()
    {
        var history = new CustomerDependence();
        history.RecordPurchase(Plain, Plain, 0, "player", _ => .5);
        double before = history.Level("weed");
        history.RecordPurchase(Blend, Blend, 1, "player", _ => .5);
        Assert.True(history.Level("weed") > before);
        Assert.DoesNotContain("weak", history.LastPurchase);
    }

    [Fact]
    public void PoorPairingsAndUnexpectedSubstitutionsNeverBecomeFavourites()
    {
        var group = Group("a");
        var history = new CustomerDependence();
        var poor = Plain.Blend(BatchComposition.Single("meth"));
        for (int i = 0; i < 3; i++)
            group.RecordFeedback("a", history, "pair", "Nightfall", poor, true, false, 61 + i);
        group.RecordFeedback("a", history, "ordered", "Green", Blend, false, false, 70);
        Assert.Empty(history.FavouriteName);
        Assert.Equal(0, history.WeakStreak);
        Assert.True(history.Satisfaction < 50);
        Assert.Equal(0, group.Members["a"].CleanSales);
        var review = group.Reviews().First();
        Assert.Equal("ordered", review.ProductId);
        Assert.Contains("Green", review.Text);
        Assert.DoesNotContain("Sweet Leaf", review.Text);
    }

    [Fact]
    public void PeersListenToRecentReviewsButSkipTheirOwnAndOldReports()
    {
        var group = Group("a", "b");
        var history = new CustomerDependence();
        group.RefreshPost(60, new[] { Item("first"), Item("second") });
        group.RecordFeedback("a", history, "second", "Green", Plain, true, false, 70);
        Assert.Equal("first", Reload(group).NextOrder(75, id => id == "a")!.ProductId);
        Assert.Equal("second", Reload(group).NextOrder(75, id => id == "b")!.ProductId);
        group.RefreshPost(3 * 1440 + 75, new[] { Item("first"), Item("second") });
        Assert.Equal("first", group.NextOrder(3 * 1440 + 75, id => id == "b")!.ProductId);
    }

    [Fact]
    public void ReactionProducesOneDelayedComplaintEvenAfterAnInterveningSale()
    {
        var group = Group("a", "b");
        var history = new CustomerDependence();
        group.RecordFeedback("a", history, "first", "Green", Plain.Cut(), false, true, 66);
        Assert.Empty(group.Reviews());
        Assert.Equal(50, group.Reputation);
        group.RecordFeedback("a", history, "second", "Other", Plain, true, false, 75);
        group = Reload(group);
        group.RecordReaction("a", 96);
        Assert.Equal(1, group.Members["a"].Complaints);
        Assert.Equal(41, group.Reputation);
        var complaint = Assert.Single(group.Reviews(), r => r.ProductId == "first");
        Assert.Contains("Green", complaint.Text);
        Assert.Contains("sick", complaint.Text);
        Assert.Empty(group.Members["a"].PendingReactionProductId);
        group.RefreshPost(97, new[] { Item("first"), Item("third") });
        Assert.Equal("third", group.NextOrder(98, id => id == "b")!.ProductId);
    }

    [Fact]
    public void MixedHandoversSelectOneProductForReviewRegardlessOfSlotOrder()
    {
        BatchComposition? Batch(string id) => id switch
        {
            "blend" => Blend, "plain" => Plain, "weak" => Plain.Cut(), _ => null
        };
        var units = new Dictionary<string, int> { ["plain"] = 9, ["blend"] = 1, ["unknown"] = 12 };
        Assert.Equal("blend", CustomerTaste.ReviewProduct(units, Batch)!.Value.ProductId);
        units["weak"] = 1;
        Assert.Equal("weak", CustomerTaste.ReviewProduct(units, Batch)!.Value.ProductId);
        Assert.Equal("weak", CustomerTaste.ReviewProduct(units.Reverse().ToDictionary(), Batch)!.Value.ProductId);
        Assert.Null(CustomerTaste.ReviewProduct(new Dictionary<string, int>(), Batch));
        var history = new CustomerDependence();
        history.RecordPurchase(Plain, Plain, 0, "player", _ => .5);
        history.RecordPurchase(Blend, Blend, 0, "player", _ => .5, newVisit: false);
        Assert.Equal(1, history.SellerStreak);
        Assert.True(history.Level(ProductEffect.Mdma) > 0);
    }

    [Fact]
    public void ExpensiveCustomProductsGetFewerSmallerRequestsEvenWhenPricesAreHidden()
    {
        static MarketState Day(string product, float price)
        {
            var group = Group(Enumerable.Range(0, 40).Select(i => $"buyer-{i}").ToArray());
            group.ShowPrices = false;
            group.RefreshPost(60, new[] { Item(product, price) });
            for (int minute = 60; minute < 960; minute++) group.NextOrder(minute, _ => true);
            return group;
        }

        var cheap = Day("schedule2:test", 55);
        var normal = Day("schedule2:test", 125);
        var expensive = Day("schedule2:test", 350);
        Assert.True(cheap.Orders.Count > normal.Orders.Count);
        Assert.True(normal.Orders.Count > expensive.Orders.Count);
        Assert.True(cheap.Orders.Average(o => o.Quantity) > normal.Orders.Average(o => o.Quantity));
        Assert.All(expensive.Orders, order => Assert.Equal(1, order.Quantity));
        var native = Day("vanilla", 350);
        Assert.Equal(normal.Orders.Select(o => o.Quantity), native.Orders.Select(o => o.Quantity));
    }
}
