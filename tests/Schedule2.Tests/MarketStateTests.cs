using System.Text.Json;
using Schedule2.Core.Clinic;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public class MarketStateTests
{
    private const int Day = 1440;
    private const int Eight = 60;

    [Fact]
    public void GroupSizeExcludesLostAndLockedCustomersWithoutDroppingTheirHistory()
    {
        var state = Open("a", "b", "c");
        Assert.Equal(3, state.ActiveMemberCount());
        state.Members["a"].Lost = true;
        state.SyncMembers(new Dictionary<string, string> { ["a"] = "A", ["b"] = "B" });
        state = Reload(state);
        Assert.Equal(1, state.ActiveMemberCount());
        Assert.True(state.IsMember("a"));
        Assert.Contains("c", state.Members.Keys);
        state.Members["a"].Lost = false;
        Assert.Equal(2, state.ActiveMemberCount());
    }

    private static MarketListing Item(int stock = 20, float price = 40, string id = "A") =>
        new() { ProductId = id, Name = "Product " + id, Stock = stock, Price = price };

    private static MarketState Reload(MarketState state) =>
        JsonSerializer.Deserialize<MarketState>(JsonSerializer.Serialize(state))!;

    private static MarketState Open(params string[] ids)
    {
        var state = new MarketState();
        Assert.True(state.Join(7));
        state.SyncMembers(ids.ToDictionary(id => id, id => id.ToUpperInvariant()));
        Assert.True(state.RefreshPost(Eight, new[] { Item() }));
        return state;
    }

    private static MarketOrder Request(MarketState state, int minute = Eight) =>
        Assert.IsType<MarketOrder>(state.NextOrder(minute, _ => true));

    private static (MarketState State, MarketOrder Order) Reservation()
    {
        var state = Open("a");
        for (int i = 0; i < 3; i++) state.RecordCleanSale("a");
        var order = Request(state);
        Assert.True(order.Reservation);
        Assert.Equal(1, order.DueDay);
        Assert.True(order.Quantity > 2);
        return (state, order);
    }

    [Fact]
    public void EarlyPlaytestPostDoesNotUnlockNormalOrdersBeforeEight()
    {
        var state = Open("a");
        int now = ClinicMemory.ToGameMinute(1, 705);
        Assert.False(state.RefreshPost(now, new[] { Item() }, manual: true));
        Assert.True(state.RefreshPost(now, new[] { Item() }, manual: true, allowEarlyPost: true));
        Assert.Equal(1, state.PostDay);
        Assert.Null(state.NextOrder(now, _ => true));
        Assert.NotNull(state.NextOrder(now, _ => true, offerImmediately: _ => true));
    }

    [Fact]
    public void ImmediateOfferAtFourAmKeepsGameDayAndRequiresAFreeBuyer()
    {
        var state = Open("a");
        int now = ClinicMemory.ToGameMinute(0, 400);
        state.NextOfferMinute = Day;
        state.Members["a"].NextOrderMinute = Day;
        for (int i = 0; i < 3; i++) state.RecordCleanSale("a");
        Assert.Null(state.NextOrder(now, _ => false, offerImmediately: _ => true));
        Assert.Null(state.NextOrder(now, _ => true, offerImmediately: _ => false));
        Assert.Empty(state.Orders);
        Assert.Equal(Day, state.NextOfferMinute);
        Assert.Equal(Day, state.Members["a"].NextOrderMinute);
        var order = Assert.IsType<MarketOrder>(state.NextOrder(now, _ => true, offerImmediately: _ => true));
        Assert.False(order.Reservation);
        Assert.Equal(0, order.DueDay);
        Assert.Equal(now, order.CreatedMinute);
        Assert.Null(state.NextOrder(now, _ => true, offerImmediately: _ => true));
        Assert.Single(state.Orders);
    }

    [Fact]
    public void NewAndOldSavesNeedOptInBeforeGroupActivity()
    {
        var state = JsonSerializer.Deserialize<MarketState>("{}")!;
        Assert.False(state.Join(6));
        state.SyncMembers(new Dictionary<string, string> { ["a"] = "Alice" });
        state.RecordCaught("a");
        Assert.False(state.RefreshPost(Eight, new[] { Item() }));
        Assert.Null(state.NextOrder(Eight, _ => true));
        Assert.Equal(50, state.Reputation);
        Assert.Empty(state.Members);
        Assert.True(state.Join(7));
        Assert.False(state.Join(8));
        Assert.False(state.RefreshPost(Eight - 1, new[] { Item() }, manual: true));
        Assert.True(state.RefreshPost(Eight, new[] { Item() }));
    }

    [Fact]
    public void RefreshEditsTheSamePostAndUpdatesStockWithoutPriceOrProductLeaks()
    {
        var state = Open("a");
        state.ShowPrices = false;
        state = Reload(state);
        Assert.False(state.ShowPrices);
        var inventory = new[] { Item(0, 55), Item(5, 60, "B"), Item(0, 70, "C") };
        Assert.False(state.RefreshPost(Eight + 1, inventory));
        Assert.Equal(40, Assert.Single(state.Listings).Price);
        Assert.Equal(0, state.AvailableStock("A"));
        Assert.Null(state.NextOrder(Eight + 1, _ => true));
        Assert.True(state.RefreshPost(Eight + 2, inventory, manual: true));
        Assert.Equal(0, state.PostDay);
        Assert.Equal(3, state.Listings.Count);
        Assert.Equal(55, state.Listings.Single(x => x.ProductId == "A").Price);
        Assert.Equal(5, state.AvailableStock("B"));
        Assert.Equal(0, state.AvailableStock("C"));
        Assert.False(state.RefreshPost(Day, inventory));
        Assert.True(state.RefreshPost(Day + Eight + 20, inventory));
        Assert.Equal(1, state.PostDay);
        Assert.Equal(new[] { "A", "B", "C" }, state.Listings.Select(item => item.ProductId));
        Assert.False(Reload(state).RefreshPost(Day + Eight + 21, inventory));
    }

    [Fact]
    public void PostedProductWaitsForStockBeforeAttractingOrders()
    {
        var state = Open("a");
        Assert.True(state.RefreshPost(Eight, new[] { Item(stock: 0, id: "B") }, manual: true));
        Assert.Equal("B", Assert.Single(state.Listings).ProductId);
        Assert.Null(state.NextOrder(Eight, _ => true));

        Assert.False(state.RefreshPost(Eight + 1, new[] { Item(stock: 4, id: "B") }));
        Assert.Equal("B", Request(state, Eight + 1).ProductId);
    }

    [Fact]
    public void MembershipFollowsNativeUnlocksAndPreservesHistory()
    {
        var state = Open("a", "b");
        state.RecordCaught("a");
        int trust = state.Members["a"].Trust;
        state.SyncMembers(new Dictionary<string, string> { ["b"] = "Bill" });
        Assert.False(state.IsMember("a"));
        state.RecordCleanSale("a");
        Assert.Equal(trust, state.Members["a"].Trust);
        Assert.Equal("b", Request(state).CustomerId);
        state.SyncMembers(new Dictionary<string, string> { ["a"] = "Alice" });
        Assert.True(state.IsMember("a"));
        Assert.Equal(trust, state.Members["a"].Trust);
        Assert.Equal("Alice", state.Members["a"].Name);
    }

    [Fact]
    public void CaughtSalesSpreadWarningsAndCleanReportsWinRegularsBack()
    {
        var state = Open("a", "b", "c");
        state.RecordSale("a", "A", 1, Eight, cut: true, caught: false, reaction: false);
        Assert.Equal(50, state.Reputation);
        state.RecordCaught("a");
        Assert.True(state.Members["a"].Warned);
        Assert.False(state.Members["a"].Lost);
        Assert.True(state.Members["b"].Trust < 50);
        int firstLoss = 50 - state.Reputation;
        state.RecordReaction("a");
        Assert.True(state.Members["a"].Lost);
        Assert.True(state.Reputation < 50 - 2 * firstLoss);
        Assert.True(state.FrequencyMultiplier() < 1);
        Assert.True(state.SizeMultiplier() < 1);
        Assert.True(state.ReferralMultiplier() < 1);
        Assert.Null(state.NextOrder(Eight, id => id == "a"));
        for (int i = 0; i < 30; i++) state.RecordCleanSale(i % 2 == 0 ? "b" : "c");
        Assert.False(state.Members["a"].Lost);
        Assert.Equal(100, state.Reputation);
        Assert.Equal(2, state.FrequencyMultiplier());
        Assert.Equal(2, state.SizeMultiplier());
        Assert.Equal(2, state.ReferralMultiplier());
        Assert.Contains(state.News, message => message.Contains("ordering again"));
    }

    [Fact]
    public void OneFriendlyCustomerCannotFarmTheWholeCity()
    {
        var state = Open("a", "b");
        for (int i = 0; i < 50; i++) state.RecordCleanSale("a");
        Assert.Equal(53, state.Reputation);
        state.RecordCleanSale("b");
        Assert.Equal(56, state.Reputation);
    }

    [Fact]
    public void RockBottomStillOffersASmallWayBack()
    {
        var state = Open("a");
        for (int i = 0; i < 10; i++) state.RecordReaction("a");
        Assert.Equal(0, state.Reputation);
        Assert.True(state.Members["a"].Lost);
        Assert.Equal(1, Request(state).Quantity);
        for (int i = 0; i < 30; i++) state.RecordCleanSale("a");
        Assert.False(state.Members["a"].Lost);
    }

    [Fact]
    public void SchedulerUsesLiveConstraintsAndPersistedCooldowns()
    {
        var state = Open("a", "b");
        state.RefreshPost(Eight, new[] { Item(), Item(1, 91, "B") }, true);
        Assert.Null(state.NextOrder(Eight, _ => false));
        Assert.Null(state.NextOrder(Eight, _ => true, (_, _) => false));
        var order = Assert.IsType<MarketOrder>(state.NextOrder(Eight, id => id == "b", (_, product) => product == "B"));
        Assert.Equal("b", order.CustomerId);
        Assert.Equal("B", order.ProductId);
        Assert.Equal(91, order.Price);
        Assert.Equal(1, order.Quantity);
        state = Reload(state);
        Assert.Null(state.NextOrder(Eight + 119, _ => true));
        var second = Request(state, Eight + 120);
        Assert.Equal("a", second.CustomerId);
        Assert.NotEqual(order.Id, second.Id);
        Assert.Null(state.NextOrder(Eight + 240, _ => true));
    }

    [Fact]
    public void ReputationChangesActualOrderSizeAndFrequency()
    {
        var neutral = Open("a", "b");
        var excellent = Open("a", "b");
        excellent.Reputation = 100;
        Assert.Equal(2 * Request(neutral).Quantity, Request(excellent).Quantity);
        Assert.Null(neutral.NextOrder(Eight + 60, _ => true));
        Assert.NotNull(excellent.NextOrder(Eight + 60, _ => true));
    }

    [Fact]
    public void AcceptingHoldsStockAndRequiresTheRightProductQuantityAndDay()
    {
        var (state, order) = Reservation();
        Assert.Equal(0, state.Reserved("A"));
        Assert.True(state.Respond(order.Id, true, Eight));
        Assert.False(state.Respond(order.Id, false, Eight));
        Assert.Equal(20 - order.Quantity, state.AvailableStock("A"));
        Assert.False(state.RecordDelivery("a", "A", order.Quantity, Eight + 5));
        state = Reload(state);
        int rep = state.Reputation;
        int evening = Day + MarketState.ReservationStart;
        Assert.False(state.RecordDelivery("a", "A", order.Quantity, evening - 1));
        Assert.False(state.RecordDelivery("a", "B", order.Quantity, evening));
        Assert.False(state.RecordDelivery("b", "A", order.Quantity, evening));
        Assert.False(state.RecordDelivery("a", "A", order.Quantity - 1, evening));
        Assert.True(state.RecordDelivery("a", "A", order.Quantity, evening));
        Assert.False(state.RecordDelivery("a", "A", order.Quantity, evening));
        Assert.Equal(0, state.Reserved("A"));
        Assert.Equal(rep + 5, state.Reputation);
        state.Advance(2 * Day);
        Assert.Equal(MarketOrderStatus.Fulfilled, Assert.Single(state.Orders).Status);
    }

    [Fact]
    public void OnlyAcceptedMissedReservationsCostReputationAndOnlyOnce()
    {
        foreach (bool? answer in new bool?[] { true, false, null })
        {
            var (state, order) = Reservation();
            int rep = state.Reputation;
            if (answer.HasValue) Assert.True(state.Respond(order.Id, answer.Value, Eight));
            state.Advance(Day + MarketState.ReservationEnd - 1);
            Assert.Equal(rep, state.Reputation);
            state.Advance(Day + MarketState.ReservationEnd);
            state = Reload(state);
            state.Advance(2 * Day + 1);
            Assert.Equal(answer == true ? rep - 8 : rep, state.Reputation);
            Assert.Equal(0, state.Reserved("A"));
            Assert.Equal(answer switch
            {
                true => MarketOrderStatus.Missed,
                false => MarketOrderStatus.Declined,
                null => MarketOrderStatus.Expired
            }, state.Orders.Single().Status);
        }
    }

    [Fact]
    public void ASecondOrderCannotSpendCommittedUnits()
    {
        var state = Open("a", "b");
        var first = Request(state);
        var second = Request(state, Eight + 120);
        state.RefreshPost(Eight + 120, new[] { Item(second.Quantity) });
        Assert.True(state.Respond(second.Id, true, Eight + 120));
        Assert.False(state.Respond(first.Id, true, Eight + 120));
        Assert.Equal(0, state.AvailableStock("A"));
        state.Advance(Day);
        Assert.Equal(50, state.Reputation);
        Assert.Equal(0, state.Reserved("A"));
    }

    [Fact]
    public void FailedTransportCanRetryWithoutDuplicatingAnAcceptedOrder()
    {
        var (state, order) = Reservation();
        Assert.True(state.DropPending(order.Id));
        Assert.Empty(state.Orders);
        var replacement = Request(state);
        Assert.NotEqual(order.Id, replacement.Id);
        Assert.True(replacement.Reservation);
        Assert.True(state.Respond(replacement.Id, true, Eight));
        Assert.False(state.DropPending(replacement.Id));
        replacement.NativeOfferMinute = Day + MarketState.ReservationStart;
        Assert.Equal(replacement.NativeOfferMinute, Assert.Single(Reload(state).Orders).NativeOfferMinute);
    }
}
