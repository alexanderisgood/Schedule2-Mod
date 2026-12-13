using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public class CartelCircuitTests
{
    [Fact]
    public void WalkersStartApartAndCycleThroughEveryDistrictWithNewLandmarks()
    {
        var first = new CartelCircuit(6, false);
        var second = new CartelCircuit(6, true);
        var visits = new List<(int district, int lap)>();
        var other = new List<int>();
        for (int leg = 0; leg <= 6; leg++)
        {
            first.Depart(leg * 75, (district, lap) => { visits.Add((district, lap)); return true; });
            second.Depart(leg * 75, (district, _) => { other.Add(district); return true; });
        }
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 0 }, visits.Select(v => v.district));
        Assert.Equal(new[] { 3, 4, 5, 0, 1, 2, 3 }, other);
        Assert.Equal((0, 1), visits.Last());
    }

    [Fact]
    public void MissingRoutesBackOffAndResumeWithoutReplayingSkippedHours()
    {
        var route = new CartelCircuit(6, false);
        var attempts = new List<int>();
        bool Walk(int district, int lap)
        {
            attempts.Add(district);
            return district >= 2;
        }
        route.Depart(0, Walk);
        route.Depart(9, Walk);
        Assert.Equal(new[] { 0, 1 }, attempts);
        route.Depart(10, Walk);
        route.Depart(84, Walk);
        route.Depart(1440, Walk);
        route.Depart(1440, Walk);
        Assert.Equal(new[] { 0, 1, 2, 3 }, attempts);
    }
}
