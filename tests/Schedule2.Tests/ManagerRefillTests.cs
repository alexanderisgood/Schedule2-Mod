using System.Text.Json;
using Schedule2.Core.Logistics;
using Xunit;
using static Schedule2.Core.Logistics.ManagerOrder;

namespace Schedule2.Tests;

public sealed class ManagerRefillTests
{
    private const string Boss = IdPrefix + "1";

    private static ManagerOrder Parked()
    {
        var job = Configure([], Bunker, Boss, "bay", "Mart", new() { ["battery"] = 20, ["soil"] = 10 }, 0);
        job.VanId = "van";
        return job;
    }

    private static ManagerBay View(ManagerOrder job) => ManagerBay.Capture(job.Dock, "Bay 1", Boss, job);
    private static ManagerOrder Reload(ManagerOrder job) =>
        JsonSerializer.Deserialize<ManagerOrder>(JsonSerializer.Serialize(job))!;

    [Fact]
    public void OnlyMissingLinesNeedStockAndPayment()
    {
        var job = Parked();
        Assert.Equal(20, job.CountStock([("battery", 8), ("battery", 12)], 50));
        var quote = View(job).Refill!;
        Assert.Equal(10, Assert.Single(quote).Value);
        var catalog = new Dictionary<string, Listing> { ["soil"] = new("soil", "Soil", 10, 10, 4.5f) };
        Assert.Null(Quote(quote, catalog, 2, out float price, out int slots));
        Assert.Equal(45, price);
        Assert.Equal(1, slots);
        Assert.Equal(20, job.Cart["battery"]);
        Assert.False(job.CanOrder(Boss, true, false, 80));
        Assert.True(job.CanRefill(Boss, true, false, 80));
    }

    [Fact]
    public void RecountsEachProductAtDeliveryWithoutRestartingTheTimer()
    {
        var job = Parked();
        job.CountStock([("battery", 20), ("soil", 10)], 40);
        Assert.False(job.RefillScheduled);
        job.CountStock([("battery", 20), ("soil", 4)], 50);
        var first = View(job).Refill!;
        Assert.False(job.CanRefill(Boss, true, false, 79));
        job.CountStock([("battery", 12), ("soil", 11), ("other", 1)], 80);
        Assert.Equal(6, first["soil"]);
        var next = Assert.Single(View(job).Refill!);
        Assert.Equal("battery", next.Key);
        Assert.Equal(8, next.Value);
        Assert.True(job.CanRefill(Boss, true, false, 80));
        Assert.False(job.CanRefill(Boss, true, true, 80));
        Assert.False(job.CanRefill(Boss, false, false, 80));
        Assert.False(job.CanRefill(Boss + "2", true, false, 80));
        Assert.Null(ManagerBay.Capture(job.Dock, "Bay 1", Boss + "2", job).Refill);
    }

    [Fact]
    public void ReplacingGoodsCancelsTheRefillAndAPauseStopsIt()
    {
        var job = Parked();
        job.CountStock([("battery", 1)], 50);
        job.CountStock([("battery", 24), ("soil", 10)], 79);
        Assert.Null(View(job).Refill);
        Assert.False(job.CanRefill(Boss, true, false, 80));
        job.CountStock([("battery", 1)], 82);
        Assert.Equal(112, job.Due);
        job.Pause();
        job.CountStock([("battery", 1)], 112);
        Assert.Null(View(job).Refill);
        Assert.False(job.CanRefill(Boss, true, false, 112));
    }

    [Fact]
    public void ReloadKeepsDeadlineButNeedsAFreshCompleteStockCount()
    {
        var job = Parked();
        job.CountStock([("battery", 5)], 50);
        job = Reload(job);
        Assert.False(job.CanRefill(Boss, true, false, 80));
        job.CountStock([("battery", 20)], 80);
        Assert.True(job.CanRefill(Boss, true, false, 80));
        Assert.Throws<InvalidOperationException>(() => job.CountStock([("battery", 12), ("", 1)], 81));
        Assert.False(job.CanRefill(Boss, true, false, 81));
        Assert.Null(View(job).Refill);
    }

    [Fact]
    public void EmptyingAPartialVanKeepsTheDeadlineForTheNextFullOrder()
    {
        var job = Parked();
        job.CountStock([("battery", 20)], 50);
        job.CountStock([], 62);
        Assert.False(job.CanRefill(Boss, true, false, 80));
        Assert.Null(View(job).Refill);
        job.Depart(63);
        Assert.False(job.CanOrder(Boss, true, false, 79));
        Assert.True(job.CanOrder(Boss, true, false, 80));
        Assert.False(job.CanRefill(Boss, true, false, 80));
    }

    [Fact]
    public void RemovingOrEditingDoesNotDropOrDoubleChargeAnInflightRefill()
    {
        var job = Parked();
        job.CountStock([("battery", 20)], 50);
        job.RefillCargo = ["paid soil"];
        job.PendingPayment = new ManagerPayment { Amount = 45, Reference = "soil receipt" };
        job.Remove();
        job = Reload(job);
        Assert.True(View(job).HasVan);
        Assert.Equal("soil receipt", job.PendingPayment!.Reference);
        job.ConfirmPayment();
        Assert.Equal(45, job.LastPaid);
        Assert.Throws<InvalidOperationException>(() => job.Depart(85));
        Configure([job], Bunker, Boss, "bay", "Mart", new() { ["battery"] = 10 }, 90);
        job.CountStock([("battery", 1)], 95);
        Assert.Equal("paid soil", Assert.Single(job.RefillCargo));
        Assert.False(job.CanRefill(Boss, true, false, 130));
        Assert.Null(View(job).Refill);
    }
}
