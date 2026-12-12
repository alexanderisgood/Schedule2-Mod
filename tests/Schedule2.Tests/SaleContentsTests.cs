using System.Text.Json;
using Schedule2.Core.Clinic;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public class SaleContentsTests
{
    [Fact]
    public void DisclosedDiscountUsesNegotiatedUnitPriceAndBuyerStandards()
    {
        var sale = new SaleContents();
        string id = OpioidCatalog.CutId(OpioidTier.Codeine);
        sale.Add(id, 1);
        sale.Add(id, 3);
        double full = 4 * OpioidCatalog.Codeine.BasePrice;
        Assert.Equal(.20, sale.RefusalChance(full, 0), 6);
        Assert.Equal(.125, sale.RefusalChance(.75 * full, 0), 6);
        Assert.Equal(.175, sale.RefusalChance(.75 * full, 4), 6);
        Assert.True(sale.RefusalChance(1, 0) > 0);
        Assert.True(sale.Detected(() => .19));
        Assert.True(sale.CausesReaction(() => .249));
        Assert.False(sale.CausesReaction(() => .25));
        var deep = new SaleContents();
        deep.Add("generated", 4, $"Cut {OpioidCatalog.Codeine.DisplayName} · 3× cut · A");
        Assert.True(deep.RefusalChance(.75 * full, 0) > sale.RefusalChance(.75 * full, 0));
    }

    [Fact]
    public void BundleUsesAllReferenceValuesAndUnknownPricesCannotInventADiscount()
    {
        var sale = new SaleContents();
        sale.Add(OpioidCatalog.CutId(OpioidTier.Codeine), 2);
        sale.Add("stock", 3, otherMarketValue: 10);
        double full = 2 * OpioidCatalog.Codeine.BasePrice + 30;
        Assert.Equal(.15, sale.RefusalChance(.75 * full, 2), 6);
        Assert.Equal(.20, sale.RefusalChance(0, 2), 6);
        Assert.Equal(.20, sale.RefusalChance(double.NaN, 2), 6);
        sale.Add("unknown", 1);
        Assert.Equal(.20, sale.RefusalChance(1, 2), 6);
    }

    [Fact]
    public void OnlySameTierCutUnitsReplacingPromisedCleanUnitsAreDeception()
    {
        var order = new SaleContents();
        order.Add(OpioidCatalog.Codeine.ProductId, 3);
        order.Add("stock", 2);
        var sale = new SaleContents();
        sale.Add(OpioidCatalog.Codeine.ProductId, 1);
        sale.Add("stock", 2);
        sale.Add(OpioidCatalog.CutId(OpioidTier.Codeine), 1);
        Assert.False(sale.SubstitutesForClean(order));
        sale.Add("mix", 1, $"Cut {OpioidCatalog.Codeine.DisplayName} · 3× cut · A");
        Assert.True(sale.SubstitutesForClean(order));
        Assert.False(sale.SubstitutesForClean(sale));
        sale.Add("stock", 1);
        Assert.False(sale.SubstitutesForClean(order));
        var wrong = new SaleContents();
        wrong.Add("stock", 2);
        wrong.Add(OpioidCatalog.CutId(OpioidTier.Percs), 3);
        Assert.False(wrong.SubstitutesForClean(order));
    }

    [Fact]
    public void DelayedBuyerReactionsSurviveReloadAndOlderSavesStartEmpty()
    {
        var state = JsonSerializer.Deserialize<ClinicMemory>("{}")!;
        Assert.Empty(state.PendingBuyerReactions);
        state.PendingBuyerReactions["customer"] = 1230;
        state.ScaredBuyers["other"] = 2880;
        var restored = JsonSerializer.Deserialize<ClinicMemory>(JsonSerializer.Serialize(state))!;
        Assert.Equal(1230, restored.PendingBuyerReactions["customer"]);
        Assert.Equal(2880, restored.ScaredBuyers["other"]);
    }

    [Fact]
    public void OneInspectionCoversAllUnitsAndUsesTheMostDilutedProduct()
    {
        var sale = new SaleContents();
        string cutId = OpioidCatalog.CutId(OpioidTier.Codeine);
        sale.Add(cutId, 5);
        sale.Add(cutId, 1);
        sale.Add("generated", 1, $"Cut {OpioidCatalog.Morphine.DisplayName} · 3× cut · A");
        sale.Add("stock", 2);
        Assert.Equal(6, sale.Units[cutId]);
        Assert.Equal(3, sale.Units.Count);
        int calls = 0;
        Assert.True(sale.Detected(() => { calls++; return .84; }));
        Assert.Equal(1, calls);
        Assert.False(sale.Detected(() => .85));
        Assert.True(sale.CausesReaction(() => .4374));
        Assert.False(sale.CausesReaction(() => .4375));
    }

    [Fact]
    public void CleanAndEmptyHandoffsNeverRollForCuts()
    {
        var sale = new SaleContents();
        sale.Add("stock", 5);
        sale.Add(OpioidCatalog.Percs.ProductId, 2);
        sale.Add(OpioidCatalog.CutId(OpioidTier.Percs), 0);
        sale.Add("", 3);
        Assert.Equal(2, sale.Units.Count);
        Assert.False(sale.Detected(() => throw new Exception()));
        Assert.False(sale.CausesReaction(() => throw new Exception()));
    }
}
