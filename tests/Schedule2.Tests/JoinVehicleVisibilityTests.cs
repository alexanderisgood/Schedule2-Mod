using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public sealed class JoinVehicleVisibilityTests
{
    private sealed class Van
    {
        public bool Destroyed;
    }

    private static JoinVehicleVisibility<Van> NewLoad() => new(van => !van.Destroyed);

    private static void FailTimedRetries(JoinVehicleVisibility<Van> load)
    {
        foreach (float now in new[] { .4f, 1.2f, 2.7f })
        {
            var change = load.TakeDue(now);
            Assert.NotNull(change);
            Assert.True(load.Reschedule(change, now));
        }
    }

    [Fact]
    public void SlowJoinGetsOneFinalAttemptWithTheLatestVisibility()
    {
        var load = NewLoad();
        var van = new Van();
        Assert.True(load.Defer(1, van, true, 0, 1));
        FailTimedRetries(load);
        Assert.False(load.HasWork);
        Assert.Null(load.TakeDue(15));
        Assert.Equal(1, load.Count);
        Assert.True(load.Defer(1, van, false, 16, 960));
        Assert.False(load.HasWork);

        load.FinishLoad(1200);
        var last = load.TakeDue(20);
        Assert.NotNull(last);
        Assert.Same(van, last.Vehicle);
        Assert.False(last.Visible);
        Assert.False(load.Reschedule(last, 20));
        Assert.Equal(0, load.Count);
        Assert.False(load.HasWork);
    }

    [Fact]
    public void WaitingForLoadDoesNotBlockOtherVehiclesAndASuccessCancelsTheRequest()
    {
        var load = NewLoad();
        load.Defer(1, new Van(), true, 0, 1);
        FailTimedRetries(load);
        load.Defer(2, new Van(), false, 4, 240);
        Assert.Null(load.TakeDue(4.2f));
        Assert.Equal(2, load.TakeDue(4.4f)?.Id);
        load.Cancel(2);
        load.Cancel(1);
        load.FinishLoad(300);
        Assert.Null(load.TakeDue(10));
        Assert.Equal(0, load.Count);
    }

    [Fact]
    public void SameFrameLoadListenersAreCoveredAndLaterGameplayIsLeftAlone()
    {
        var load = NewLoad();
        var van = new Van();
        load.FinishLoad(200);
        Assert.True(load.Defer(1, van, true, 10, 200));
        Assert.False(load.Defer(2, new Van(), true, 11, 201));
        Assert.False(load.Defer(1, van, false, 11, 201));
        Assert.Null(load.TakeDue(15));
        Assert.Equal(0, load.Count);
    }

    [Fact]
    public void NormalJoinKeepsTimedBackoffAndStopsAfterThreeFailures()
    {
        var load = NewLoad();
        load.Defer(1, new Van(), true, 0, 1);
        load.FinishLoad(2);
        Assert.Null(load.TakeDue(.3f));
        Assert.True(load.Reschedule(load.TakeDue(.4f)!, .4f));
        Assert.Null(load.TakeDue(1));
        Assert.True(load.Reschedule(load.TakeDue(1.2f)!, 1.2f));
        Assert.Null(load.TakeDue(2.5f));
        Assert.False(load.Reschedule(load.TakeDue(2.7f)!, 2.7f));
        Assert.False(load.HasWork);
        Assert.Equal(0, load.Count);
    }

    [Fact]
    public void DestroyedVansAreSkippedAndReusedIdsGetNewRequests()
    {
        var load = NewLoad();
        var removed = new Van();
        var replacement = new Van();
        load.Defer(1, removed, true, 0, 1);
        load.Defer(2, new Van { Destroyed = true }, true, 0, 1);
        removed.Destroyed = true;
        load.Defer(1, replacement, false, .2f, 2);
        Assert.Null(load.TakeDue(.4f));
        var current = load.TakeDue(.6f);
        Assert.NotNull(current);
        Assert.Same(replacement, current.Vehicle);
        Assert.False(current.Visible);
        Assert.Equal(1, load.Count);
    }

    [Fact]
    public void AReconnectCannotRescheduleOldWorkUnderTheSameId()
    {
        var first = NewLoad();
        first.Defer(1, new Van(), true, 0, 1);
        var old = first.TakeDue(1)!;
        var next = NewLoad();
        var fresh = new Van();
        next.Defer(1, fresh, false, 2, 100);
        Assert.False(next.Reschedule(old, 2));
        Assert.Same(fresh, next.TakeDue(3)?.Vehicle);
        Assert.False(next.HasWork);
    }

    [Theory]
    [InlineData("System.NullReferenceException: missing\n at LandVehicle.SetVisible(bool)", true)]
    [InlineData("NullReferenceException: missing\n at LandVehicle.SetVisible(bool)", true)]
    [InlineData("OtherException: System.NullReferenceException: missing\n at LandVehicle.SetVisible(bool)", false)]
    [InlineData("System.NullReferenceException: missing\n at LandVehicle.AlignTo()", false)]
    public void OnlyTheKnownInteropVehicleFaultIsRecoverable(string message, bool expected)
    {
        Assert.Equal(expected, JoinVehicleVisibility<Van>.MissingReference(new Il2CppInterop.Runtime.Il2CppException(message)));
        Assert.False(JoinVehicleVisibility<Van>.MissingReference(new Exception(message)));
    }
}
