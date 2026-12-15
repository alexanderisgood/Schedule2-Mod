using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public sealed class JoinReceiptTests
{
    [Fact]
    public void RetriesKeepDelayedRepliesValidOnTheSameConnection()
    {
        object connection = new();
        var first = JoinReceipt.Request(null, connection, 0, "layout");
        var retry = JoinReceipt.Request(first, connection, 0, "layout");
        Assert.Same(first, retry);
        Assert.True(retry.Accepts(connection, 0, "P" + first.Token));
        Assert.True(retry.Accepts(connection, 0, "A" + first.Token));
        Assert.False(retry.Accepts(connection, 0, "S" + first.Token));
        Assert.False(retry.Accepts(connection, 0, "A" + first.Token + "x"));
        Assert.False(retry.Accepts(new object(), 0, "A" + first.Token));
    }

    [Fact]
    public void ReusedPeerNumberAndChangedLayoutCannotReplayReceipts()
    {
        var first = JoinReceipt.Request(null, new object(), 11, "layout");
        object wrapper = new();
        Assert.Same(first, JoinReceipt.Request(first, wrapper, 11, "layout"));
        Assert.True(first.Accepts(wrapper, 11, "A" + first.Token));
        var reconnect = JoinReceipt.Request(first, wrapper, 14, "layout");
        Assert.NotEqual(first.Token, reconnect.Token);
        Assert.False(reconnect.Accepts(wrapper, 14, "A" + first.Token));
        var change = JoinReceipt.Request(reconnect, wrapper, 14, "other");
        Assert.False(change.Accepts(wrapper, 14, "A" + reconnect.Token));
    }
}
