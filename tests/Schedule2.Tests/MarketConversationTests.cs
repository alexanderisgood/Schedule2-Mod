using System.Text.Json;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public class MarketConversationTests
{
    [Fact]
    public void JoinedSaveKeepsMembersAndOldNewsWhenNewMessagesArrive()
    {
        var group = JsonSerializer.Deserialize<MarketState>(
            """{"Joined":true,"GroupName":"Cali","News":["Older report"],"PostDay":3}""")!;
        group.SyncMembers(Enumerable.Range(1, 62).ToDictionary(i => i.ToString(), i => $"Buyer {i}"));
        Assert.Equal(-1, group.PostCreatedMinute);
        group.RecordReaction("23", 4470);
        group = JsonSerializer.Deserialize<MarketState>(JsonSerializer.Serialize(group))!;
        Assert.Equal("Cali", group.GroupName);
        Assert.Equal(62, group.Members.Count);
        Assert.Equal("Older report", Assert.Single(group.News.Skip(group.Messages.Count)));
        var complaint = Assert.Single(group.Messages, m => m.Sender == "Buyer 23");
        Assert.Equal(4470, complaint.Minute);
        Assert.Contains("sick", complaint.Text);
        Assert.True(group.Members["23"].Warned);
        Assert.True(group.Reputation < 45);
        for (int i = 0; i < 20; i++) group.Say(4500 + i, "Buyer 1", $"Reply {i}");
        Assert.Equal(12, group.Messages.Count);
        Assert.Equal(12, group.News.Count);
        Assert.Equal(4519, group.Messages[0].Minute);
        Assert.Equal("Reply 8", group.Messages.Last().Text);
    }

    [Fact]
    public void OnlyCustomerReviewsAppearAlongsideStock()
    {
        var group = new MarketState { Joined = true };
        group.SyncMembers(new Dictionary<string, string> { ["a"] = "Alex", ["b"] = "Sam" });
        group.Say(65, "You", "Alex, I'll hold yours for tomorrow evening.");
        group.Announce("Private offer from a rival", 67);
        group.RecordCleanSale("a", 68);
        group.RecordCaught("b", 69);
        group = JsonSerializer.Deserialize<MarketState>(JsonSerializer.Serialize(group))!;
        Assert.Equal(new[] { "Sam", "Alex" }, group.Reviews().Select(m => m.Sender));
        Assert.Contains(group.Reviews(), r => r.Text.Contains("clean"));
        Assert.Contains(group.Reviews(), r => r.Text.Contains("cut"));
    }

    [Fact]
    public void EditingStockKeepsOneMorningTimestampUntilTheNextDay()
    {
        var group = new MarketState { Joined = true };
        var stock = new[] { new MarketListing { ProductId = "a", Name = "A", Price = 40, Stock = 5 } };
        Assert.False(group.RefreshPost(59, stock));
        Assert.True(group.RefreshPost(60, stock));
        stock[0].Stock = 3;
        Assert.True(group.RefreshPost(200, stock, manual: true));
        Assert.Equal(60, group.PostCreatedMinute);
        Assert.Equal(3, group.AvailableStock("a"));
        Assert.True(group.RefreshPost(1500, Array.Empty<MarketListing>()));
        Assert.Equal(1500, group.PostCreatedMinute);
        Assert.Empty(group.Listings);
    }

    [Fact]
    public void ReputationAffectsRealRequestsAcrossTheDay()
    {
        static (int Count, int Units, float Referrals) DayAt(int reputation)
        {
            var group = new MarketState { Joined = true, Reputation = reputation };
            group.SyncMembers(Enumerable.Range(1, 62).ToDictionary(i => i.ToString(), i => $"Buyer {i}"));
            group.RefreshPost(60, new[] { new MarketListing { ProductId = "a", Price = 40, Stock = 500 } });
            for (int minute = 60; minute < 16 * 60; minute++) group.NextOrder(minute, _ => true);
            return (group.Orders.Count, group.Orders.Sum(o => o.Quantity), group.ReferralMultiplier());
        }

        var low = DayAt(0);
        var neutral = DayAt(50);
        var high = DayAt(100);
        Assert.True(high.Count > neutral.Count && neutral.Count > low.Count);
        Assert.True(high.Units / (double)high.Count > neutral.Units / (double)neutral.Count);
        Assert.True(low.Units / (double)low.Count < neutral.Units / (double)neutral.Count);
        Assert.True(high.Referrals > neutral.Referrals && neutral.Referrals > low.Referrals);
    }
}
