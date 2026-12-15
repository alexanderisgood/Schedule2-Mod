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
        {
            float passage = 180f + MathF.Atan2(lateral, depth - (11.50f - .42f)) * 180f / MathF.PI;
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

    private static double Separation(double a, double b) =>
        Math.Abs(Math.IEEERemainder(a - b, 360)) * Math.PI / 180;
}
