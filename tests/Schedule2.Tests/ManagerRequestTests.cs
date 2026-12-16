using System.Text.Json;
using Schedule2.Core.Logistics;
using Xunit;
using static Schedule2.Core.Logistics.ManagerOrder;

namespace Schedule2.Tests;

public sealed class ManagerRequestTests
{
    private const string WorkerId = IdPrefix + "1";
    private static ManagerRequest NewOrder() => new()
    {
        Kind = ManagerAction.Save, Site = Bunker, Worker = WorkerId, Dock = "bay1",
        Ticket = Guid.NewGuid().ToString("N"), Shop = "Mart", Cart = new() { ["soil"] = 10 }
    };

    private static ManagerOrder Create() => Configure(new(), Bunker, WorkerId, "bay1", "Mart", NewOrder().Cart, 1);
    private static ManagerBay View(ManagerOrder order) => ManagerBay.Capture("bay1", "Bay 1", WorkerId, order);

    [Theory]
    [InlineData(Bunker, 1, true)]
    [InlineData(Bunker, 2, true)]
    [InlineData(Bunker, 3, true)]
    [InlineData(Bunker, 0, false)]
    [InlineData(Bunker, 4, false)]
    [InlineData(Docks, 1, true)]
    [InlineData(Docks, 2, false)]
    public void ViewAndEditOnlyValidFloors(string site, int floor, bool valid)
    {
        var order = NewOrder();
        order.Site = site;
        order.GarageFloor = floor;
        Assert.Equal(valid, order.Valid());
        var view = new ManagerRequest { Site = site, GarageFloor = floor, Ticket = order.Ticket };
        Assert.Equal(valid, view.Valid());
    }

    [Theory]
    [InlineData(Bunker, true)]
    [InlineData(Docks, true)]
    [InlineData("bungalow", false)]
    [InlineData("DOCKSWAREHOUSE", false)]
    [InlineData(null, false)]
    public void RequestCanOpenWithoutALocalManagerOrSave(string? site, bool valid)
    {
        var request = new ManagerRequest { Site = site!, Ticket = Guid.NewGuid().ToString("N") };
        Assert.Equal(valid, request.Valid());
    }

    [Theory]
    [InlineData(ManagerAction.View)]
    [InlineData(ManagerAction.Hire)]
    [InlineData(ManagerAction.Call)]
    [InlineData(ManagerAction.Assign)]
    [InlineData(ManagerAction.Lockers)]
    [InlineData(ManagerAction.Catalog)]
    [InlineData(ManagerAction.Shops)]
    [InlineData(ManagerAction.Pause)]
    [InlineData(ManagerAction.Remove)]
    [InlineData((ManagerAction)99)]
    public void OnlySavingCanSupplyACart(ManagerAction kind)
    {
        var request = NewOrder();
        request.Kind = kind;
        request.Revision = View(Create()).Revision;
        request.Locker = Guid.NewGuid().ToString();
        Assert.False(request.Valid());
    }

    [Fact]
    public void RejectsInvalidActionsAndTicketOrWorkerIdentifiers()
    {
        var request = NewOrder();
        Assert.True(request.Valid());
        request.Ticket = Guid.Empty.ToString("N");
        Assert.False(request.Valid());
        request.Ticket = Guid.NewGuid().ToString("N");
        request.Worker = "schedule2_driver_1";
        Assert.False(request.Valid());
        request.Worker = WorkerId;
        request.Cart.Clear();
        request.Kind = (ManagerAction)42;
        Assert.False(request.Valid());
        request.Kind = ManagerAction.Assign;
        Assert.False(request.Valid());
        request.Locker = Guid.Empty.ToString();
        Assert.False(request.Valid());
        request.Locker = Guid.NewGuid().ToString();
        Assert.True(request.Valid());
    }

    [Theory]
    [InlineData("soil", 0)]
    [InlineData("soil", -1)]
    [InlineData("", 1)]
    [InlineData("  ", 1)]
    public void RejectsInvalidProposals(string item, int count)
    {
        var request = NewOrder();
        request.Cart[item] = count;
        Assert.False(request.Valid());
    }

    [Fact]
    public void RejectsMissingOrExcessiveOrders()
    {
        var request = NewOrder();
        request.Cart = null!;
        Assert.False(request.Valid());
        request.Cart = new();
        Assert.False(request.Valid());
        request.Cart = Enumerable.Range(0, 65).ToDictionary(i => i.ToString(), i => 1);
        Assert.False(request.Valid());
        request.Cart = new() { [new string('x', 129)] = 1 };
        Assert.False(request.Valid());
    }

    [Fact]
    public void TwoPeopleCannotCreateOrOverwriteTheSameOrderFromAnOldScreen()
    {
        var proposal = NewOrder();
        Assert.True(proposal.Matches(null));
        var jobs = new List<ManagerOrder>();
        ManagerOrder Apply() => Configure(jobs, Bunker, WorkerId, "bay1", "Mart", proposal.Cart, 20);
        var job = Apply();
        Assert.False(proposal.Matches(job));
        proposal.Revision = View(job).Revision;
        Assert.True(proposal.Matches(job));
        Assert.False(proposal.Matches(null));
        Apply();
        Assert.False(proposal.Matches(job));
        proposal.Revision = View(job).Revision;
        job.Pause();
        Assert.False(proposal.Matches(job));
        proposal.Revision = View(job).Revision;
        Assert.True(proposal.Matches(job));
        Assert.Single(jobs);
    }

    [Theory]
    [InlineData(ManagerAction.Pause)]
    [InlineData(ManagerAction.Remove)]
    public void ChangesMustMatchWorkerPropertyBayAndRevision(ManagerAction kind)
    {
        var job = Create();
        var request = NewOrder();
        request.Kind = kind;
        request.Cart.Clear();
        Assert.False(request.Valid());
        request.Revision = View(job).Revision;
        Assert.True(request.Valid());
        Assert.True(request.Matches(job));
        Assert.False(request.Matches(null));
        request.Site = Docks;
        Assert.False(request.Matches(job));
        request.Site = Bunker;
        request.Dock = "bay2";
        Assert.False(request.Matches(job));
        request.Dock = "bay1";
        request.Worker += "new";
        Assert.False(request.Matches(job));
        request.Worker = WorkerId;
        job.Pause();
        Assert.False(request.Matches(job));
        request.Revision = View(job).Revision;
        Assert.Equal(kind == ManagerAction.Remove, request.Matches(job));
    }

    [Fact]
    public void StaleConfirmationCannotRemoveAReplacementOrBeReplayed()
    {
        var job = Create();
        var jobs = new List<ManagerOrder> { job };
        var request = NewOrder();
        request.Cart.Clear();
        request.Kind = ManagerAction.Remove;
        request.Revision = View(job).Revision;
        Assert.True(request.Matches(job));
        Configure(jobs, Bunker, WorkerId, "bay1", "Mart", new() { ["pot"] = 2 }, 10);
        Assert.False(request.Matches(job));
        request.Revision = View(job).Revision;
        Assert.True(request.Matches(job));
        job.Remove();
        Assert.False(request.Matches(job));
        Assert.False(request.Matches(null));
        request.Revision = View(job).Revision;
        Assert.False(request.Valid());
        Assert.False(request.Matches(job));
    }

    [Fact]
    public void ARemovedOrderAcceptsANewCartEvenIfThePaidVanLeavesWhileEditing()
    {
        var job = Create();
        var stale = NewOrder();
        stale.Revision = View(job).Revision;
        job.VanId = "old";
        job.Cargo = ["stock"];
        job.Remove();
        var bay = View(job);
        Assert.True(bay.HasVan);
        Assert.False(bay.Enabled);
        Assert.Empty(bay.Cart);
        Assert.Empty(bay.Store);
        Assert.False(stale.Matches(job));
        var fresh = NewOrder();
        fresh.Revision = bay.Revision;
        Assert.True(fresh.Matches(job));
        Assert.True(fresh.Matches(null));
        Assert.False(fresh.Matches(Create()));
        job.Cargo = [];
        job.Depart(90);
        Assert.Equal("+ Set order", View(job).Status);
    }

    [Fact]
    public void DisplayDataIsIndependentOfHostCargoAndBankTransactions()
    {
        var job = Create();
        job.Cargo = ["private cargo"];
        job.VanId = "private van";
        job.PendingPayment = new ManagerPayment { Reference = "receipt", Amount = 100 };
        var bay = View(job);
        Assert.True(bay.HasVan);
        Assert.Contains("Checking bank", bay.Status);
        bay.Cart["soil"] = 100;
        Assert.Equal(10, job.Cart["soil"]);
        var options = new JsonSerializerOptions { IncludeFields = true };
        var dto = JsonSerializer.Serialize(bay, options);
        Assert.DoesNotContain("private", dto);
        Assert.DoesNotContain("receipt", dto);
        job.ConfirmPayment();
        Assert.Equal(100, View(job).LastPaid);
        Assert.Equal(bay.Revision, View(job).Revision);
        Assert.DoesNotContain(bay.Revision, JsonSerializer.Serialize(job, options));
    }

    [Fact]
    public void ReplacementManagerSeesTheVanWithoutInheritingOrders()
    {
        var job = Create();
        job.VanId = "parked";
        job.LastPaid = 100;
        var menu = ManagerBay.Capture(job.Dock, "Bay 1", WorkerId + "new", job);
        Assert.True(menu.HasVan);
        Assert.False(menu.Enabled);
        Assert.Empty(menu.Store);
        Assert.Empty(menu.Cart);
        Assert.Equal(0, menu.LastPaid);
        Assert.Equal(View(job).Revision, menu.Revision);
    }
}
