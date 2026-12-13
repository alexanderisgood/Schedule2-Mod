using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public sealed class ProductEconomyTests
{
    [Theory]
    [InlineData("schedule2:codeine", 85, 130, 175)]
    [InlineData("schedule2:percs", 65, 105, 140)]
    [InlineData(ProductEffect.Ecstasy, 35, 60, 85)]
    [InlineData(ProductEffect.Mdma, 110, 175, 230)]
    [InlineData(ProductEffect.TwoCb, 125, 200, 275)]
    [InlineData(ProductEffect.Lsd, 140, 220, 300)]
    [InlineData("schedule2:morphine", 150, 240, 320)]
    [InlineData("schedule2:heroin", 200, 330, 450)]
    [InlineData("schedule2:fentanyl", 275, 425, 550)]
    public void PropertyGrowthIsBoundedPerProduct(string id, float basis, float good, float cap)
    {
        var prices = ProductEconomy.For(id)!.Value;
        Assert.Equal(basis, prices.WithEffects(0));
        Assert.Equal(basis, prices.WithEffects(float.NaN));
        Assert.Equal(good, prices.WithEffects(2 * basis));
        Assert.Equal(cap, prices.WithEffects(5 * basis));
        Assert.Equal(cap, prices.WithEffects(99 * basis));
        var batch = BatchComposition.Single(id);
        Assert.Equal(cap, ProductEconomy.Restore(batch, 999, false));
        Assert.Equal(basis, ProductEconomy.Bound(batch, float.NaN));
        Assert.Equal(good, ProductEconomy.Bound(batch, good));
    }

    [Fact]
    public void RawMdmaCannotRetainFullValueAfterCuttingOrReloading()
    {
        var batch = BatchComposition.Single(ProductEffect.Mdma);
        float price = 110;
        foreach (int expected in new[] { 66, 34, 15 })
        {
            var cut = BlendRecipe.For(batch, OpioidCatalog.CuttingAgentId, null)!;
            batch = cut.Composition;
            price = cut.Price(price, 0);
            Assert.Equal(expected, price);
            Assert.Equal(expected, ProductEconomy.Restore(batch, price, true));
            Assert.Equal(expected, ProductEconomy.Restore(batch, 72, false));
            Assert.Equal(expected, ProductEconomy.ForBatch(batch).Base);
            Assert.True(ProductEconomy.Bound(batch, 999) < 230);
        }
        Assert.Equal(1, ProductEconomy.NextCut(1, int.MaxValue));
        Assert.Null(BlendRecipe.For(BatchComposition.Single(ProductEffect.Mdma, int.MaxValue),
            OpioidCatalog.CuttingAgentId, null));
    }

    [Fact]
    public void RecombiningDilutedComponentsDoesNotResetPurity()
    {
        var diluted = BatchComposition.Single(ProductEffect.Mdma, 2);
        var other = BatchComposition.Single("weed");
        var blend = BlendRecipe.For(other, "mixed", diluted)!;
        Assert.Equal(.125, blend.Composition.Share(ProductEffect.Mdma));
        Assert.Equal(.625, blend.Composition.Substances.Values.Sum());
        Assert.Equal(2, blend.Composition.Cuts);
        Assert.Null(blend.Name);
        Assert.True(ProductEconomy.ForBatch(blend.Composition).Maximum <
            ProductEconomy.ForBatch(other.Blend(BatchComposition.Single(ProductEffect.Mdma))).Maximum);
    }
}
