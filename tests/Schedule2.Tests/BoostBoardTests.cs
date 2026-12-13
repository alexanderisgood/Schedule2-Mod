using Schedule2.Core.Boards;
using Xunit;

namespace Schedule2.Tests;

public sealed class BoostBoardTests
{
    [Fact]
    public void BurstNeedsFreshPressAndCannotBeResetByDismount()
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
