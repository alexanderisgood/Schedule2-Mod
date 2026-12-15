using Schedule2.Core.Arcade;
using Xunit;

namespace Schedule2.Tests;

public class ArcadeTests
{
    private const ArcadeItem Small = ArcadeItem.Uzi;
    private const ArcadeItem Big = ArcadeItem.Rpg;

    [Fact]
    public void GuestActionsRequireCurrentEquipmentAndFreshInputPerPlayer()
    {
        var input = new ArcadeInput();
        Assert.False(input.Accept(0, Small, true, 1));
        Assert.False(input.Accept(1, Big, true, 1));
        Assert.False(input.Accept(2, ArcadeItem.None, true, 1));
        Assert.False(input.Accept(3, Small, false, 1));
        Assert.False(input.Accept(3, Small, true, 2));
        Assert.False(input.Accept(4, Small, true, float.NaN));
        Assert.False(input.Accept(5, Small, true, float.PositiveInfinity));
        Assert.True(input.Accept(6, Small, true, 2));
        Assert.False(input.Accept(7, Small, true, 2));
        Assert.False(input.Accept(6, Small, true, 3));
        Assert.True(new ArcadeInput().Accept(1, Small, true, 2));
    }

    [Fact]
    public void GuestCannotRefreshChargeBySwitching()
    {
        var input = new ArcadeInput();
        for (int i = 1; i <= ArcadeCycle.UziCapacity; i++)
            Assert.True(input.Accept(i, Small, true, i));
        float end = ArcadeCycle.UziCapacity;
        Assert.False(input.Accept(30, Big, true, end + .5f));
        Assert.False(input.Accept(31, Small, true, end + 1));
        Assert.True(input.Accept(32, Small, true, end + ArcadeCycle.UziRecovery));
    }

    [Theory]
    [InlineData(Small, true)]
    [InlineData(Big, true)]
    [InlineData(ArcadeItem.None, true)]
    [InlineData((ArcadeItem)88, false)]
    [InlineData((ArcadeItem)(-1), false)]
    public void AvatarSnapshotIsOnlyForTheMatchingRemotePlayer(ArcadeItem item, bool valid)
    {
        var pose = new ArcadePose { Actor = 17, Item = item };
        Assert.Equal(valid, pose.Matches(17, false));
        Assert.False(pose.Matches(17, true));
        Assert.False(pose.Matches(5, false));
        Assert.False(new ArcadePose().Matches(-1, false));
    }

    [Theory]
    [InlineData(Small)]
    [InlineData(Big)]
    public void MenuClicksAndSwitchesDoNotCarryOver(ArcadeItem kind)
    {
        var cycle = new ArcadeCycle();
        Assert.False(cycle.Step(kind, 0f, true, true, true));
        Assert.False(cycle.Step(kind, .1f, true, false, true));
        Assert.True(cycle.Step(kind, 1f, true, true, true));
        Assert.False(cycle.Step(kind, 5f, false, true, true));
        Assert.False(cycle.Step(kind, 5.2f, true, false, true));
        Assert.False(cycle.Step(ArcadeItem.None, 5.3f, true, true, true));
        Assert.False(cycle.Step(kind, 6f, true, false, true));
        Assert.False(cycle.Step(kind, 6.2f, true, false, true));
        Assert.True(cycle.Step(kind, 6.5f, true, true, true));
    }

    [Fact]
    public void UziCyclesWhileHeldAndStopsOnRelease()
    {
        var cycle = new ArcadeCycle();
        cycle.Step(Small, 0, true, false, false);
        Assert.True(cycle.Step(Small, 1f, true, true, true));
        Assert.False(cycle.Step(Small, 1.01f, true, false, true));
        Assert.True(cycle.Step(Small, 1.2f, true, false, true));
        Assert.False(cycle.Step(Small, 1.3f, true, false, false));
        Assert.False(cycle.Step(Small, 2.7f, true, false, false));
        Assert.Equal((ArcadeCycle.UziCapacity - 2) / (float)ArcadeCycle.UziCapacity, cycle.Charge(Small, 2.7f));
    }

    [Fact]
    public void ChargeMeterAndPauseStayInSync()
    {
        var cycle = new ArcadeCycle();
        cycle.Step(Small, 0, true, false, false);
        for (int n = 1; n <= ArcadeCycle.UziCapacity; ++n)
            Assert.True(cycle.Step(Small, n*.2f, true, n==1, true));
        float now = ArcadeCycle.UziCapacity*.2f;
        Assert.True(cycle.Recovering(Small, now));
        Assert.InRange(cycle.Charge(Small, now), 0, .001f);
        Assert.InRange(cycle.Charge(Small, now + ArcadeCycle.UziRecovery*.5f), .499f, .501f);
        Assert.False(cycle.Step(Small, now + .9f, true, true, true));
        Assert.True(cycle.Step(Small, now + ArcadeCycle.UziRecovery, true, false, true));
        Assert.False(cycle.Recovering(Small, now + ArcadeCycle.UziRecovery));
    }

    [Fact]
    public void RpgNeedsANewPressEvenAfterRecoveryAndSwapping()
    {
        var cycle = new ArcadeCycle();
        cycle.Step(Big, 0f, true, false, false);
        Assert.True(cycle.Step(Big, .1f, true, true, true));
        cycle.Step(Small, .2f, true, false, false);
        Assert.True(cycle.Step(Small, .4f, true, true, true));
        cycle.Step(Big, .5f, true, false, false);
        Assert.True(cycle.Recovering(Big, .6f));
        Assert.False(cycle.Step(Big, .7f, true, true, true));
        Assert.False(cycle.Step(Big, 4f, true, false, true));
        Assert.True(cycle.Step(Big, 4.1f, true, true, true));
    }

    [Theory]
    [InlineData(1f / 15)]
    [InlineData(1f / 30)]
    [InlineData(1f / 60)]
    [InlineData(1f / 120)]
    [InlineData(.76f)]
    [InlineData(9f)]
    public void FireEventsStayBoundedAcrossFrameTimes(float delta)
    {
        var fire = new BurnClock();
        int total = 0;
        for (int i = 0; i < 1000; i++)
        {
            total += fire.Advance(delta);
            Assert.Equal(0, fire.Advance(0));
            Assert.InRange(total, 0, BurnClock.Ticks);
        }
        Assert.Equal(BurnClock.Ticks, total);
        Assert.Equal(BurnClock.Duration, fire.Age);
        Assert.True(fire.Finished);
    }

    [Fact]
    public void CarHasOnlyOneSecondaryEvent()
    {
        var car = new VehicleHeat();
        car.Mark(true);
        Assert.True(car.Hot);
        Assert.False(car.Advance(.13f));
        car.Mark(true);
        Assert.True(car.Advance(.25f));
        Assert.False(car.Advance(2.8f));
        car.Mark(true);
        Assert.False(car.Advance(5f));
        Assert.True(car.Finished);
    }

    [Fact]
    public void IsolatedHitsExpireInsteadOfPersistingToTheNextEncounter()
    {
        var car = new VehicleHeat();
        for (int i = 0; i < 11; ++i) car.Mark(false);
        Assert.False(car.Hot);
        Assert.False(car.Advance(3.1f));
        Assert.True(car.Finished);
        car.Mark(false);
        Assert.False(car.Hot);
        for (int i = 0; i < 11; ++i) car.Mark(false);
        Assert.True(car.Hot);
        Assert.True(car.Advance(10f));
        Assert.False(car.Advance(1f));
    }
}
