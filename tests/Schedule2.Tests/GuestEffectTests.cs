using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public sealed class GuestEffectTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PairsOnlyTheOtherNotificationOfTheSameUse(bool nativeFirst)
    {
        bool? first = nativeFirst;
        Assert.False(EffectUse.TryPair(ProductEffect.Lsd, ref first, ProductEffect.TwoCb, !nativeFirst));
        Assert.False(EffectUse.TryPair(ProductEffect.Lsd, ref first, ProductEffect.Lsd, nativeFirst));
        Assert.True(EffectUse.TryPair(ProductEffect.Lsd, ref first, ProductEffect.Lsd.ToUpperInvariant(), !nativeFirst));
        Assert.False(EffectUse.TryPair(ProductEffect.Lsd, ref first, ProductEffect.Lsd, nativeFirst));
        Assert.False(EffectUse.TryPair(ProductEffect.Lsd, ref first, ProductEffect.Lsd, !nativeFirst));
    }

    [Fact]
    public void BaseProductsAndCutsResolveWithoutNativeDefinitionIdentity()
    {
        foreach (var effect in ProductEffect.All)
        {
            var recipe = EffectUse.GuestRecipe(effect.Id, _ => throw new InvalidOperationException());
            Assert.Same(effect, EffectPlan.FromBatch(recipe!)!.Value.Main);
        }
        var cut = EffectUse.GuestRecipe(OpioidCatalog.BatchId(OpioidTier.Percs, 3), _ => null);
        Assert.Equal(3, cut!.Cuts);
        Assert.Equal(.125f, EffectPlan.FromBatch(cut)!.Value.Strength);
    }

    [Fact]
    public void GeneratedBlendsKeepTheSyncedRecipeAndVanillaDoesNotGainAnEffect()
    {
        var mix = BatchComposition.Single("weed").Blend(BatchComposition.Single(ProductEffect.Mdma));
        var recipe = EffectUse.GuestRecipe("opaque", id => id == "opaque" ? mix : null);
        Assert.Same(mix, recipe);
        var plan = EffectPlan.FromBatch(recipe!)!.Value;
        Assert.Equal(EffectKind.Hearts, plan.Main.Kind);
        Assert.Equal(.5f, plan.Strength);
        Assert.Null(EffectUse.GuestRecipe("missing", _ => null));
        Assert.Null(EffectPlan.FromBatch(EffectUse.GuestRecipe("weed", id => BatchComposition.Single(id))!));
    }
}
