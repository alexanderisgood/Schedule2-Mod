using Schedule2.Core.Boards;
using Xunit;

namespace Schedule2.Tests;

public sealed class BoostBoardTests
{
    [Theory]
    [InlineData(BoardMount.Gold, BoardMount.Afterburner, true)]
    [InlineData(null, BoardMount.Afterburner, true)]
    [InlineData(BoardMount.Afterburner, null, true)]
    [InlineData(BoardMount.Gold, BoardMount.Gold, false)]
    [InlineData(BoardMount.Gold, null, false)]
    [InlineData("woodenskateboard", BoardMount.Afterburner, false)]
    public void LocalSelectionIdentifiesTheRiddenBoard(string? spawned, string? selected, bool expected)
    {
        Assert.Equal(expected, new BoardMount().Matches(spawned, selected, 1));
    }

    [Theory]
    [InlineData(BoardMount.Gold, BoardMount.Gold, true)]
    [InlineData(null, null, true)]
    [InlineData(BoardMount.Gold, null, true)]
    [InlineData("woodenskateboard", null, false)]
    public void ExactHandLinkSurvivesDelayedNetworkMount(string? spawned, string? selected, bool expected)
    {
        var mount = new BoardMount();
        mount.Observe(BoardMount.Afterburner, 1);
        Assert.Equal(expected, mount.Matches(spawned, selected, 5, linkedHand: true));
        Assert.False(mount.Matches(spawned, selected, 5, linkedHand: false));
    }

    [Theory]
    [InlineData(false, 0, 7, true, true)]     // host-owned board, guest rider
    [InlineData(false, -1, 7, true, true)]    // rider link before spawn ownership
    [InlineData(true, 0, 0, false, false)]    // actual rider changed
    [InlineData(false, 7, 7, false, false)]   // local connection is not riding
    [InlineData(false, 7, 7, null, true)]
    [InlineData(false, -1, -1, null, false)]
    [InlineData(false, 0, 7, null, false)]
    [InlineData(true, -1, -1, null, true)]
    public void NativeRiderTakesPrecedenceOverOwnership(bool owner, int board, int player,
        bool? riderMatches, bool expected)
    {
        Assert.Equal(expected, BoardMount.LocalControl(owner, board, player, riderMatches));
    }

    [Fact]
    public void MountCanClearTheHandButCannotReuseAnOldSelection()
    {
        var mount = new BoardMount();
        mount.Observe(BoardMount.Afterburner, 1);
        mount.Observe(null, 1.1f);
        Assert.True(mount.Matches(BoardMount.Gold, null, 1.2f));
        Assert.False(mount.Matches(BoardMount.Gold, BoardMount.Gold, 1.2f));
        Assert.False(mount.Matches(BoardMount.Gold, null, 1.8f));
        mount.Observe(BoardMount.Afterburner, 2);
        mount.Observe(BoardMount.Gold, 2.1f);
        Assert.False(mount.Matches(BoardMount.Gold, null, 2.2f));
        mount.Observe(BoardMount.Afterburner, 3);
        mount.Clear();
        Assert.False(mount.Matches(BoardMount.Gold, null, 3.1f));
    }

    [Fact]
    public void TappedBurstCannotBeResetByDismount()
    {
        var drive = new BoostDrive();
        drive.Step(0, true, true, true, false, false, false);
        Assert.Equal(JetMode.Forward, drive.Mode);
        Assert.Equal(0f, drive.Charge(0));
        drive.Step(BoostDrive.Burn, true, true, false, false, false, false);
        Assert.Equal(JetMode.Coasting, drive.Mode);
        drive.Dismount();
        drive.Step(BoostDrive.Recharge / 2, true, true, true, false, false, false);
        Assert.Equal(.5f, drive.Charge(BoostDrive.Recharge / 2));
        Assert.Equal(JetMode.Coasting, drive.Mode);
        drive.Step(BoostDrive.Recharge, true, true, false, false, false, false);
        Assert.Equal(JetMode.Coasting, drive.Mode);
        drive.Step(BoostDrive.Recharge + .1f, true, true, true, false, false, false);
        Assert.Equal(JetMode.Forward, drive.Mode);
        drive.Step(BoostDrive.Recharge + .2f, true, true, false, false, false, true);
        Assert.Equal(JetMode.Coasting, drive.Mode);
    }

    [Fact]
    public void HoldingShiftRepeatsShortBurstsWithOneSecondBetweenThem()
    {
        var drive = new BoostDrive();
        void Hold(float now, bool press = false) =>
            drive.Step(now, true, true, press, false, false, false, shiftHeld: true);
        Hold(0, true);
        Hold(.59f);
        Assert.Equal(JetMode.Forward, drive.Mode);
        Hold(.60f);
        Assert.Equal(JetMode.Coasting, drive.Mode);
        Hold(1.59f, true);
        Assert.Equal(JetMode.Coasting, drive.Mode);
        Hold(1.60f);
        Assert.Equal(JetMode.Forward, drive.Mode);
        Hold(2.21f);
        Assert.Equal(JetMode.Coasting, drive.Mode);
        Hold(3.21f);
        Assert.Equal(JetMode.Forward, drive.Mode);
    }

    [Fact]
    public void BrakeMenuAndDismountDisarmHeldShift()
    {
        var drive = new BoostDrive();
        void Hold(float now, bool press = false, bool brake = false, bool enabled = true) =>
            drive.Step(now, enabled, true, press, false, false, brake, shiftHeld: true);
        Hold(0, true);
        Hold(.1f, brake: true);
        Hold(2);
        Assert.Equal(JetMode.Coasting, drive.Mode);
        Hold(2.1f, true);
        Hold(2.2f, enabled: false);
        Hold(5);
        Assert.Equal(JetMode.Coasting, drive.Mode);
        Hold(5.1f, true);
        drive.Dismount();
        Hold(7);
        Assert.Equal(JetMode.Coasting, drive.Mode);
    }

    [Fact]
    public void JumpCanStartBetweenBurstsAndHasAnIndependentCooldown()
    {
        var drive = new BoostDrive();
        drive.Step(0, true, true, true, false, false, false, true);
        drive.Step(.9f, true, true, false, true, true, false, true);
        Assert.Equal(JetMode.Tilting, drive.Mode);
        drive.Step(1.3f, true, false, false, false, true, false, true);
        Assert.True(drive.TakeLaunch());
        Assert.True(drive.JumpGauge);
        drive.Step(1.8f, true, false, false, false, false, false, true);
            Assert.Equal(JetMode.Forward, drive.Mode);
        drive.Step(2f, true, true, false, false, false, false, true);
        Assert.Equal(JetMode.Forward, drive.Mode);
        Assert.False(drive.JumpGauge);
        drive.Step(2.1f, true, true, false, true, true, false);
        drive.Step(2.5f, true, true, false, false, true, false);
        Assert.False(drive.TakeLaunch());
        drive.Dismount();
        drive.Step(3f, true, true, false, true, true, false);
        drive.Step(3.5f, true, true, false, false, true, false);
        Assert.False(drive.TakeLaunch());
        drive.Step(4.4f, true, true, false, true, true, false);
        drive.Step(4.8f, true, true, false, false, true, false);
        Assert.True(drive.TakeLaunch());
    }

    [Fact]
    public void MidairTapAfterTakeoffRedirectsTheJetsWithoutGrantingAnotherLaunch()
    {
        var drive = new BoostDrive();
        drive.Step(0, true, true, false, true, true, false);
        drive.Step(.4f, true, false, false, false, true, false);
        Assert.True(drive.TakeLaunch());
        drive.Step(.5f, true, false, true, false, false, false);
        Assert.Equal(JetMode.Forward, drive.Mode);
        Assert.Equal(0f, drive.Tilt);
        Assert.True(drive.Airborne);
        Assert.False(drive.JumpGauge);
        Assert.False(drive.TakeLaunch());
        drive.Step(1.25f, true, false, true, false, false, false);
        Assert.Equal(JetMode.Coasting, drive.Mode);
        drive.Step(1.5f, true, true, true, false, false, false);
        Assert.Equal(JetMode.Coasting, drive.Mode);
        drive.Step(2.2f, true, true, true, false, false, false);
        Assert.Equal(JetMode.Forward, drive.Mode);
    }

    [Fact]
    public void RidingOffAnEdgeAllowsBurstsButNotAFreeRocketJump()
    {
        var drive = new BoostDrive();
        drive.Step(0, true, false, true, true, true, false, true);
        Assert.Equal(JetMode.Forward, drive.Mode);
        drive.Step(.8f, true, false, false, false, true, false, true);
        Assert.Equal(JetMode.Coasting, drive.Mode);
        Assert.False(drive.TakeLaunch());
        drive.Step(1.7f, true, false, false, false, false, false, true);
        Assert.Equal(JetMode.Forward, drive.Mode);
        drive.Step(1.8f, true, false, false, false, false, true, true);
        drive.Step(4, true, false, false, false, false, false, true);
        Assert.Equal(JetMode.Coasting, drive.Mode);
    }

    [Fact]
    public void TapLeavesNativeJumpAndFullCharge()
    {
        var drive = new BoostDrive();
        drive.Step(0, true, true, false, true, true, false);
        drive.Step(BoostDrive.Hold / 2, true, false, false, false, true, false);
        Assert.Equal(.5f, drive.Tilt);
        drive.Step(.2f, true, false, false, false, false, false);
        Assert.False(drive.TakeLaunch());
        Assert.Equal(JetMode.Coasting, drive.Mode);
        Assert.Equal(1f, drive.Charge(.2f));
    }

    [Fact]
    public void HoldCanRedirectBurstButCannotDoubleJumpOrRepeatOnLanding()
    {
        var drive = new BoostDrive();
        drive.Step(0, true, true, true, false, false, false);
        drive.Step(.1f, true, true, false, true, true, false);
        drive.Step(.5f, true, false, false, false, true, false);
        Assert.True(drive.TakeLaunch());
        Assert.False(drive.TakeLaunch());
        Assert.Equal(1f, drive.Tilt);
        Assert.True(drive.Airborne);
        Assert.Equal(JetMode.Lifting, drive.Mode);
        drive.Step(4, true, false, false, true, true, false);
        drive.Step(4.5f, true, false, false, false, true, false);
        Assert.False(drive.TakeLaunch());
        drive.Step(5, true, true, false, false, true, false);
        Assert.False(drive.Airborne);
        Assert.False(drive.TakeLaunch());
        drive.Step(6, true, true, false, true, true, false);
        drive.Step(6.5f, true, true, false, false, true, false);
        Assert.True(drive.TakeLaunch());
    }

    [Fact]
    public void BlockedInputDiscardsQueuedThrust()
    {
        var drive = new BoostDrive();
        drive.Step(0, false, true, true, true, true, false);
        drive.Step(1, true, true, false, false, true, false);
        Assert.Equal(JetMode.Coasting, drive.Mode);
        drive.Step(2, true, true, false, true, true, false);
        drive.Step(2.5f, true, true, false, false, true, false);
        drive.Step(2.6f, false, true, false, false, true, false);
        Assert.False(drive.TakeLaunch());
        Assert.Equal(JetMode.Coasting, drive.Mode);
    }

    [Theory]
    [InlineData(.01f)]
    [InlineData(.02f)]
    [InlineData(.05f)]
    public void AccelerationIsBoundedAtDifferentPhysicsRates(float dt)
    {
        float speed = 0;
        const float drift = 4;
        for (int i = 0; i < 300; ++i)
            speed += BoostDrive.Thrust(speed, drift, false, dt);
        Assert.Equal(BoostDrive.Cruise, MathF.Sqrt(speed * speed + drift * drift), 3);
        Assert.True(BoostDrive.Cruise > 32 / 3.6f);
        for (int i = 0; i < 100; ++i)
            speed += BoostDrive.Thrust(speed, drift, true, dt);
        Assert.Equal(BoostDrive.Limit, MathF.Sqrt(speed * speed + drift * drift), 3);
        Assert.Equal(0f, BoostDrive.Thrust(speed, drift, false, dt));
    }
}
