using Schedule2.Core.Lab;
using Xunit;

namespace Schedule2.Tests;

public sealed class MixerClockTests
{
    [Theory]
    [InlineData(20, 25, 100)]
    [InlineData(20, 1, 20)]
    [InlineData(10, 3, 30)]
    [InlineData(1, 0, 1)]
    [InlineData(20, int.MaxValue, 100)]
    public void UsesOnlyThisStepsPairsAndBoundsBadStationValues(int pairs, int rate, int minutes) =>
        Assert.Equal(minutes, MixerClock.Duration(pairs, rate));

    [Theory]
    [InlineData(500, 20)]
    [InlineData(12, 12)]
    [InlineData(0, 0)]
    [InlineData(-30, 0)]
    public void RepairsOldJobsToAtMostOnePassWithoutResettingProgress(int offset, int expected)
    {
        const int now = 5531;
        Assert.Equal(expected, MixerClock.Remaining(now, now + offset, MixerClock.Duration(20, 1), null));
    }

    [Fact]
    public void RewindAndRepeatedMinuteEventsCannotExtendOrDoubleTickABatch()
    {
        int deadline = MixerClock.Deadline(1000, 20);
        int left = MixerClock.Remaining(1013, deadline, 20, 20);
        Assert.Equal(7, left);
        int after = MixerClock.Remaining(520, deadline, 20, left);
        Assert.Equal(7, after);
        deadline = MixerClock.Deadline(520, after);
        Assert.Equal(7, MixerClock.Remaining(520, deadline, 20, after));
        Assert.Equal(1, MixerClock.Remaining(526, deadline, 20, after));
        Assert.Equal(0, MixerClock.Remaining(527, deadline, 20, after));
        Assert.Equal(0, MixerClock.Remaining(519, deadline, 20, 0));
    }

    [Fact]
    public void SkipPastTheEndAndOverflowStayBounded()
    {
        Assert.Equal(0, MixerClock.Remaining(2000, 1550, 100, 40));
        Assert.Equal(20, MixerClock.Remaining(-10, int.MaxValue, 20, null));
        Assert.Equal(int.MaxValue, MixerClock.Deadline(int.MaxValue - 1, 20));
    }
}
