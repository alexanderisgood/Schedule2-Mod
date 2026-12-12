using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public class GarageLayoutTests
{
    [Fact]
    public void ClearBaysRetainTheirDockNumbersAndPositions()
    {
        Assert.Equal(new[] { 22.5f, 67.5f, 270f, 157.5f, 202.5f, 247.5f, 90f, 337.5f },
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
            Assert.True(Separation(bays[2], street + 180) * 180 / Math.PI < GarageLayout.DirectApproachAngle);
            Assert.True(Separation(bays[6], street) * 180 / Math.PI < GarageLayout.DirectApproachAngle);
            for (int i = 0; i < bays.Length; i++)
            {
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

    private static double Separation(double a, double b) =>
        Math.Abs(Math.IEEERemainder(a - b, 360)) * Math.PI / 180;
}
