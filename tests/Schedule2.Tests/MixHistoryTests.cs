using System.Text.Json;
using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public sealed class MixHistoryTests
{
    private static IReadOnlyList<string> Steps(Dictionary<string, MixStep> book, string last) =>
        MixHistory.Describe(last, id => book.GetValueOrDefault(id), id => id,
            id => book.ContainsKey(id) || id.StartsWith("schedule2:"), id => id == "unknown");

    [Fact]
    public void RecordsFirstExactPathAcrossBothBranchesAndReload()
    {
        var book = new Dictionary<string, MixStep>();
        Assert.True(MixHistory.Record(book, "one", new() { Source = "granddaddy", Ingredient = "cola" }));
        Assert.True(MixHistory.Record(book, "two", new() { Source = ProductEffect.Mdma, Ingredient = "banana" }));
        Assert.True(MixHistory.Record(book, "both", new() { Source = "one", Ingredient = "two", Yield = 2 }));
        Assert.False(MixHistory.Record(book, "both", new() { Source = "two", Ingredient = "one", Yield = 2 }));
        Assert.True(MixHistory.Record(book, "pressed", new() { Source = "both", Press = true, Yield = 4 }));
        var copy = JsonSerializer.Deserialize<Dictionary<string, MixStep>>(JsonSerializer.Serialize(book))!;
        var lines = Steps(copy, "pressed");
        Assert.Equal(6, lines.Count);
        Assert.Equal("Start with granddaddy.", lines[0]);
        Assert.Contains("granddaddy + cola", lines[1]);
        Assert.Contains("Chemistry Station", lines[2]);
        Assert.Contains(ProductEffect.Mdma + " + banana", lines[3]);
        Assert.Contains("one + two → 2 × both", lines[4]);
        Assert.Contains("Pill Press · 1 both → 4 × pressed", lines[5]);
    }

    [Fact]
    public void RepressingShowsIntermediateAndFinalCount()
    {
        var book = new Dictionary<string, MixStep> { ["done"] = new()
            { Source = ProductEffect.Ecstasy, Ingredient = "cut", Press = true, Yield = 2 } };
        var lines = Steps(book, "done");
        Assert.Contains("Pulse Base", lines[0]);
        Assert.Contains("4 ×", lines[1]);
        Assert.Contains("2 × unpressed mix", lines[2]);
        Assert.Contains("2 × unpressed mix → 2 × done", lines[3]);
    }

    [Fact]
    public void OldSaveAndCorruptLinksCannotInventAnIngredientOrLoop()
    {
        var book = new Dictionary<string, MixStep>();
        Assert.Contains("not recorded", Assert.Single(Steps(book, "unknown")));
        Assert.False(MixHistory.Record(book, "self", new() { Source = "self", Ingredient = "cola" }));
        Assert.False(MixHistory.Record(book, "bad", new() { Source = "x", Yield = 4 }));
        Assert.False(MixHistory.Record(book, "bad", new() { Source = "x", Ingredient = "a", Yield = 8 }));
        book["a"] = new() { Source = "b", Ingredient = "cola" };
        book["b"] = new() { Source = "a", Ingredient = "banana" };
        Assert.Contains("Incomplete", Assert.Single(Steps(book, "a")));
    }
}
