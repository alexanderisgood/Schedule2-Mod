using Schedule2.Core.Logistics;
using Xunit;
using static Schedule2.Core.Logistics.ManagerOrder;

namespace Schedule2.Tests;

public sealed class ManagerTests
{
    private const string Boss = IdPrefix + "1";
    private static Dictionary<string, int> Cart() => new() { ["soil"] = 11, ["pot"] = 2 };
    private static Dictionary<string, Listing> Stock() => new()
    {
        ["soil"] = new("soil", "Soil", 10, 50, 10.5f),
        ["pot"] = new("pot", "Pot", 1, int.MaxValue, 25)
    };

    [Theory]
    [InlineData(Bunker)]
    [InlineData(Docks)]
    [InlineData("DocksWarehouse")]
    public void OneManagerPerOwnedBuilding(string site)
    {
        Assert.Equal(20000, HiringFee);
        Assert.Equal(1500, DailyWage);
        Assert.True(CanHire(site, true, false, 39, 40, 20000));
        Assert.False(CanHire(site, true, true, 39, 40, 20000));
        Assert.False(CanHire(site, false, false, 39, 40, 20000));
        Assert.False(CanHire(site, true, false, 40, 40, 20000));
        Assert.False(CanHire(site, true, false, 39, 40, 19999));
        Assert.False(CanHire("bungalow", true, false, 0, 40, 99999));
    }

    [Fact]
    public void EightBaysCanRepeatOneShopAndWaitIndependently()
    {
        var jobs = new List<ManagerOrder>();
        for (int i = 0; i < 8; i++)
            Configure(jobs, Bunker, Boss, $"bay-{i}", "Mart", Cart(), 120);
        Assert.Equal(8, jobs.Count);
        Assert.All(jobs, job =>
        {
            Assert.False(job.CanOrder(Boss, true, false, 149));
            Assert.True(job.CanOrder(Boss, true, false, 150));
            Assert.False(job.CanOrder(Boss, true, true, 150));
            Assert.False(job.CanOrder(Boss, false, false, 150));
            Assert.False(job.CanOrder(IdPrefix + "2", true, false, 150));
        });
        jobs[0].VanId = "van";
        jobs[1].Enabled = false;
        Assert.Equal(6, jobs.Count(job => job.CanOrder(Boss, true, false, 155)));
        jobs[0].Depart(155);
        Assert.False(jobs[0].CanOrder(Boss, true, false, 184));
        Assert.True(jobs[0].CanOrder(Boss, true, false, 185));
        Configure(jobs, Docks, IdPrefix + "2", "bay-0", "Mart", Cart(), 170);
        Assert.Equal(9, jobs.Count);
    }

    [Fact]
    public void EditingAndReloadKeepPaidCargoWithoutASecondCharge()
    {
        var jobs = new List<ManagerOrder>();
        var job = Configure(jobs, Bunker, Boss, "bay", "Mart", Cart(), 10);
        job.Cargo = ["", "remaining"];
        job.VanId = "van";
        job.Enabled = false;
        var next = new Dictionary<string, int> { ["pot"] = 1 };
        Assert.Same(job, Configure(jobs, Bunker, Boss, "bay", "Other", next, 20));
        next.Clear();
        var loaded = System.Text.Json.JsonSerializer.Deserialize<ManagerOrder>(
            System.Text.Json.JsonSerializer.Serialize(job))!;
        Assert.Single(jobs);
        Assert.Equal(1, loaded.Cart["pot"]);
        Assert.Equal("van", loaded.VanId);
        Assert.Equal("remaining", loaded.Cargo[1]);
        Assert.False(loaded.CanOrder(Boss, true, false, 1000));
        Assert.Throws<InvalidOperationException>(() => loaded.Depart(1000));
        loaded.VanId = "";
        Assert.False(loaded.CanOrder(Boss, true, false, 1000));
    }

    [Fact]
    public void LivePricesStockAndRealStacksConstrainEachVan()
    {
        var stock = Stock();
        Assert.Null(Quote(Cart(), stock, 4, out var price, out var slots));
        Assert.Equal(165.5f, price);
        Assert.Equal(4, slots);
        Assert.NotNull(Quote(Cart(), stock, 3, out _, out _));
        Assert.NotNull(Quote(new Dictionary<string, int>(), stock, 4, out _, out _));
        stock["soil"] = new("soil", "Soil", 10, 10, 1);
        Assert.NotNull(Quote(Cart(), stock, 4, out _, out _));
        stock.Remove("soil");
        Assert.NotNull(Quote(Cart(), stock, 4, out _, out _));
    }

    [Theory]
    [InlineData(0, 1, 20f)]
    [InlineData(1, 0, 20f)]
    [InlineData(1, 1, float.NaN)]
    [InlineData(1, 1, float.PositiveInfinity)]
    [InlineData(int.MaxValue, 1, 1f)]
    public void InvalidOrderCannotBeCharged(int count, int limit, float price)
    {
        var cart = new Dictionary<string, int> { ["pot"] = count };
        var stock = Stock();
        stock["pot"] = new("pot", "Pot", limit, int.MaxValue, price);
        Assert.NotNull(Quote(cart, stock, 8, out _, out _));
    }
}
