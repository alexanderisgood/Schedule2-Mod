using Schedule2.Core.Inventory;
using Xunit;

namespace Schedule2.Tests;

public sealed class BackpackTests
{
    private sealed record ItemInstance(string? ID);
    private sealed record CashInstance(string ID);

    [Fact]
    public void OnlyOrdinaryItemsUseQuantityBasedBackpackTransfers()
    {
        Assert.False(CarryCapacity.CanPack(new ItemInstance("cash")));
        Assert.False(CarryCapacity.CanPack(new ItemInstance("CASH")));
        Assert.False(CarryCapacity.CanPack(new CashInstance("other_money")));
        Assert.False(CarryCapacity.CanPack(new ItemInstance(null)));
        Assert.False(CarryCapacity.CanPack(new object()));
        Assert.False(CarryCapacity.CanPack(null));
        Assert.True(CarryCapacity.CanPack(new ItemInstance("cashregister")));
        Assert.True(CarryCapacity.CanPack(new ItemInstance("soil")));
    }

    [Theory]
    [InlineData(5, 0, 5, 10)]
    [InlineData(0, 5, 5, 10)]
    [InlineData(0, 0, 5, 10)]
    [InlineData(8, 0, 0, 16)]
    [InlineData(10, 5, 13, 20)]
    [InlineData(5, 0, 10, 10)]
    [InlineData(5, 0, 12, 12)]
    [InlineData(0, 0, 0, 0)]
    public void DealersRetainLoadedItemsAndGrowOnlyOnce(int configured, int data, int actual, int expected)
    {
        var inventory = Enumerable.Range(1, actual).ToList();
        var prior = inventory.ToArray();
        var plan = new DealerCapacity(configured, data, actual);
        for (int i = 0; i < 3; i++) plan.Fill(() => inventory.Count, () => inventory.Add(0));
        Assert.Equal(expected, inventory.Count);
        Assert.Equal(prior, inventory.Take(actual));
        Assert.All(inventory.Skip(actual), slot => Assert.Equal(0, slot));
    }

    [Fact]
    public void DealerSlotRegistrationStopsIfTheGameDoesNotAttachASlot()
    {
        var plan = new DealerCapacity(5, 0, 5);
        Assert.Throws<InvalidOperationException>(() => plan.Fill(() => 5, () => { }));
        int total = 5;
        plan.Fill(() => total, () => total++);
        Assert.Equal(10, total);
        total = 5;
        plan.Fill(() => total, () => total++);
        Assert.Equal(10, total);
    }

    private sealed class WrappedSlot(int id)
    {
        public IntPtr Pointer => (IntPtr)id;
    }

    [Fact]
    public void VanToPackAndPackToShelfUseOnlyTheOpenContainer()
    {
        var bar = new[] { new WrappedSlot(1), new WrappedSlot(2) };
        var pack = new[] { new WrappedSlot(3), new WrappedSlot(4) };
        var van = new[] { new WrappedSlot(5) };
        var shelf = new[] { new WrappedSlot(6), new WrappedSlot(7) };
        Assert.Equal(pack.Concat(bar), QuickMoveTargets.StorageRoute(new WrappedSlot(5), van, bar, pack, true));
        Assert.Same(shelf, QuickMoveTargets.StorageRoute(new WrappedSlot(4), shelf, bar, pack, true));
        Assert.Same(shelf, QuickMoveTargets.StorageRoute(pack[0], shelf, bar, pack, false));
        Assert.Null(QuickMoveTargets.StorageRoute(van[0], shelf, bar, pack, true));
        Assert.Null(QuickMoveTargets.StorageRoute(shelf[0], shelf, bar, pack, false));
        Assert.Null(QuickMoveTargets.StorageRoute(bar[1], shelf, bar, pack, true));
        Assert.Null(QuickMoveTargets.StorageRoute(pack[0], Array.Empty<object>(), bar, pack, true));
        Assert.Null(QuickMoveTargets.StorageRoute(pack[0], bar, bar, pack, true));
        Assert.Null(QuickMoveTargets.StorageRoute(pack[0], pack, bar, pack, true));
    }

    [Fact]
    public void QuickMoveRecognisesAFilteredHotbarThroughDifferentNativeWrappers()
    {
        var bar = Enumerable.Range(1, 8).Select(i => new WrappedSlot(i)).ToArray();
        var pack = Enumerable.Range(9, 8).Select(i => new WrappedSlot(i)).ToArray();
        object[] original = { new WrappedSlot(6), new WrappedSlot(9) };
        var expanded = QuickMoveTargets.Expand(original, bar, pack)!;
        Assert.Equal(2, original.Length);
        Assert.Equal(9, expanded.Count);
        Assert.Same(original[0], expanded[0]);
        Assert.Same(original[1], expanded[1]);
        Assert.Same(pack[7], expanded[^1]);
        Assert.Null(QuickMoveTargets.Expand(expanded, bar, pack));
        Assert.Null(QuickMoveTargets.Expand(new object[] { new WrappedSlot(42) }, bar, pack));
        Assert.Null(QuickMoveTargets.Expand(new object[] { new WrappedSlot(0) },
            new[] { new WrappedSlot(0) }, pack));
    }

    [Theory]
    [InlineData(20, 0, 0, 0)]
    [InlineData(18, 19, 0, 0)]
    [InlineData(20, 19, 19, 12)]
    [InlineData(20, 20, 20, 20)]
    public void QuickMoveRespectsAvailableSpaceAndKeepsRemainder(int lastBar, int first, int rest, int expected)
    {
        var hotbar = Enumerable.Range(0, 8).Select(i => new[] { i == 7 ? lastBar : 20 }).ToArray();
        var pack = Enumerable.Range(0, 8).Select(i => new[] { i == 0 ? first : rest }).ToArray();
        var targets = QuickMoveTargets.Expand(hotbar, hotbar, pack)!;
        int source = 20, before = targets.Cast<int[]>().Sum(s => s[0]);
        foreach (var slot in targets.Cast<int[]>())
        {
            int amount = Math.Min(source, 20 - slot[0]);
            slot[0] += amount;
            source -= amount;
        }
        Assert.Equal(before + 20, targets.Cast<int[]>().Sum(s => s[0]) + source);
        Assert.Equal(expected, source);
        Assert.Equal(20, hotbar[^1][0]);
        Assert.Equal(20, pack[0][0]);
        if (first == 19 && rest == 0) Assert.Equal(17, pack[1][0]);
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
