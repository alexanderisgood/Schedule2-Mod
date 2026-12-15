using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public sealed class BunkerRoomLightingTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void WorkAreasStayInTheFullBeamFromFloorToMachineTop(int level)
    {
        var lamps = BunkerRoomLighting.Fixtures().ToArray();
        for (float x = -12.5f; x <= 12.5f; x += .5f)
        for (float z = -11; z <= 11; z += .5f)
        {
            if (!BunkerLayout.CanBuild(level, x, z)) continue;
            if (z > 2.3f && Math.Abs(x) < 6) continue; // Aisle beside the stair rail.
            CheckCoverage(lamps, x, z);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void WallCornersHaveCoverageFromInsideTheirOwnRoom(int side)
    {
        var lamps = BunkerRoomLighting.Fixtures().ToArray();
        foreach (float x in new[] { 2.20f, 12.86f })
        foreach (float z in new[] { -11.36f, 2.59f })
            CheckCoverage(lamps, side * x, z);
        foreach (float x in new[] { 6.05f, 12.86f })
        foreach (float z in new[] { 2.81f, 11.36f })
            CheckCoverage(lamps, side * x, z);
    }

    private static void CheckCoverage((float X, float Z, float Intensity)[] lamps, float x, float z)
    {
        // The floor is the farthest point, while the top of a machine has the
        // narrowest cone. Check both limits without counting light through walls.
        const float machineTop = 2.35f;
        double radius = (BunkerRoomLighting.Height - machineTop) *
            Math.Tan(BunkerRoomLighting.InnerAngle * Math.PI / 360);
        double distance = lamps.Where(l => l.Intensity > 0 && l.X * x > 0 && (l.Z > 2.7f) == (z > 2.7f))
            .Min(l => Math.Sqrt(Math.Pow(l.X - x, 2) + Math.Pow(l.Z - z, 2)));
        Assert.True(distance <= radius, $"Outside the inner beam at ({x}, {z})");
        double floor = Math.Sqrt(distance * distance + Math.Pow(BunkerRoomLighting.Height, 2));
        Assert.True(floor <= .8 * BunkerRoomLighting.Range, $"Near the falloff edge at ({x}, {z})");
    }

    [Fact]
    public void StripsFitUnderTheSlabAndKeepTheLightCountBounded()
    {
        var lamps = BunkerRoomLighting.Fixtures().ToArray();
        Assert.InRange(lamps.Length, 1, 12);
        Assert.Equal(lamps.Length, lamps.Select(l => (l.X, l.Z)).Distinct().Count());
        Assert.InRange(BunkerRoomLighting.Height, 3f, 3.63f);
        Assert.InRange(BunkerRoomLighting.OuterAngle, BunkerRoomLighting.InnerAngle, 179f);
        foreach (var (x, z, intensity) in lamps)
        {
            // The trim extends 1.10 m either side of the centre and .215 m fore and aft.
            Assert.InRange(Math.Abs(x), z > 2.7f ? 7.15f : 3.30f, 11.76f);
            Assert.InRange(z, z > 2.7f ? 3.03f : -11.14f, z > 2.7f ? 11.14f : 2.37f);
            Assert.InRange(intensity, 4f, 6f);
        }
    }
}
