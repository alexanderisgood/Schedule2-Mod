using System.Text.Json;
using Schedule2.Core.Effects;
using Schedule2.Core.Lab;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public sealed class LabRecipeTests
{
    [Theory]
    [InlineData(false, false, false, true, true)]
    [InlineData(false, false, true, true, true)]
    [InlineData(false, false, true, false, false)]
    [InlineData(false, true, true, true, false)]
    [InlineData(false, true, false, true, false)]
    [InlineData(true, false, true, true, false)]
    [InlineData(true, false, false, true, false)]
    public void PressCanFillItsOwnDepositBlockedTrayButNeverAnOccupiedOrReservedSlot(
        bool occupied, bool reserved, bool depositBlocked, bool pressOwned, bool accepted)
    {
        Assert.Equal(accepted, PowderBrick.CanUseTray(occupied, reserved, depositBlocked, pressOwned));
    }

    [Theory]
    [InlineData(20, 0, 20, 0, 0)]
    [InlineData(0, 20, 20, 0, 0)]
    [InlineData(12, 10, 20, 0, 2)]
    [InlineData(20, 20, 20, 0, 20)]
    [InlineData(18, 4, 10, 8, 4)]
    [InlineData(15, 20, 30, 0, 5)]
    public void BrickUsesNativeCapacityAndTheSameProductAsThePillPress(int left, int right,
        int capacity, int leftOver, int rightOver)
    {
        var id = BatchTransfer.DescriptorId(BatchTransfer.UnpressedPrefix, "saved recipe");
        var plan = PowderBrick.Plan(left == 0 ? null : id, left, right == 0 ? null : id, right, capacity)!;
        Assert.Equal(BatchTransfer.DescriptorId(BatchTransfer.Prefix, "saved recipe"), plan.Product);
        Assert.Equal(leftOver, plan.FirstLeft);
        Assert.Equal(rightOver, plan.SecondLeft);
        Assert.Equal(left + right, plan.Capacity + plan.FirstLeft + plan.SecondLeft);
    }

    [Fact]
    public void IncompleteOrMixedSlotsCannotProduceABrick()
    {
        var id = BatchTransfer.DescriptorId(BatchTransfer.UnpressedPrefix, "first");
        var other = BatchTransfer.DescriptorId(BatchTransfer.UnpressedPrefix, "different");
        Assert.Null(PowderBrick.Plan(id, 5, id, 14, 20));
        Assert.Null(PowderBrick.Plan(id, 20, other, 1, 20));
        Assert.Null(PowderBrick.Plan(id, 1, null, 20, 20));
        Assert.Null(PowderBrick.Plan(id, 21, null, 0, 20));
        Assert.Null(PowderBrick.Plan(id, -1, id, 20, 10));
        Assert.Null(PowderBrick.Plan(id, 10, id, 10, 0));
        Assert.Null(PowderBrick.Plan(BatchTransfer.PressedId(id), 20, null, 0, 20));
        Assert.Null(PowderBrick.Plan(BatchTransfer.UnpressedPrefix + "unknown", 20, null, 0, 20));
    }

    [Fact]
    public void GuestBrickRequestIsBoundToBothInputCountsAndRecipe()
    {
        var id = BatchTransfer.DescriptorId(BatchTransfer.UnpressedPrefix, "first");
        var other = BatchTransfer.DescriptorId(BatchTransfer.UnpressedPrefix, "second");
        var original = PowderBrick.Plan(id, 15, id, 10, 20)!.Fingerprint;
        Assert.Equal(original, PowderBrick.Plan(id, 15, id, 10, 20)!.Fingerprint);
        Assert.NotEqual(original, PowderBrick.Plan(id, 10, id, 15, 20)!.Fingerprint);
        Assert.NotEqual(original, PowderBrick.Plan(id, 15, id, 10, 25)!.Fingerprint);
        Assert.NotEqual(original, PowderBrick.Plan(other, 15, other, 10, 20)!.Fingerprint);
    }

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
