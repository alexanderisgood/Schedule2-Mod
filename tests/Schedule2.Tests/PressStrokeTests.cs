using Schedule2.Core.Lab;
using Xunit;

namespace Schedule2.Tests;

public sealed class PressStrokeTests
{
    [Fact]
    public void HeldMouseFromBeforeInteractionCannotPullTheLever()
    {
        var press = new PressStroke(10, alreadyHeld: true);
        Assert.Null(press.Step(10, true, true));
        Assert.Null(press.Step(12, false, true));
        Assert.Equal(PressPhase.AwaitRelease, press.Phase);
        Assert.Null(press.Step(13, false, false));
        Assert.Equal(PressPhase.Ready, press.Phase);
        Assert.Equal(0f, press.Pressure);
        Assert.Null(press.Step(15, true, true));
        Assert.Equal(PressPhase.Pulling, press.Phase);
    }

    [Fact]
    public void FirstPrimaryHoldWorksWithoutAnyInteractReleaseOrButtonDownEvent()
    {
        var press = new PressStroke(10);
        press.Step(10, false, true);
        Assert.Equal(PressPhase.Pulling, press.Phase);
        press.Step(11.1f, false, false);
        Assert.True(press.Step(11.6f, false, false));
    }

    [Theory]
    [InlineData(.9f, .12f)]
    [InlineData(1.44f, -.12f)]
    public void DragCanAdvanceTheLeverOrCorrectAnOvershoot(float time, float drag)
    {
        var press = StartPull();
        press.Step(time, false, true, drag: drag);
        Assert.True(press.InGreen);
        press.Step(time, false, false, drag: float.NaN);
        Assert.True(press.Step(time + .5f, false, false));
    }

    [Theory]
    [InlineData(.1f, false)]
    [InlineData(.99f, false)]
    [InlineData(1f, true)]
    [InlineData(1.15f, true)]
    [InlineData(1.30f, true)]
    [InlineData(1.31f, false)]
    [InlineData(7f, false)]
    public void ReleaseFixesTheResultAndTheCamReturnsOnce(float time, bool precise)
    {
        var press = StartPull();
        Assert.Null(press.Step(time, false, false));
        Assert.Equal(PressPhase.Returning, press.Phase);
        float pressure = press.Pressure;
        Assert.InRange(pressure, 0f, 1f);
        Assert.Equal(precise, press.InGreen);
        Assert.Null(press.Step(time + .13f, true, true));
        Assert.Equal(1f, press.Travel);
        Assert.Equal(pressure, press.Pressure);
        Assert.Equal(precise, press.Step(time + .5f, false, true));
        Assert.Equal(PressPhase.Complete, press.Phase);
        Assert.Equal(0f, press.Travel);
        Assert.Null(press.Step(time + 1, true, true));
    }

    [Theory]
    [InlineData(15)]
    [InlineData(30)]
    [InlineData(144)]
    public void PressureDependsOnElapsedTimeAtEveryFrameRate(int fps)
    {
        var press = StartPull();
        for (int frame = 1; frame < fps; frame++)
            Assert.Null(press.Step(frame / (float)fps, false, true));
        Assert.Null(press.Step(1, false, true));
        Assert.Equal(PressStroke.GreenStart, press.Pressure);
        Assert.True(press.InGreen);
        Assert.Null(press.Step(1.15f, false, false));
        Assert.True(press.Step(2, false, false));
    }

    [Fact]
    public void QuickTapStillSeatsThePressAndYieldsANormalStroke()
    {
        var press = new PressStroke(0);
        press.Step(0, false, false);
        Assert.Null(press.Step(.3f, true, false));
        Assert.Null(press.Step(.42f, false, false));
        Assert.Equal(1f, press.Travel);
        Assert.False(press.Step(1, false, false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidationAlsoCancelsDuringReturn(bool released)
    {
        var press = StartPull();
        press.Step(1.1f, false, !released);
        Assert.Null(press.Step(1.7f, false, false, valid: false));
        Assert.Equal(PressPhase.Cancelled, press.Phase);
        Assert.Null(press.Step(2, true, true));
    }

    [Fact]
    public void IdleAndStuckKeysTimeOutWithoutCommitting()
    {
        foreach (var press in new[] { new PressStroke(0), StartPull() })
        {
            Assert.Null(press.Step(PressStroke.Timeout, false, true));
            Assert.Equal(PressPhase.Cancelled, press.Phase);
            Assert.Null(press.Step(PressStroke.Timeout + 1, false, false));
        }
    }

    [Fact]
    public void ReleaseOnUpperBoundaryBeforeTimeoutCanStillFinishReturning()
    {
        var press = new PressStroke(4);
        press.Step(5, false, false);
        press.Step(17.5f, true, true);
        Assert.Null(press.Step(18.8f, false, false));
        Assert.True(press.InGreen);
        Assert.True(press.Step(19.3f, false, false));
    }

    private static PressStroke StartPull()
    {
        var press = new PressStroke(0);
        press.Step(0, false, false);
        press.Step(0, true, true);
        return press;
    }
}
