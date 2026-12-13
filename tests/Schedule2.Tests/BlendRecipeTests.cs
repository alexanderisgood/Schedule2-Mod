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
    [InlineData("weed", ProductEffect.Lsd, "Wonderland", "thoughtprovoking")]
    [InlineData("weed", ProductEffect.TwoCb, "Neon Haze", "glowie")]
    [InlineData("shrooms", ProductEffect.Mdma, "Fairy Ring", "brighteyed")]
    [InlineData(ProductEffect.Lsd, ProductEffect.TwoCb, "Kaleidoscope", "electrifying")]
    [InlineData(ProductEffect.Mdma, ProductEffect.Ecstasy, "Heartbeat", "refreshing")]
    public void PairYieldsTwoUnitsOfSameNamedBlendInEitherOrder(string a, string b, string name, string effect)
    {
        foreach (var (source, ingredient) in new[] { (a, b), (b, a) })
        {
            var plan = BlendRecipe.For(BatchComposition.Single(source), ingredient, BatchComposition.Single(ingredient))!;
            Assert.Equal(name, plan.Name);
            Assert.False(plan.IsCut);
            Assert.Equal(2, plan.Yield);
            Assert.Equal(.5, plan.Composition.Share(a));
            Assert.Equal(.5, plan.Composition.Share(b));
            Assert.Equal(0, plan.Composition.Cuts);
            Assert.Equal(a, plan.Composition.Primary);
            Assert.Equal(new[] { "calming", effect }, plan.Properties(new[] { "calming", "Calming" }));
            Assert.Equal(8, plan.Properties(Enumerable.Range(1, 8).Select(i => i.ToString())).Length);
            bool excellent = name is "Wonderland" or "Fairy Ring" or "Kaleidoscope";
            Assert.Equal(excellent ? 67 : 62, plan.Price(72, 40));
            Assert.Equal(plan.Price(72, 40), plan.Price(40, 72));
        }
    }

    [Fact]
    public void CutsDoNotQualifyForNamedPairBonuses()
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
        Assert.Equal(2, weaker.Yield);
        Assert.Equal(56, weaker.Price(72, 40));
        Assert.Null(BlendRecipe.For(weed, ProductEffect.Mdma, null));
        var remix = BlendRecipe.For(weed.Blend(mdma), ProductEffect.Mdma, mdma)!;
        Assert.Null(remix.Name);
        Assert.Equal(2, remix.Yield);
        Assert.Equal(BlendCompatibility.Neutral, remix.Compatibility);
        Assert.Null(BlendRecipe.For(weed, "other", weed));
        Assert.Null(BlendRecipe.For(weed, "other", weed.Cut()));
        Assert.Null(BlendRecipe.For(weaker.Composition, "other", weaker.Composition));
    }

    [Theory]
    [InlineData("weed", ProductEffect.TwoCb, ProductEffect.Lsd, "Aurora")]
    [InlineData("shrooms", ProductEffect.Mdma, ProductEffect.Lsd, "Stardust")]
    [InlineData(ProductEffect.Mdma, ProductEffect.Ecstasy, ProductEffect.TwoCb, "Pulsewave")]
    public void NewThirdComponentUnlocksThePremiumOnlyOnce(string a, string b, string c, string label)
    {
        var pair = BlendRecipe.For(BatchComposition.Single(a), b, BatchComposition.Single(b))!;
        var third = BatchComposition.Single(c);
        var triple = BlendRecipe.For(pair.Composition, c, third)!;
        var reversed = BlendRecipe.For(third, "pair", pair.Composition)!;
        Assert.Equal(label, triple.Name);
        Assert.Equal(BlendCompatibility.Legendary, triple.Compatibility);
        Assert.Equal(130, triple.Price(120, 80));
        Assert.Equal(.5, triple.Composition.Share(c));
        Assert.Equal(.25, triple.Composition.Share(a));
        Assert.Equal(triple.Composition.Primary, reversed.Composition.Primary);
        Assert.Equal(triple.Composition.Substances.ToArray(), reversed.Composition.Substances.ToArray());
        Assert.Null(BlendRecipe.For(triple.Composition, "meth", BatchComposition.Single("meth")));
        var remix = BlendRecipe.For(triple.Composition, c, third)!;
        Assert.Equal(BlendCompatibility.Neutral, remix.Compatibility);
        Assert.Equal(105, remix.Price(130, 80));
        Assert.Null(remix.Name);
    }

    [Fact]
    public void PoorAndNeutralPairsApplyDifferentPrices()
    {
        var weed = BatchComposition.Single("weed");
        Assert.Equal(85, BlendRecipe.For(weed, "meth", BatchComposition.Single("meth"))!.Price(40, 160));
        Assert.Equal(100, BlendRecipe.For(weed, "shrooms", BatchComposition.Single("shrooms"))!.Price(40, 160));
    }
}
