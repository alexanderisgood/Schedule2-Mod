using System.Text.Json;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public sealed class GroupFeedTests
{
    private static MarketState Host()
    {
        var group = new MarketState { GroupName = "Cali talk", Joined = true, Reputation = 68 };
        group.Members.Add("buyer", new MarketMember { Name = "Private name", Unlocked = true });
        group.Members.Add("former", new MarketMember { Unlocked = true, Lost = true });
        group.RefreshPost(65, new[] { new MarketListing
            { ProductId = "private-id", Name = "Purple", Stock = 12, Price = 171 } });
        group.Orders.Add(new MarketOrder { CustomerId = "buyer", ProductId = "private-id", Quantity = 3,
            Status = MarketOrderStatus.Accepted });
        group.Say(71, "Customer", "Review");
        group.Announce("Private news", 73);
        return group;
    }

    [Fact]
    public void HostFeedHidesPrivateStateAndUsesAvailableStock()
    {
        var group = Host();
        var view = GroupFeed.Capture(group, 0);
        Assert.Equal("Cali talk", view.GroupName);
        Assert.Equal(1, view.MemberCount);
        Assert.Equal(68, view.Reputation);
        Assert.True(view.Posted);
        Assert.Equal(9, Assert.Single(view.Listings).Available);
        Assert.Equal(171, view.Listings[0].Price);
        Assert.Equal("Review", Assert.Single(view.Reviews).Text);
        var json = JsonSerializer.Serialize(view);
        Assert.DoesNotContain("private-id", json);
        Assert.DoesNotContain("Private", json);
        group.ShowPrices = false;
        group.Listings[0].Stock = 1;
        var update = GroupFeed.Capture(group, 0);
        Assert.Equal(9, view.Listings[0].Available);
        Assert.Equal(0, update.Listings[0].Available);
        Assert.False(update.ShowPrices);
        Assert.Equal(0, update.Listings[0].Price);
        Assert.Equal(171, group.Listings[0].Price);
    }

    [Fact]
    public void ChangeOfDayAndUnjoinedGroupCannotExposeYesterdayStock()
    {
        var group = Host();
        var tomorrow = GroupFeed.Capture(group, 1);
        Assert.False(tomorrow.Posted);
        Assert.Empty(tomorrow.Listings);
        Assert.Single(tomorrow.Reviews);
        group.Joined = false;
        var closed = GroupFeed.Capture(group, 0);
        Assert.False(closed.Joined);
        Assert.Empty(closed.Listings);
        Assert.Empty(closed.Reviews);
        Assert.Empty(closed.GroupName);
    }

    [Fact]
    public void LargeConversationReassemblesOnceDespiteReorderingAndDuplicateParts()
    {
        var transfer = new GroupTransfer();
        string text = new string('a', 2699) + "🍇" + new string('ë', 3000);
        var blocks = GroupTransfer.Split(transfer.Ticket, text).Reverse().ToList();
        Assert.True(blocks.Count > 2);
        Assert.All(blocks, p => Assert.True(JsonSerializer.Serialize(p).Length + 1 <= BatchTransfer.MaxLength));
        foreach (var part in blocks.SkipLast(1))
        {
            Assert.Null(transfer.Receive(part));
            Assert.Null(transfer.Receive(part));
        }
        Assert.Equal(text, transfer.Receive(blocks.Last()));
        Assert.Null(transfer.Receive(blocks.Last()));
    }

    [Fact]
    public void StaleOversizedAndCorruptRepliesAreIgnored()
    {
        var request = new GroupTransfer();
        var part = GroupTransfer.Split(new GroupTransfer().Ticket, "stale").Single();
        Assert.Null(request.Receive(part));
        part.Ticket = request.Ticket;
        part.Count = int.MaxValue;
        Assert.Null(request.Receive(part));
        part.Count = 2;
        Assert.Null(request.Receive(part));
        part.Index = 2;
        Assert.Null(request.Receive(part));
        Assert.Equal("current", request.Receive(GroupTransfer.Split(request.Ticket, "current").Single()));
    }

    [Fact]
    public void OnePaidDealTakesOnePercentagePointAcrossAllStacksAndProducts()
    {
        var sale = new SaleContents();
        Assert.Equal(0, sale.InfluenceChange(.7f, 50));
        sale.Add("first", 1);
        Assert.Equal(.69f, .7f + sale.InfluenceChange(.7f, 50), 5);
        sale.Add("first", 10);
        sale.Add("second", 20);
        Assert.Equal(-.01f, sale.InfluenceChange(.7f, 500));
        Assert.Equal(-.004f, sale.InfluenceChange(.004f, 500));
        Assert.Equal(0, sale.InfluenceChange(0, 500));
        Assert.Equal(0, sale.InfluenceChange(float.NaN, 100));
        Assert.Equal(0, sale.InfluenceChange(.7f, 0));
        Assert.Equal(0, sale.InfluenceChange(.7f, float.NaN));
    }
}
