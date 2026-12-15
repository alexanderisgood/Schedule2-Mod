using Schedule2.Core.Coop;
using Xunit;

namespace Schedule2.Tests;

public sealed class CoopMessageTests
{
    // FishNet compares connections by client number, including after reuse.
    private sealed class Connection(int number, int pointer)
    {
        public int ClientId { get; } = number;
        public IntPtr Pointer { get; } = new(pointer);
        public override bool Equals(object? obj) => obj is Connection other && other.ClientId == ClientId;
        public override int GetHashCode() => ClientId;
    }

    [Fact]
    public void QueuedRequestsStayWithTheirOriginalGuestBeforeAndAfterPlayerSpawn()
    {
        var first = new Connection(4, 100);
        var other = new Connection(5, 200);
        var replacement = new Connection(4, 300);
        var queue = new Queue<CoopMessage>();
        queue.Enqueue(new(4, first, "Rold"));
        queue.Enqueue(new(5, other, "L0"));
        queue.Enqueue(new(4, first, "Cold"));
        queue.Enqueue(new(4, replacement, "Rnew"));

        object? Live(int? peer) => peer switch { 4 => new Connection(4, 300), 5 => other, _ => null };
        Assert.Equal(new[] { "L0", "Rnew" }, queue.Where(m => m.IsCurrent(true, Live)).Select(m => m.Text));
        Assert.False(queue.Peek().IsCurrent(true, _ => null));
        Assert.False(queue.Peek().IsCurrent(false, _ => first));
    }

    [Fact]
    public void GuestDropsRepliesOnDisconnectReconnectOrChangeToHost()
    {
        var connection = new Connection(4, 0);
        var reply = new CoopMessage(null, connection, "Cresponse");
        Assert.True(reply.IsCurrent(false, peer => peer == null ? connection : null));
        Assert.False(reply.IsCurrent(false, _ => null));
        Assert.False(reply.IsCurrent(false, _ => new Connection(4, 0)));
        Assert.False(reply.IsCurrent(true, _ => connection));
    }
}
