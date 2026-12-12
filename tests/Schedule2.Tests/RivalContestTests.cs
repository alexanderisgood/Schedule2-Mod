using System.Text.Json;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public class RivalContestTests
{
    private static MarketOrder Order() => new()
    {
        Id = "group-5", CustomerId = "buyer", CreatedMinute = 100, Price = 30, Quantity = 2
    };

    private static RivalContest Contest() => new()
    {
        OrderId = "group-5", Quote = 22, ReplyBy = 120, LeaveBy = 200
    };

    [Fact]
    public void MatchKeepsTheSameOrderPendingForTheNativeOfferAndNeverRaisesThePrice()
    {
        var contest = Contest();
        var order = Order();
        Assert.False(contest.TryMatch(order, 110, 1));
        Assert.Equal(30, order.Price);
        Assert.True(contest.TryMatch(order, 110, 2));
        Assert.Equal(22, order.Price);
        Assert.Equal(MarketOrderStatus.Pending, order.Status);
        Assert.Equal("buyer", order.CustomerId);
        order.Price = 18;
        Assert.True(contest.TryMatch(order, 119, 2));
        Assert.Equal(18, order.Price);
    }

    [Fact]
    public void APassAllowsImmediateMeetupAndPersistsWithoutRerolling()
    {
        var dealer = new RivalDealer { Introduced = true, Contest = Contest() };
        var order = Order();
        Assert.False(dealer.Contest.TryMeet(order, 101));
        dealer.Contest.Passed = true;
        var restored = JsonSerializer.Deserialize<RivalDealer>(JsonSerializer.Serialize(dealer))!;
        Assert.True(restored.Introduced);
        Assert.False(restored.Contest!.TryMatch(order, 102, 2));
        Assert.Equal(MarketOrderStatus.Pending, order.Status);
        Assert.True(restored.Contest.TryMeet(order, 102));
        Assert.Equal(102, restored.Contest.MeetingMinute);
        Assert.Equal(MarketOrderStatus.Declined, order.Status);
        Assert.False(restored.Contest.TryMeet(order, 103));
    }

    [Fact]
    public void LateReplyCannotWinAndAnUnreachableMeetingDoesNotLoseAnOrder()
    {
        var order = Order();
        var contest = Contest();
        Assert.False(contest.TryMatch(order, 120, 2));
        Assert.False(contest.TryMeet(order, 200));
        Assert.Equal(MarketOrderStatus.Pending, order.Status);
        Assert.True(contest.TryMeet(order, 120));
    }

    [Fact]
    public void NeverHijackAnotherOrderOrAReservation()
    {
        var order = Order();
        var contest = Contest();
        order.Id = "new";
        Assert.False(contest.TryMatch(order, 110, 2));
        Assert.False(contest.TryMeet(order, 130));
        order.Id = contest.OrderId;
        order.Reservation = true;
        Assert.False(contest.TryMatch(order, 110, 2));
        Assert.False(contest.TryMeet(order, 130));
        var legacy = JsonSerializer.Deserialize<RivalDealer>("{\"District\":\"Westville\"}")!;
        Assert.Null(legacy.Contest);
        Assert.False(legacy.Introduced);
    }
}
