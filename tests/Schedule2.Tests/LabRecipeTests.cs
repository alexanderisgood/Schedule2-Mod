using System.Text.Json;
using Schedule2.Core.Effects;
using Schedule2.Core.Lab;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public sealed class LabRecipeTests
{
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(14, false, false)]
    [InlineData(15, true, false)]
    [InlineData(19, true, false)]
    [InlineData(20, true, true)]
    [InlineData(50, true, true)]
    public void RankGatesDoNotLockTheSharedPress(int rank, bool twoCb, bool lsd)
    {
        Assert.Equal(twoCb, LabRecipe.TwoCb.Available(rank));
        Assert.Equal(lsd, LabRecipe.Lsd.Available(rank));
        Assert.True(LabRecipe.Ecstasy.Available(rank));
    }

    [Theory]
    [InlineData(LabRecipe.PillPress, LabRecipe.PulseBase, ProductEffect.TwoCb, 2, 60)]
    [InlineData(LabRecipe.PillPress, ProductEffect.Mdma, ProductEffect.Ecstasy, 4, 60)]
    [InlineData(LabRecipe.BlotterStation, LabRecipe.Cartridge, ProductEffect.Lsd, 3, 120)]
    public void TimedBatchRetainsOutputAndQuantityAfterReload(string station, string input, string output,
        int count, int minutes)
    {
        var recipe = LabRecipe.ForInput(station, input)!;
        var batch = Reload(recipe.Start(175));
        Assert.Equal(station, batch.StationId);
        Assert.Equal(175 + minutes, batch.ReadyAt);
        Assert.Null(batch.UnpressedId);
        Assert.Equal(output, batch.OutputId);
        Assert.Equal(count, batch.Quantity);
        Assert.Equal(count, batch.OutputCount());
        Assert.Same(recipe, batch.Recipe());
    }

    [Theory]
    [InlineData(LabRecipe.PillPress, ProductEffect.Ecstasy)]
    [InlineData(LabRecipe.BlotterStation, ProductEffect.Lsd)]
    public void PreUpgradeBatchesWithoutOutputIdsKeepTheirOriginalYield(string station, string expected)
    {
        var batch = JsonSerializer.Deserialize<LabBatch>(
            $$"""{"StationId":"{{station}}","ReadyAt":321,"UnpressedId":null,"Quantity":0}""")!;
        Assert.Equal(expected, batch.Recipe()!.Output);
        Assert.Equal(3, batch.OutputCount());
        Assert.Equal(321, batch.ReadyAt);
    }

    [Fact]
    public void NewYieldDoesNotChangeAStartedThreeTabletBatch()
    {
        var saved = LabRecipe.Ecstasy.Start(175);
        saved.Quantity = 3;
        Assert.Equal(3, Reload(saved).OutputCount());
        Assert.Equal(4, LabRecipe.Ecstasy.Start(175).OutputCount());
    }

    [Fact]
    public void MixedPillsStaySeparateFromStandardPressRecipes()
    {
        const string id = "schedule2:unpressed_saved";
        var batch = Reload(LabBatch.Repress(id, 13, 40));
        Assert.Null(batch.Recipe());
        Assert.Equal(id, batch.UnpressedId);
        Assert.Equal(13, batch.OutputCount());
        Assert.Equal(100, batch.ReadyAt);
        var mix = BatchComposition.Single(ProductEffect.Ecstasy);
        Assert.Null(LabRecipe.Restriction(mix));
        mix = mix.Blend(BatchComposition.Single(ProductEffect.TwoCb));
        Assert.Same(LabRecipe.TwoCb, LabRecipe.Restriction(mix));
        mix = mix.Blend(BatchComposition.Single(ProductEffect.Lsd));
        Assert.Same(LabRecipe.Lsd, LabRecipe.Restriction(mix.Cut()));
    }

    [Fact]
    public void UnrelatedInputsAndUnknownSavedRecipesCannotProduceTablets()
    {
        Assert.Null(LabRecipe.ForInput(LabRecipe.BlotterStation, LabRecipe.PulseBase));
        Assert.Null(LabRecipe.ForInput(LabRecipe.PillPress, LabRecipe.Cartridge));
        Assert.Null(LabRecipe.ForInput(LabRecipe.PillPress, ProductEffect.TwoCb));
        Assert.Null(new LabBatch { StationId = LabRecipe.PillPress, OutputId = ProductEffect.Lsd }.Recipe());
        Assert.Null(new LabBatch { StationId = LabRecipe.PillPress, OutputId = "unknown" }.Recipe());
    }

    private static LabBatch Reload(LabBatch batch) =>
        JsonSerializer.Deserialize<LabBatch>(JsonSerializer.Serialize(batch))!;
}
