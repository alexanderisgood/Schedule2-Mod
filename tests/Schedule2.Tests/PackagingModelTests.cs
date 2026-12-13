using Schedule2.Core.Lab;
using Xunit;

namespace Schedule2.Tests;

public class PackagingModelTests
{
    // Model dimensions in millimetres, before the station pose is applied.
    [Fact]
    public void EcstasyFitsTheFeedInAnyOrientation() =>
        CheckFit(PackagingModel.Ecstasy, 64, 22);

    [Fact]
    public void BothTabletsFitAsOneGrabbablePiece()
    {
        // The two 31 mm radius discs have centres at (+/-30, +/-17).
        float diameter = 2 * (MathF.Sqrt(30 * 30 + 17 * 17) + 31);
        CheckFit(PackagingModel.TwoCb, diameter, 21);
    }

    [Fact]
    public void BlotterClearsTheFeedEvenCornerFirst() =>
        CheckFit(PackagingModel.Blotter, 94 * MathF.Sqrt(2), 8.5f);

    [Fact]
    public void ClinicPackagingFitsWithTheCapAndFoldedSeams()
    {
        CheckFit(PackagingModel.Codeine, 84, 170);
        CheckFit(PackagingModel.Percs, 80, 120.2f);
        CheckFit(PackagingModel.Morphine, 34, 84.15f);
        CheckFit(PackagingModel.Heroin, MathF.Sqrt(80 * 80 + 46 * 46), 18.5f);
        CheckFit(PackagingModel.Fentanyl, 28, 69.12f);
    }

    private static void CheckFit(PackagingModel shape, float diameter, float height)
    {
        float radius = diameter * shape.Scale / 2;
        float thickness = height * shape.VerticalScale;
        float baseY = shape.CentreOffset * 1000;
        float topY = baseY + thickness;
        Assert.InRange(thickness, 5.8f, 22f);
        Assert.InRange((baseY + topY) / 2, -.15f, .15f);
        float vertical = Math.Max(-baseY, topY);
        Assert.True(radius * radius + vertical * vertical < 12 * 12);

        float jarWidth = diameter * shape.JarScale;
        float jarHeight = height * shape.JarScale;
        float step = shape.JarStep * 1000;
        Assert.True(jarHeight < step);
        Assert.True(5 + (shape.Upright ? 1 : 4) * step + jarHeight < 79);
        // The lower three bottle centres are 18 mm apart on a 10.4 mm radius.
        if (shape.Upright) Assert.True(jarWidth < 18);
        Assert.True((shape.Upright ? 10.4f : 0) + jarWidth / 2 < 20);
        Assert.InRange(Math.Max(diameter, height) * shape.BagScale, 42, 51);
    }
}
