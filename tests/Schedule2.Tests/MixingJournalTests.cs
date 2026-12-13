using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public sealed class MixingJournalTests
{
    [Fact]
    public void HostAndGuestUnlockOnlyAfterBothDiscoveryAndRecipeArrive()
    {
        var records = new Dictionary<string, BatchComposition>();
        var discovered = new List<(string Id, string Name, float Price)>();
        MixingJournal Read() => new(discovered, records, _ => 150f);
        var pair = BatchComposition.Single("weed").Blend(BatchComposition.Single(ProductEffect.Mdma));
        records["job"] = pair;
        Assert.All(Read().Signatures, entry => Assert.Null(entry));
        discovered.Add(("job", "Sweet Leaf", 82.5f));
        var finished = Read();
        var product = Assert.Single(finished.Blends);
        Assert.Equal(1, finished.Found);
        Assert.Equal(83f, product.Price);
        Assert.Equal(16f, product.ProfitPerBatch);
        Assert.Equal(BlendRecipe.CompatibilityFor(pair), product.Compatibility);

        records.Clear();
        Assert.Empty(Read().Blends);
        records["job"] = pair;
        Assert.Equal(finished.Found, Read().Found);
    }

    [Fact]
    public void PressedMixShowsFourTabletReturnAgainstOneInput()
    {
        var batch = BatchComposition.Single(ProductEffect.Ecstasy).Blend(BatchComposition.Single("weed"));
        var records = new Dictionary<string, BatchComposition> { ["tablet"] = batch };
        var book = new MixingJournal(new[] { ("tablet", "Pressed", 25f) }, records, _ => 85f, _ => true);
        var entry = Assert.Single(book.Blends);
        Assert.Equal(4, entry.Yield);
        Assert.Equal(15, entry.ProfitPerBatch);
    }

    [Fact]
    public void LegacyAndReversedVariantsShareASlotButKeepTheirOwnPrices()
    {
        var weed = BatchComposition.Single("weed");
        var lsd = BatchComposition.Single(ProductEffect.Lsd);
        var records = new Dictionary<string, BatchComposition>
        {
            ["old"] = weed.Blend(lsd), ["new"] = lsd.Blend(weed),
            ["cut"] = weed.Cut(), ["remix"] = lsd.Blend(weed).Blend(weed)
        };
        var book = new MixingJournal(new[]
        {
            ("old", "Moon Garden", 130f), ("new", "Wonderland", 138f),
            ("cut", "Cut Weed", 20f), ("remix", "Wonderland", 99f)
        }, records, id => id == "new" ? 298f : null);

        Assert.Equal(3, book.Blends.Count);
        Assert.Equal(1, book.Found);
        var known = Assert.Single(book.Signatures.OfType<MixingJournal.Entry>());
        Assert.Equal("new", known.Id);
        Assert.Equal(-22f, known.ProfitPerBatch);
        var old = book.Blends.Single(entry => entry.Id == "old");
        Assert.Equal("Wonderland", old.Signature);
        Assert.Equal(130f, old.Price);
        Assert.Null(old.ProfitPerBatch);
        Assert.Null(book.Blends.Single(entry => entry.Id == "remix").Signature);
    }

    [Fact]
    public void ANewTripleRevealsOnlyItsOwnSlotAndSurvivesPriceChanges()
    {
        var basePair = BatchComposition.Single("weed").Blend(BatchComposition.Single(ProductEffect.TwoCb));
        var records = new Dictionary<string, BatchComposition>
        {
            ["first"] = basePair, ["second"] = basePair.Blend(BatchComposition.Single(ProductEffect.Lsd))
        };
        var discoveries = new List<(string Id, string Name, float Price)> { ("first", "Neon Haze", 100) };
        MixingJournal Read() => new(discoveries, records, id => id == "first" ? float.NaN : 250f);
        var before = Read();
        Assert.Equal(1, before.Found);
        Assert.Null(Assert.Single(before.Blends).ProfitPerBatch);
        discoveries.Add(("second", "Aurora", 163));
        var after = Read();
        Assert.Equal(2, after.Found);
        Assert.Equal(before.Signatures.Count, after.Signatures.Count);
        int slot = BlendRecipe.Signatures.ToList().FindIndex(s => s.Name == "Aurora");
        Assert.Null(before.Signatures[slot]);
        Assert.Equal(BlendCompatibility.Legendary, after.Signatures[slot]!.Compatibility);
        Assert.Equal(76f, after.Signatures[slot]!.ProfitPerBatch);
        discoveries[1] = ("second", "Aurora", 152);
        Assert.Equal(54f, Read().Signatures[slot]!.ProfitPerBatch);
    }
}
