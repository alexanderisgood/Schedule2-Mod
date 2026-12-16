using Schedule2.Core.Logistics;
using Schedule2.Core.Clinic;
using Xunit;
using static Schedule2.Core.Logistics.ManagerOrder;

namespace Schedule2.Tests;

public sealed class ManagerTests
{
    private const string Boss = IdPrefix + "1";

    [Theory]
    [InlineData(5000, 4890, true)]
    [InlineData(110, 0, true)]
    [InlineData(5000, 5000, false)]
    [InlineData(5000, 4999, false)]
    [InlineData(5000, 4880, false)]
    [InlineData(5000, 5110, false)]
    [InlineData(109, -1, false)]
    [InlineData(float.NaN, 4890, false)]
    public void DeliveryRequiresTheQuotedBankDebit(float before, float after, bool expected)
    {
        var payment = new ManagerPayment { Amount = 110 };
        Assert.Equal(expected, payment.Debited(before, after));
    }

    [Fact]
    public void DelayedPaymentNeedsTheSpecificVansReceipt()
    {
        var payment = new ManagerPayment { Amount = 110, Reference = "Bay 01 · 742" };
        Assert.True(payment.Matches("Bay 01 · 742", -110, 1));
        Assert.False(payment.Matches("Bay 01 · 741", -110, 1));
        Assert.False(payment.Matches("Bay 01 · 742", 110, 1));
        Assert.False(payment.Matches("Bay 01 · 742", -10, 1));
        Assert.False(payment.Matches("Bay 01 · 742", -110, 2));
        Assert.False(new ManagerPayment().Matches("", 0, 1));
    }

    [Fact]
    public void RemovalPreservesTheOriginalChargeAndCargoAcrossReloadWithoutReordering()
    {
        var job = Configure(new(), Bunker, Boss, "1", "Mart", Cart(), 30);
        job.Cargo = ["", "paid stock"];
        job.PendingPayment = new ManagerPayment { Amount = 110, Reference = "Bay 01 · 742" };
        job.Remove();
        var loaded = System.Text.Json.JsonSerializer.Deserialize<ManagerOrder>(
            System.Text.Json.JsonSerializer.Serialize(job))!;
        Assert.Empty(loaded.Employee);
        Assert.Empty(loaded.Store);
        Assert.Empty(loaded.Cart);
        Assert.False(loaded.Enabled);
        Assert.Equal("Bay 01 · 742", loaded.PendingPayment!.Reference);
        Assert.False(loaded.CanOrder(Boss, true, false, 180));
        loaded.ConfirmPayment();
        Assert.Equal(110, loaded.LastPaid);
        Assert.Equal(job.Cargo, loaded.Cargo);
        Assert.Throws<InvalidOperationException>(() => loaded.Depart(190));
        loaded.Cargo = [];
        loaded.Depart(200);
        Assert.Equal(0, loaded.Due);
        Assert.False(loaded.CanOrder(Boss, true, false, 600));
    }

    [Theory]
    [InlineData(Bunker)]
    [InlineData(Docks)]
    public void RemovingAndReplacingAnOrderDoesNotReplaceTheVanOrAnotherBay(string site)
    {
        var orders = new List<ManagerOrder>();
        var job = Configure(orders, site, Boss, "1", "Mart", Cart(), 10);
        var other = Configure(orders, site, Boss, "2", "Mart", Cart(), 10);
        job.Pause();
        job.VanId = "van";
        job.Cargo = ["one remaining"];
        job.Remove();
        Assert.True(other.CanOrder(Boss, true, false, 50));
        Assert.Equal(Cart(), other.Cart);
        Assert.Same(job, Configure(orders, site, Boss, "1", "Store", new() { ["pot"] = 1 }, 80));
        Assert.Equal(2, orders.Count);
        Assert.Equal("van", job.VanId);
        Assert.Equal("one remaining", Assert.Single(job.Cargo));
        Assert.False(job.CanOrder(Boss, true, false, 180));
        job.Cargo = [];
        job.Depart(200);
        Assert.False(job.CanOrder(Boss, true, false, 229));
        Assert.True(job.CanOrder(Boss, true, false, 230));
    }

    [Fact]
    public void EditingTheNextOrderCannotRetryAnUnconfirmedDebit()
    {
        var orders = new List<ManagerOrder>();
        var order = Configure(orders, Bunker, Boss, "1", "Mart", Cart(), 10);
        var debit = new ManagerPayment { Amount = 165.5f, Reference = "Bay 1 · abc" };
        order.PendingPayment = debit;
        order.Enabled = false;
        Assert.Same(order, Configure(orders, Bunker, Boss, "1", "Other", new() { ["pot"] = 1 }, 80));
        Assert.False(order.CanOrder(Boss, true, false, 200));
        Assert.Throws<InvalidOperationException>(() => order.Depart(200));
        Assert.Same(debit, order.PendingPayment);
        order.Cargo = new[] { "original purchase" };
        order.ConfirmPayment();
        order.ConfirmPayment();
        Assert.Equal(165.5f, order.LastPaid);
        Assert.Null(order.PendingPayment);
        Assert.False(order.CanOrder(Boss, true, false, 200));
        order.Cargo = Array.Empty<string>();
        order.Depart(200);
        Assert.False(order.CanOrder(Boss, true, false, 229));
        Assert.True(order.CanOrder(Boss, true, false, 230));
    }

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
    public void Saved1120MinuteCountdownRecoversWithoutReplacingOrderOrSkippingBayChecks()
    {
        const int now = 8120;
        var original = Configure(new(), Bunker, Boss, "bay", "Mart", Cart(), now + 1120 - LeadMinutes);
        var job = System.Text.Json.JsonSerializer.Deserialize<ManagerOrder>(
            System.Text.Json.JsonSerializer.Serialize(original))!;
        Assert.Equal(1120, job.Due - now);
        Assert.Equal(0, job.MinutesUntilDue(now));
        Assert.Equal(now, job.Due);
        Assert.False(job.CanOrder(Boss, true, true, now));
        Assert.False(job.CanOrder(Boss, false, false, now));
        Assert.False(job.CanOrder(Boss + "x", true, false, now));
        job.Enabled = false;
        Assert.False(job.CanOrder(Boss, true, false, now));
        job.Enabled = true;
        Assert.True(job.CanOrder(Boss, true, false, now + 1));
        Assert.Equal(Cart(), job.Cart);
        job.VanId = "delivered";
        Assert.False(job.CanOrder(Boss, true, false, now + 2));
        job.Depart(now + 3);
        Assert.Equal(30, job.MinutesUntilDue(now + 3));
        Assert.False(job.CanOrder(Boss, true, false, now + 32));
        Assert.True(job.CanOrder(Boss, true, false, now + 33));
    }

    [Theory]
    [InlineData(2355, 0, 5, 20)]
    [InlineData(2355, 0, 25, 0)]
    [InlineData(1250, 0, 1300, 20)]
    [InlineData(1250, 0, 1250, 30)]
    [InlineData(350, 1, 700, 0)]
    [InlineData(2100, 2, 815, 0)]
    public void NormalGameTimeRespectsMidnightPausesAndSleep(int start, int day, int clock, int expected)
    {
        int now = ClinicMemory.ToGameMinute(day, clock);
        var job = Configure(new(), Docks, Boss, "dock", "Mart", Cart(), ClinicMemory.ToGameMinute(0, start));
        int saved = job.Due;
        Assert.Equal(expected, job.MinutesUntilDue(now));
        Assert.Equal(expected == 0, job.CanOrder(Boss, true, false, now));
        Assert.Equal(saved, job.Due);
    }

    [Fact]
    public void ImpossibleDeadlineCannotBypassPaidCargoOrRequireAnotherLeadTime()
    {
        var job = Configure(new(), Bunker, Boss, "bay", "Mart", Cart(), 900);
        job.Due = int.MaxValue;
        job.Cargo = new[] { "already paid" };
        Assert.False(job.CanOrder(Boss, true, false, 100));
        Assert.Equal("already paid", job.Cargo[0]);
        job.Cargo = Array.Empty<string>();
        Assert.True(job.CanOrder(Boss, true, false, 101));
        Assert.Equal(101, job.Due);
        Assert.Equal(0, job.MinutesUntilDue(110));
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

    [Fact]
    public void FullVanCanOnlyTopUpItsOwnPartialStacks()
    {
        var cart = Cart();
        var stock = Stock();
        stock["bag"] = new("bag", "Bag", 20, 10, 5);
        Assert.Equal(0, Addition(cart, stock, 4, "pot", 1));
        Assert.Equal(0, Addition(cart, stock, 4, "bag", 20));
        Assert.Equal(1, Addition(cart, stock, 4, "soil", 1));
        Assert.Equal(9, Addition(cart, stock, 4, "soil", 10));
        cart["soil"] += Addition(cart, stock, 4, "soil", 10);
        Assert.Equal(0, Addition(cart, stock, 4, "soil", 1));
        Assert.Equal(0, Addition(cart, stock, 4, "soil", 10));
        Assert.Null(Quote(cart, stock, 4, out var price, out var slots));
        Assert.Equal(4, slots);
        Assert.Equal(260, price);

        cart["pot"]--;
        Assert.Equal(10, Addition(cart, stock, 4, "soil", 10));
        Assert.Equal(1, Addition(cart, stock, 4, "pot", 1));
    }

    [Fact]
    public void EachAddIsLimitedByRemainingStockAndRequestedQuantity()
    {
        var stock = Stock();
        var cart = new Dictionary<string, int>();
        stock["soil"] = new("soil", "Soil", 10, 13, 10.5f);
        Assert.Equal(10, Addition(cart, stock, 2, "soil", 10));
        cart["soil"] = 8;
        Assert.Equal(5, Addition(cart, stock, 2, "soil", 10));
        Assert.Equal(2, Addition(cart, stock, 1, "soil", 10));
        cart["soil"] = 13;
        Assert.Equal(0, Addition(cart, stock, 4, "soil", 1));
        Assert.Equal(0, Addition(cart, stock, 4, "soil", 10));
        Assert.Equal(1, Addition(cart, stock, 4, "pot", 1));
    }

    [Fact]
    public void InvalidSavedOrdersStayIntactUntilExplicitlyEdited()
    {
        var cart = Cart();
        var stock = Stock();
        Assert.NotNull(Quote(cart, stock, 3, out var price, out var slots));
        Assert.Equal(165.5f, price);
        Assert.Equal(4, slots);
        foreach (var capacity in new[] { -1, 0, 3 })
        {
            Assert.Equal(0, Addition(cart, stock, capacity, "soil", 10));
            Assert.Equal(0, Addition(cart, stock, capacity, "pot", 1));
        }
        stock["pot"] = new("pot", "Pot", 1, 1, 25);
        Assert.Equal(0, Addition(cart, stock, 8, "soil", 1));
        stock.Remove("pot");
        Assert.Equal(0, Addition(cart, stock, 8, "soil", 10));
        Assert.Equal(0, Addition(cart, stock, 8, "pot", 1));
        Assert.NotNull(Quote(cart, stock, 8, out price, out slots));
        Assert.Equal(0, slots);
        Assert.Equal(0, price);
        Assert.Equal(Cart(), cart);
    }

    [Fact]
    public void LargeStacksNeverWrapQuantityOrSlotCounts()
    {
        var stock = Stock();
        stock["soil"] = new("soil", "Soil", int.MaxValue, int.MaxValue, 1);
        var cart = new Dictionary<string, int> { ["soil"] = int.MaxValue - 1 };
        Assert.Equal(1, Addition(cart, stock, int.MaxValue, "soil", int.MaxValue));
        cart["pot"] = int.MaxValue;
        Assert.NotNull(Quote(cart, stock, int.MaxValue, out _, out _));
        Assert.Equal(0, Addition(cart, stock, int.MaxValue, "soil", int.MaxValue));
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
