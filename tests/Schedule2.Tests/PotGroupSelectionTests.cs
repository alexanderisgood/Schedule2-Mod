using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public sealed class PotGroupSelectionTests
{
    private static PotGroupSelection? Group(params int[] ids) =>
        PotGroupSelection.Capture(ids.Length, ids.Select(id => (id, 42)));

    [Fact]
    public void AnIgnoredClickCanExtendAnExistingGroupWithASecondOrThirdPot()
    {
        var first = Group(-1)!;
        Assert.True(first.Unchanged(Group(-1)));
        Assert.True(first.CanAdd((2, 42)));
        var pair = Group(-1, 2)!;
        Assert.True(pair.Unchanged(Group(-1, 2)));
        Assert.True(pair.CanAdd((3, 42)));
    }

    [Fact]
    public void LeaveNativeAddRemoveClearAndReplacementAlone()
    {
        var pair = Group(1, 2)!;
        Assert.False(pair.Unchanged(Group(1, 2, 3)));
        Assert.False(pair.Unchanged(Group(2)));
        Assert.False(pair.Unchanged(Group()));
        Assert.False(pair.Unchanged(Group(1, 3)));
        Assert.False(pair.Unchanged(Group(2, 1)));
        Assert.False(pair.Unchanged(PotGroupSelection.Capture(2, new[] { (1, 8), (2, 8) })));
    }

    [Fact]
    public void NeverStartWithAMissingMixedOrInvalidSelection()
    {
        Assert.Null(Group());
        Assert.Null(Group(0));
        Assert.Null(Group(1, 0));
        Assert.Null(Group(1, 1));
        Assert.Null(PotGroupSelection.Capture(1, new[] { (1, 0) }));
        Assert.Null(PotGroupSelection.Capture(2, new[] { (1, 42) }));
        Assert.Null(PotGroupSelection.Capture(2, new[] { (1, 42), (2, 43) }));
    }

    [Theory]
    [InlineData(1, 42)]
    [InlineData(2, 42)]
    [InlineData(0, 0)]
    [InlineData(3, 43)]
    public void RejectDuplicatesUnavailableTargetsAndOtherProperties(int target, int property)
    {
        Assert.False(Group(1, 2)!.CanAdd((target, property)));
    }
}
