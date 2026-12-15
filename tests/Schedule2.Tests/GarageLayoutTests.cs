using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public class GarageLayoutTests
{
    [Fact]
    public void OppositeLiftPairKeepsItsNumbersWithTheCorridorBetweenBays()
    {
        Assert.Equal(new[] { 202.5f, 247.5f, 292.5f, 337.5f, 22.5f, 67.5f, 112.5f, 157.5f },
            GarageLayout.BayHeadings(90, 180));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void AllSurveyPlotsLeaveThePassageAndNeighbouringSpacesClear(int street)
    {
        // The corridor starts .42 m inside the B1 wall. Cover the full survey
        // rectangle, including sites the road or terrain may rule out later.
        for (int depth = 32; depth <= 58; depth += 2)
        for (int lateral = -22; lateral <= 22; lateral += 2)
        foreach (float start in new[] { 11.50f - .42f, 11.50f + GarageLayout.BottomTurn })
        {
            float passage = 180f + MathF.Atan2(lateral, depth - start) * 180f / MathF.PI;
            var bays = GarageLayout.BayHeadings(street, passage);
            Assert.Equal(8, bays.Length);
            Assert.True(Separation(bays[2], street + 180) * 180 / Math.PI <= 22.501);
            Assert.True(Separation(bays[6], street) * 180 / Math.PI <= 22.501);
            for (int i = 0; i < bays.Length; i++)
            {
                Assert.InRange(GarageLayout.Normalize(bays[(i+1) % bays.Length] - bays[i]), 44.999f, 45.001f);
                double angle = Separation(bays[i], passage);
                if (angle < Math.PI / 2)
                {
                    // Project the nearest corner of the back stripe onto the
                    // wall. Both jambs and the corridor trim must fit beside it.
                    double edge = (GarageLayout.BayRadius + 3.34) * Math.Sin(angle) - 1.9 * Math.Cos(angle);
                    Assert.True(edge >= 1.73, $"Bay {i + 1} covers the B1 doorway at {lateral}, {depth}.");
                }
                for (int j = 0; j < i; j++)
                {
                    double half = Separation(bays[i], bays[j]) * .5;
                    double gap = (GarageLayout.BayRadius - 2.53) * Math.Sin(half) - 1.8975 * Math.Cos(half);
                    Assert.True(gap > 0, $"Bays {i + 1} and {j + 1} overlap at {lateral}, {depth}.");
                }
            }
        }
    }

    [Fact]
    public void TurntableCoversBothApproachesAndReturnsToStreetOnTheShortestArc()
    {
        foreach (float street in new[] { 0f, 90f, 180f, 270f })
        foreach (float bay in GarageLayout.BayHeadings(street, 174.25f))
        foreach (bool forward in new[] { true, false })
        {
            float turn = GarageLayout.DockYaw(street, bay, forward);
            float nose = street + (forward ? 0 : 180) + turn;
            Assert.InRange(Separation(nose, bay + 180f), 0, .0001);
            float reset = GarageLayout.ShortTurn(turn, 0f);
            Assert.InRange(Math.Abs(reset), 0, 180);
            Assert.InRange(Separation(turn + reset, 0), 0, .0001);
            Assert.InRange(GarageLayout.TurnSeconds(reset), .55f, 4.3f);
        }
        Assert.Equal(2f, GarageLayout.ShortTurn(359f, 1f));
        Assert.Equal(-2f, GarageLayout.ShortTurn(1f, 359f));
        float x = GarageLayout.CallStationX + .32f, z = GarageLayout.CallStationZ + .17f;
        Assert.True(x*x + z*z < GarageLayout.TurntableRadius * GarageLayout.TurntableRadius);
    }

    [Theory]
    [InlineData(0, 0, 1, 0, false, true)]
    [InlineData(1, 224, 0, 1, false, true)]
    [InlineData(2, 74, 0, 1, false, true)]
    [InlineData(3, 300, 0, .4f, true, true)]
    [InlineData(2.5f, 0, 0, 0, true, true)]
    [InlineData(1.5f, 0, 0, 1, true, false)]
    [InlineData(2.5f, 180, 0, 0, true, false)]
    [InlineData(3, 0, 1, 0, true, false)]
    [InlineData(3.01f, 0, 0, 0, true, false)]
    [InlineData(.5f, 0, 0, 0, true, true)]
    [InlineData(.5f, 90, 0, 0, true, false)]
    [InlineData(.5f, 0, 0, 1, true, false)]
    [InlineData(.5f, 0, 0, 0, false, false)]
    [InlineData(1, 0, 1, 1, true, false)]
    [InlineData(1, float.NaN, 0, 0, true, false)]
    public void RemoteLiftMustOnlyTurnAndOpenAtARealLanding(float depth, float yaw, float street,
        float garage, bool reserved, bool expected) =>
        Assert.Equal(expected, new LiftPose { Depth = depth, Yaw = yaw, Street = street, Garage = garage,
            Reserved = reserved }.Valid());

    [Fact]
    public void EachDockKeepsItsOwnNumberAndFloor()
    {
        Assert.Equal(24, GarageLayout.BayCount);
        for (int i = 1; i <= 24; i++)
        {
            int floor = (i - 1) / 8 + 1;
            Assert.Equal(floor, GarageLayout.FloorForBay(i));
            Assert.Equal(i, GarageLayout.FirstBay(floor) + (i - 1) % 8);
            Assert.Equal($"B{floor} · Bay {i:00}", GarageLayout.BayLabel(i));
            Assert.Equal(i, DispatchBoard.Number($"garage-bay-{i:00}"));
        }
        Assert.Equal(0, GarageLayout.FloorForBay(0));
        Assert.Equal(0, GarageLayout.FloorForBay(25));
    }

    [Fact]
    public void TrafficDirectlyAboveOrBelowCannotOccupyTheBay()
    {
        for (int floor = 1; floor <= 3; floor++)
        for (int other = 1; other <= 3; other++)
        foreach (float offset in new[] { -.5f, 0f, .75f, 1.4f })
        {
            float y = GarageLayout.BelowFirst(floor) + offset;
            Assert.Equal(floor, GarageLayout.NearestFloor(y));
            Assert.Equal(floor == other, GarageLayout.SameFloor(y - GarageLayout.BelowFirst(other)));
        }
    }

    [Theory]
    [InlineData(-4.2f)]
    [InlineData(-6.9f)]
    [InlineData(-11.5f)]
    public void AllTwelveTripsRoundTripThroughTheCoopPose(float first)
    {
        float Height(int stop) => stop == 0 ? 0f : first - GarageLayout.BelowFirst(stop);
        for (int from = 0; from <= 3; from++)
        for (int to = 0; to <= 3; to++)
        {
            var button = new LiftPose.Button { From = from, To = to };
            Assert.Equal(from != to, button.Valid(from));
            Assert.False(button.Valid((from + 1) % 4));
            if (from == to) continue;
            for (int i = 0; i <= 100; i++)
            {
                float y = Height(from) + (Height(to) - Height(from)) * i / 100f;
                var pose = new LiftPose { Depth = LiftPose.Encode(y, first), Reserved = true };
                Assert.True(pose.Valid());
                Assert.InRange(Math.Abs(pose.Height(first) - y), 0f, .00001f);
            }
        }
        Assert.False(new LiftPose.Button { From = 0, To = 4 }.Valid(0));
        Assert.False(new LiftPose.Button { From = 1, To = -1 }.Valid(1));
    }

    [Fact]
    public void BottomCorridorClearsTheMarketAndTheClosestGarageWall()
    {
        Assert.True(GarageLayout.MarketOffset + MarketPassage.HalfWidth + .2f < GarageLayout.BottomTurn);
        Assert.True(11.50f + GarageLayout.BottomTurn + .15f < 32f - 16f - .16f);
        Assert.True(BunkerLayout.FreightX - MarketPassage.HalfWidth - .19f > 1.73f);
    }

    private static double Separation(double a, double b) =>
        Math.Abs(Math.IEEERemainder(a - b, 360)) * Math.PI / 180;
}
