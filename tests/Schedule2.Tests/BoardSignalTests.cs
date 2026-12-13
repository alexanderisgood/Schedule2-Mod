using Schedule2.Core.Boards;
using Xunit;

namespace Schedule2.Tests;

public sealed class BoardSignalTests
{
    [Theory]
    [InlineData(300, 10, false, true, 7, 7, false, true)] // authenticated guest
    [InlineData(300, 10, false, false, 7, 7, false, true)] // spawn before rider link
    [InlineData(300, 10, false, false, -1, -1, true, true)] // host relay with private owner IDs
    [InlineData(300, 10, false, false, -1, 7, false, false)] // unverified guest
    [InlineData(300, 10, false, true, 8, 7, true, false)] // conflicting owner
    [InlineData(300, 10, true, true, 7, 7, true, false)] // local board
    [InlineData(301, 10, false, true, 7, 7, true, false)] // real gold re-equipped
    [InlineData(300, 11, false, true, 7, 7, false, false)] // forged rider
    public void MountRequiresExactSpawnAndRemoteRider(int board, int rider, bool local, bool linked,
        int owner, int connection, bool fromHost, bool accepted)
    {
        var signal = new BoardSignal { Board = 300, Rider = 10 };
        Assert.Equal(accepted, signal.MatchesMount(board, rider, local, linked, owner, connection, fromHost));
    }

    [Fact]
    public void HostOwnedReplicaRequiresBothNativeLinksToTheSendingRider()
    {
        var signal = new BoardSignal { Board = 300, Rider = 10 };
        Assert.True(signal.MatchesMount(300, 10, true, true, 0, 7, false, true));
        Assert.False(signal.MatchesMount(300, 10, true, false, 0, 7, false, true));
        Assert.False(signal.MatchesMount(300, 10, true, true, 0, 7, false, null));
        Assert.False(signal.MatchesMount(300, 10, false, true, 7, 7, false, false));
        Assert.False(signal.MatchesMount(301, 10, true, true, 0, 7, false, true));
        Assert.False(signal.MatchesMount(300, 11, true, true, 0, 7, false, true));
    }

    [Fact]
    public void LateBurstResumesOnlyItsRemainingDuration()
    {
        var drive = new BoostDrive();
        drive.Step(0, true, true, true, false, false, false);
        var signal = BoardSignal.Capture(300, 10, drive, .4f);
        Assert.True(signal.Valid());
        Assert.Equal(JetMode.Forward, signal.ModeAt(.1f));
        Assert.Equal(JetMode.Coasting, signal.ModeAt(.21f));
        Assert.Equal(drive.Charge(.8f), signal.Charge(.4f), 4);
        Assert.Equal(1f, signal.Charge(2));
        var stop = signal.Dismount();
        Assert.True(stop.Valid());
        Assert.Equal((300, 10, JetMode.Dismounted), (stop.Board, stop.Rider, stop.Mode));
    }

    [Fact]
    public void LateObserverGetsTiltAndJumpWithoutConsumingTheLocalImpulse()
    {
        var drive = new BoostDrive();
        drive.Step(0, true, true, false, true, true, false);
        drive.Step(.175f, true, false, false, false, true, false);
        var tilt = BoardSignal.Capture(0, 3, drive, .175f);
        Assert.Equal(.5f, tilt.TiltAt(0, 0), 4);
        Assert.Equal(.75f, tilt.TiltAt(.0875f, .0875f), 4);
        drive.Step(.4f, true, false, false, false, true, false);
        var lift = BoardSignal.Capture(0, 3, drive, .4f);
        Assert.True(lift.Jump);
        Assert.Equal(JetMode.Lifting, lift.ModeAt(.2f));
        Assert.Equal(1, lift.TiltAt(.2f, .2f));
        Assert.Equal(0, lift.TiltAt(.5f, .5f));
        Assert.Equal(drive.Charge(1.9f), lift.Charge(1.5f), 4);
        Assert.True(drive.TakeLaunch());
        Assert.False(drive.TakeLaunch());
    }

    [Fact]
    public void LegacyPacketsRequireNativeEvidenceAndStaleExhaustStops()
    {
        var signal = new BoardSignal { Board = 20, Mode = JetMode.Forward, Fuel = .3f };
        Assert.True(signal.Valid());
        Assert.True(signal.MatchesMount(20, 4, false, true, -1, -1, true));
        Assert.False(signal.MatchesMount(20, 4, false, false, -1, -1, true));
        Assert.Equal(JetMode.Forward, signal.ModeAt(.2f));
        Assert.Equal(JetMode.Coasting, signal.ModeAt(.6f));
    }

    [Fact]
    public void InvalidPacketFieldsAreRejected()
    {
        Assert.False(new BoardSignal().Valid());
        Assert.False(new BoardSignal { Board = 1, Rider = -2 }.Valid());
        Assert.False(new BoardSignal { Board = 1, Mode = (JetMode)(-1) }.Valid());
        Assert.False(new BoardSignal { Board = 1, Mode = (JetMode)5 }.Valid());
        Assert.False(new BoardSignal { Board = 1, Fuel = float.NaN }.Valid());
        Assert.False(new BoardSignal { Board = 1, Fuel = float.PositiveInfinity }.Valid());
        Assert.False(new BoardSignal { Board = 1, Fuel = -.1f }.Valid());
        Assert.False(new BoardSignal { Board = 1, Tilt = 101 }.Valid());
    }
}
