using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public sealed class FreightTripTests
{
    [Fact]
    public void FortyDistinctWaitingPlacesStayOnRealFloorsAndOffFurnitureTiles()
    {
        Assert.Equal(40, BunkerLayout.Employees);
        var points = Enumerable.Range(0, BunkerLayout.Employees).Select(BunkerLayout.IdlePoint).ToArray();
        Assert.Equal(new[] { 14, 16, 10 }, Enumerable.Range(0, 3).Select(i => points.Count(p => p.Level == i)));
        foreach (var point in points)
        {
            Assert.InRange(point.Level, 0, 2);
            Assert.False(BunkerLayout.CanBuild(point.Level, point.X, point.Z));
            Assert.InRange(Math.Abs(point.X), 1.35f, 1.6f);
            Assert.InRange(point.Z, -10.6f, .10f);
            Assert.True(Math.Abs(point.Z + 6.21f) > 1.7f);
            if (point.Level == 2) Assert.True(point.Z > -5f);
        }
        for (int i = 0; i < points.Length; i++)
        for (int j = i + 1; j < points.Length; j++)
        {
            var a = points[i];
            var b = points[j];
            if (a.Level == b.Level)
                Assert.True(Math.Abs(a.X - b.X) >= 1f || Math.Abs(a.Z - b.Z) >= 1f);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => BunkerLayout.IdlePoint(40));
        Assert.Throws<ArgumentOutOfRangeException>(() => BunkerLayout.IdlePoint(-1));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(1, 3)]
    [InlineData(2, 1)]
    [InlineData(2, 3)]
    [InlineData(3, 1)]
    [InlineData(3, 2)]
    public void LiftCallsAndRidesOpenOnlyAtTheDestination(int from, int to)
    {
        foreach (var step in new[] { 1f / 120, 1f / 30, .3f })
        {
            var lift = new FreightTrip();
            if (from != 1)
            {
                Assert.True(lift.Start(from, false, false, false, false));
                Ride(lift, from, step);
            }
            Assert.True(lift.Start(to, true, true, true, false));
            Ride(lift, to, step);
            Assert.False(lift.Start(to, false, false, false, false));
        }
    }

    private static void Ride(FreightTrip lift, int to, float step)
    {
        bool travelled = false;
        for (int i = 0; i < 1000 && lift.State != FreightTrip.Phase.Ready; i++)
        {
            float before = lift.Height;
            Assert.False(lift.Start(to == 1 ? 2 : 1, true, true, true, false));
            lift.Step(step, false);
            var pose = lift.Snapshot();
            Assert.True(pose.Valid());
            if (lift.Height != before)
            {
                travelled = true;
                Assert.Equal(0f, pose.Open);
                Assert.True(Math.Abs(lift.Height - FreightTrip.Deck(to)) <= Math.Abs(before - FreightTrip.Deck(to)));
            }
            if (travelled && lift.Open > 0f) Assert.Equal(to, lift.Floor);
        }
        Assert.True(travelled);
        Assert.Equal(FreightTrip.Phase.Ready, lift.State);
        Assert.Equal(1f, lift.Open);
        Assert.Equal(to, lift.Floor);
        Assert.Equal(FreightTrip.Deck(to), lift.Height);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(11)]
    public void EnteringDuringClosingReopensWithoutMoving(int frames)
    {
        var lift = new FreightTrip();
        Assert.True(lift.Start(3, true, true, true, false));
        for (int frame = 0; frame < frames; frame++) lift.Step(.07f, false);
        for (int frame = 0; frame < 15; frame++) lift.Step(.07f, true);
        Assert.Equal(FreightTrip.Phase.Ready, lift.State);
        Assert.Equal(1, lift.Target);
        Assert.Equal(FreightTrip.Deck(1), lift.Height);
        Assert.Equal(1f, lift.Open);
        Assert.True(lift.Start(2, false, false, false, false));
    }

    [Fact]
    public void OutsideCallNeverTakesAnotherRiderAndInsideButtonsRequireBoarding()
    {
        var lift = new FreightTrip();
        Assert.False(lift.Start(2, false, false, true, false));
        Assert.False(lift.Start(3, true, false, true, false));
        Assert.False(lift.Start(3, true, true, true, true));
        Assert.False(lift.Start(0, false, false, false, false));
        Assert.False(lift.Start(4, false, false, false, false));
        Assert.True(lift.Start(2, true, true, true, false));
        lift.Step(0, false);
        Assert.Equal(1f, lift.Open);
    }

    [Theory]
    [InlineData(8.2f, 1)]
    [InlineData(5.8f, 2)]
    [InlineData(4.1f, 2)]
    [InlineData(.13f, 3)]
    public void ReloadFindsNearestLanding(float height, int stop) =>
        Assert.Equal(stop, FreightTrip.Nearest(height));

    [Theory]
    [InlineData(2, 3, 2f, .5f, false)]
    [InlineData(3, 1, 0f, 1f, true)]
    [InlineData(0, 1, 0f, 0f, false)]
    [InlineData(3, 4, 0f, 0f, false)]
    [InlineData(1, 2, float.NaN, 0f, false)]
    [InlineData(1, 2, 2f, 0f, false)]
    public void InvalidGuestPosesAreRejected(int floor, int to, float height, float open, bool ready)
    {
        var pose = new FreightTrip.Pose { Floor = floor, Target = to, Height = height, Open = open, Ready = ready };
        Assert.False(pose.Valid());
    }
}
