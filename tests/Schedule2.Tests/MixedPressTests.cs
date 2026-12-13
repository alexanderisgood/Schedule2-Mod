using System.Text.Json;
using Schedule2.Core.Effects;
using Schedule2.Core.Lab;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public sealed class MixedPressTests
{
    [Fact]
    public void OneMixedUnitProducesFourTabletsAndPreservesThePaidForRecipeOnLoad()
    {
        var batch = LabBatch.PressBlend("mixed", "{\"Effects\":[\"glowie\"]}", 120);
        batch.BeginPress(121, true);
        batch = JsonSerializer.Deserialize<LabBatch>(JsonSerializer.Serialize(batch))!;
        Assert.Equal("mixed", batch.MixedInputId);
        Assert.Equal("{\"Effects\":[\"glowie\"]}", batch.PressedDescriptor);
        Assert.Null(batch.Recipe());
        Assert.Equal(1, batch.InputCount);
        Assert.Equal(4, batch.OutputCount());
        Assert.Equal(166, batch.ReadyAt);
        var packet = LabBatch.Repress("packet", 12, 150);
        Assert.Equal(12, packet.InputCount);
        Assert.Equal(12, packet.OutputCount());
        packet.BeginPress(152, false);
        Assert.Equal(212, packet.ReadyAt);
        var blotter = LabRecipe.Lsd.Start(1);
        blotter.BeginPress(4, true);
        Assert.Equal(121, blotter.ReadyAt);
    }

    [Theory]
    [InlineData(0, 110, 35)]
    [InlineData(1, 66, 21)]
    [InlineData(2, 34, 11)]
    [InlineData(3, 15, 5)]
    public void PressPreservesCutsAndDoesNotMultiplyPerUnitPrice(int cuts, int price, int each)
    {
        var loose = BatchComposition.Single(ProductEffect.Mdma, cuts);
        var result = MixedPress.Convert(loose)!;
        Assert.Equal(cuts, result.Cuts);
        Assert.Equal(loose.Share(ProductEffect.Mdma), result.Share(ProductEffect.Ecstasy));
        Assert.Equal(ProductEffect.Ecstasy, result.Primary);
        Assert.Equal(each, MixedPress.TabletValue(loose, result, price));
        Assert.Null(MixedPress.Convert(result));
    }

    [Fact]
    public void MixedInputWorksEvenWhenMdmaIsSecondaryAndKeepsTheRankGate()
    {
        var other = BatchComposition.Single(ProductEffect.Lsd);
        var mix = other.Blend(BatchComposition.Single(ProductEffect.Mdma)).Blend(BatchComposition.Single(ProductEffect.Ecstasy));
        var tablets = MixedPress.Convert(mix)!;
        Assert.Equal(.75, tablets.Share(ProductEffect.Ecstasy));
        Assert.Equal(.25, tablets.Share(ProductEffect.Lsd));
        Assert.Equal(0, tablets.Share(ProductEffect.Mdma));
        Assert.Equal(.25, mix.Share(ProductEffect.Mdma));
        Assert.Same(LabRecipe.Lsd, LabRecipe.Restriction(tablets));
        Assert.Null(MixedPress.Convert(tablets));
        Assert.Null(MixedPress.Convert(other));
        Assert.Null(MixedPress.Convert(null));
        Assert.InRange(4 * MixedPress.TabletValue(mix, tablets, 100), 100, 110);
    }
}
