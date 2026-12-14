using Schedule2.Core.Performance;
using Xunit;

namespace Schedule2.Tests;

public sealed class FrameWindowTests
{
    [Fact]
    public void DeferredWorkGetsAnotherChanceOnTheNextFrame()
    {
        var window = new FrameWindow();
        window.Record(FrameArea.Coop, .65);
        Assert.False(window.Busy);
        window.Record(FrameArea.Bunker, .4);
        Assert.True(window.Busy);
        window.Advance(16, false, out _);
        Assert.False(window.Busy);
        window.Record(FrameArea.Discovery, 0);
        Assert.True(window.Busy);
        window.Reset();
        Assert.False(window.Busy);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(40)]
    public void SteadyFrameRatesAreNotHitches(int ms)
    {
        var window = new FrameWindow();
        FrameReport report = default;
        for (int i = 1; i <= 20000 / ms; i++)
            Assert.Equal(i == 20000 / ms, window.Advance(ms, false, out report));
        Assert.Equal(0, report.Hitches);
        Assert.Equal(ms, report.WorstGapMs);
        Assert.Equal(FrameArea.None, report.PeakSection);
        for (int i = 0; i < 60000 / ms; i++) Assert.False(window.Advance(ms, false, out _));
    }

    [Fact]
    public void OneSecondPatternMatchesOnlyWorkDuringTheSlowIntervals()
    {
        var window = new FrameWindow();
        FrameReport report = default;
        for (int second = 0; second < 20; second++)
        {
            window.Record(FrameArea.Phone, 9);
            for (int i = 0; i < 95; i++) Assert.False(window.Advance(10, true, out _));
            window.Record(FrameArea.MarketCommit, 2);
            window.Record(FrameArea.Discovery, 1);
            window.Record(FrameArea.MarketCommit, 6);
            Assert.Equal(second == 19, window.Advance(50, second % 2 == 0, out report));
        }
        Assert.Equal(20, report.Hitches);
        Assert.Equal(19, report.OneSecondIntervals);
        Assert.Equal(20, report.SlowWithTick);
        Assert.Equal(10, report.SlowWithGc);
        Assert.Equal(50, report.WorstGapMs);
        Assert.Equal(9, report.TrackedAtWorstMs);
        Assert.Equal(8, report.PeakSectionMs);
        Assert.Equal(FrameArea.MarketCommit, report.PeakSection);
    }

    [Fact]
    public void AdjacentFramesCountAsOneEventAndASuspensionStartsAFreshWindow()
    {
        var window = new FrameWindow();
        window.Advance(10, false, out _);
        window.Record(FrameArea.MarketScan, 300);
        window.Advance(310, true, out _);
        window.Record(FrameArea.Gameplay, 12);
        Assert.False(window.Advance(5000, false, out _));
        for (int i = 0; i < 1990; i++) window.Advance(10, false, out _);
        Assert.False(window.Advance(40, false, out _));
        Assert.True(window.Advance(60, false, out var report));
        Assert.Equal(1, report.Hitches);
        Assert.Equal(0, report.SlowWithGc);
        Assert.Equal(60, report.WorstGapMs);
        Assert.Equal(0, report.TrackedAtWorstMs);
        Assert.Equal(FrameArea.None, report.PeakSection);
    }

    [Fact]
    public void RepeatedReportsAreLimitedToOnePerMinuteAndResetAcrossSaves()
    {
        var window = new FrameWindow();
        int reports = 0;
        for (int i = 1; i <= 80; i++)
        {
            for (int j = 0; j < 95; j++) Assert.False(window.Advance(10, false, out _));
            if (window.Advance(50, false, out var report))
            {
                reports++;
                Assert.True(i is 20 or 80);
                Assert.Equal(i == 20 ? 20 : 60, report.Hitches);
            }
        }
        Assert.Equal(2, reports);
        window.Record(FrameArea.Coop, 25);
        window.Reset();
        for (int i = 0; i < 1999; i++) Assert.False(window.Advance(10, false, out _));
        Assert.True(window.Advance(10, false, out var final));
        Assert.Equal(0, final.Hitches);
        Assert.Equal(0, final.TrackedAtWorstMs);
    }

    [Fact]
    public void SteadySamplingNeedsNoManagedAllocations()
    {
        var window = new FrameWindow();
        void Simulate()
        {
            for (int i = 0; i < 10000; i++)
            {
                window.Record(FrameArea.Gameplay, .15);
                window.Record(FrameArea.Phone, .1);
                window.Advance(i % 100 == 99 ? 48 : 10, false, out _);
            }
        }
        Simulate();
        long before = GC.GetAllocatedBytesForCurrentThread();
        Simulate();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    }
}
