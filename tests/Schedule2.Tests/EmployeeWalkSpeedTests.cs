using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public sealed class EmployeeWalkSpeedTests
{
    [Theory]
    [InlineData(1f, 1.3f)]
    [InlineData(2f, 2.6f)]
    [InlineData(2.5f, 3.25f)]
    [InlineData(3f, 3.9f)]
    [InlineData(4f, 5.2f)]
    public void UsesEachWorkersOriginalSpeedAndOnlyRevertsItsOwnChange(float original, float expected)
    {
        Assert.True(EmployeeWalkSpeed.TryCreate(original, out var pace));
        Assert.Equal(original, pace.Original);
        Assert.Equal(expected, pace.Applied, 5);
        Assert.True(pace.CanRestore(pace.Applied));
        Assert.False(pace.CanRestore(original));
        Assert.False(pace.CanRestore(pace.Applied + .1f));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(float.MaxValue)]
    public void LeavesUninitializedAndInvalidSpeedsAlone(float speed) =>
        Assert.False(EmployeeWalkSpeed.TryCreate(speed, out _));
}
