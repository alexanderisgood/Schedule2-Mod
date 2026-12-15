using Schedule2.Core.Lab;
using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public sealed class GuestLabTests
{
    private static LabJobRequest Pick() => new()
    {
        Kind = LabActionKind.Assign, Ticket = Guid.NewGuid().ToString("N"),
        Worker = "chemist_04", Site = "bunker", Station = Guid.NewGuid().ToString(),
        Source = Guid.NewGuid().ToString(), Destination = Guid.NewGuid().ToString(), Input = LabRecipe.Cartridge
    };

    [Fact]
    public void HostResolvesBlotterAndLetsOnlyTheFirstPlayerCommit()
    {
        var first = Pick();
        var second = Pick();
        second.Station = first.Station;
        second.Worker = "chemist_05";
        var a = first.Resolve(first.Worker, first.Site, LabRecipe.BlotterStation)!;
        var b = second.Resolve(second.Worker, second.Site, LabRecipe.BlotterStation)!;
        Assert.True(a.Valid && b.Valid);
        Assert.NotEqual(a.Id, b.Id);
        Assert.NotEqual(first.Ticket, a.Id);
        Assert.True(a.CanAssign(Array.Empty<LabOrder>(), 3, 4));
        Assert.False(a.CanAssign(Array.Empty<LabOrder>(), 4, 4));
        Assert.False(b.CanAssign(new[] { a }, 0, 4));
        Assert.False(first.Resolve(first.Worker, first.Site, LabRecipe.BlotterStation)!.CanAssign(new[] { a }, 0, 4));
    }

    [Fact]
    public void RejectsChangedWorkerPropertyOrStationAndMalformedKeys()
    {
        var request = Pick();
        Assert.Null(request.Resolve("someone_else", request.Site, LabRecipe.BlotterStation));
        Assert.Null(request.Resolve(request.Worker, "old_property", LabRecipe.BlotterStation));
        Assert.Null(request.Resolve(request.Worker, request.Site, LabRecipe.PillPress));
        Assert.Null(request.Resolve(request.Worker, request.Site, ""));
        request.Destination = request.Station;
        Assert.False(request.Valid());
        request.Kind = LabActionKind.Recipes;
        request.Input = "";
        Assert.True(request.Valid());
        request.Source = Guid.Empty.ToString();
        Assert.False(request.Valid());
        request.Kind = LabActionKind.Stop;
        Assert.False(request.Valid());
        request.StopId = Guid.NewGuid().ToString();
        Assert.True(request.Valid());
        request.Kind = (LabActionKind)99;
        Assert.False(request.Valid());
        request.Kind = LabActionKind.View;
        request.Ticket = "";
        Assert.False(request.Valid());
    }

    [Fact]
    public void OnlyChemistsHaveAnActionableCrewRow()
    {
        var staff = new DispatchBoard.Staff { Name = "A", Role = "Chemist", ChemistId = "employee_1" };
        var board = new DispatchBoard { Crew = new[] { staff } };
        Assert.True(board.Valid());
        staff.Role = "Handler";
        Assert.False(board.Valid());
        staff.ChemistId = null;
        Assert.True(board.Valid());
    }
}
