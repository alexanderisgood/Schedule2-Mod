using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public sealed class BlendRecipeTests
{
    [Theory]
    [InlineData("weed", ProductEffect.Mdma, "Sweet Leaf", "euphoric")]
    [InlineData("weed", ProductEffect.Ecstasy, "Disco Bud", "energizing")]
    [InlineData("weed", ProductEffect.Lsd, "Moon Garden", "thoughtprovoking")]
    [InlineData("weed", ProductEffect.TwoCb, "Neon Haze", "glowie")]
    [InlineData("shrooms", ProductEffect.Mdma, "Fairy Ring", "brighteyed")]
    [InlineData(ProductEffect.Lsd, ProductEffect.TwoCb, "Kaleidoscope", "electrifying")]
    [InlineData(ProductEffect.Mdma, ProductEffect.Ecstasy, "Heartbeat", "refreshing")]
    public void TwoDifferentProductsYieldOneNamedBlendInEitherOrder(string a, string b, string name, string effect)
    {
        foreach (var (source, ingredient) in new[] { (a, b), (b, a) })
        {
            var plan = BlendRecipe.For(BatchComposition.Single(source), ingredient, BatchComposition.Single(ingredient))!;
            Assert.Equal(name, plan.Name);
            Assert.False(plan.IsCut);
            Assert.Equal(1, plan.Yield);
            Assert.Equal(.5, plan.Composition.Share(a));
            Assert.Equal(.5, plan.Composition.Share(b));
            Assert.Equal(0, plan.Composition.Cuts);
            Assert.Equal(source, plan.Composition.Primary);
            Assert.Equal(new[] { "calming", effect }, plan.Properties(new[] { "calming", "Calming" }));
            Assert.Equal(8, plan.Properties(Enumerable.Range(1, 8).Select(i => i.ToString())).Length);
            Assert.Equal(86, plan.Price(72, 40));
            Assert.Equal(86, plan.Price(40, 72));
        }
    }

    [Fact]
    public void OnlyCutDoublesAndItNeverReceivesANamedPairBonus()
    {
        var weed = BatchComposition.Single("weed");
        var mdma = BatchComposition.Single(ProductEffect.Mdma);
        var cut = BlendRecipe.For(weed, OpioidCatalog.CuttingAgentId, null)!;
        Assert.Equal(2, cut.Yield);
        Assert.True(cut.IsCut);
        Assert.Equal(.5, cut.Composition.Share("weed"));
        var weaker = BlendRecipe.For(cut.Composition, ProductEffect.Mdma, mdma)!;
        Assert.Null(weaker.Name);
        Assert.Equal(.25, weaker.Composition.Share("weed"));
        Assert.Equal(1, weaker.Yield);
        Assert.Equal(56, weaker.Price(72, 40));
        Assert.Null(BlendRecipe.For(weed, ProductEffect.Mdma, null));
        var remix = BlendRecipe.For(weed.Blend(mdma), ProductEffect.Mdma, mdma)!;
        Assert.Null(remix.Name);
        Assert.Equal(1, remix.Yield);
    }
}
