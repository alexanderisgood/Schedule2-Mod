using Schedule2.Core.Inventory;
using Xunit;

namespace Schedule2.Tests;

public sealed class BackpackTests
{
    [Theory]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(10)]
    public void DealerCapacityUsesTheNativeSizeBeforeSlotsAreAllocated(int count)
    {
        Assert.Equal(count * 2, CarryCapacity.DealerSlots(count, 0));
        Assert.Equal(count * 2, CarryCapacity.DealerSlots(count * 2, count * 2));
    }

    [Fact]
    public void SpeedIsRelativeToTheCurrentMovementAndOnlyWhenWorn()
    {
        Assert.Equal(16, 8 + CarryCapacity.ExtraSlots);
        Assert.Equal(.85f, CarryCapacity.Movement(1f, true));
        Assert.Equal(1.275f, CarryCapacity.Movement(1.5f, true), 5);
        Assert.Equal(1.5f, CarryCapacity.Movement(1.5f, false));
        Assert.Equal(0, CarryCapacity.Movement(0, true));
    }

    [Fact]
    public void InterruptedSnapshotNeverOverwritesTheSavedRowAndRetryCommitsOnlyOnce()
    {
        var session = Guid.NewGuid();
        var transfer = new PackTransfer();
        var text = "📦" + new string('x', 10000);
        var row = PackTransfer.Split(session, 2, text).ToArray();
        string saved = "previous";
        bool Commit(string data) { saved = data; return true; }
        Assert.False(transfer.Accept(session, row[0], Commit));
        Assert.False(transfer.Accept(session, row[^1], Commit));
        Assert.Equal("previous", saved);
        int received = row.Count(part => transfer.Accept(session, part, Commit));
        Assert.Equal(1, received);
        Assert.Equal(2, transfer.Applied);
        Assert.Equal(text, saved);
        Assert.All(row, part => Assert.False(transfer.Accept(session, part, Commit)));
        Assert.False(transfer.Accept(session, PackTransfer.Split(session, 1, "stale").Single(), Commit));
        Assert.Equal(text, saved);
    }

    [Fact]
    public void RejoinUsesNewSessionAndDoesNotAcceptOldFragments()
    {
        var session = Guid.NewGuid();
        var old = PackTransfer.Split(Guid.NewGuid(), 4, "old").Single();
        var transfer = new PackTransfer();
        Assert.False(transfer.Accept(session, old, _ => true));
        var active = PackTransfer.Split(session, 0, "new").Single();
        Assert.False(transfer.Accept(session, active, _ => false));
        Assert.Equal(-1, transfer.Applied);
        Assert.True(transfer.Accept(session, active, text => text == "new"));
        Assert.Equal(0, transfer.Applied);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, 0)]
    [InlineData(0, 33)]
    [InlineData(1, 1)]
    public void InvalidOrOversizeSnapshotsFailClosed(int index, int count)
    {
        var session = Guid.NewGuid();
        var transfer = new PackTransfer();
        var part = new PackTransfer.Part { Session = session, Count = count, Index = index, Data = "ZQ==" };
        Assert.False(transfer.Accept(session, part, _ => true));
        Assert.Equal(-1, transfer.Applied);
    }
}
