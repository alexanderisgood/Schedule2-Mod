using Schedule2.Core.Logistics;
using Schedule2.Core.Market;
using System.Text.Json;
using Xunit;

namespace Schedule2.Tests;

public sealed class DispatchBoardTests
{
    [Theory]
    [InlineData(21, 4, 3, 7)]
    [InlineData(21, 8, 0, 8)]
    [InlineData(5, 0, 20, 5)]
    [InlineData(7, 0, 0, 0)]
    [InlineData(8, 1, null, 8)]
    [InlineData(8, 5, -1, 5)]
    [InlineData(int.MaxValue, 4, int.MaxValue, int.MaxValue)]
    public void VanLimitCountsMatchingStockOnce(int total, int aboard, int? free, int expected) =>
        Assert.Equal(expected, LoadPlan.Limit(total, aboard, free));

    [Theory]
    [InlineData(false, false, false, false, false, BayState.Free)]
    [InlineData(true, false, false, false, false, BayState.Parked)]
    [InlineData(false, true, false, false, true, BayState.Inbound)]
    [InlineData(true, true, false, false, false, BayState.Inbound)]
    [InlineData(true, true, false, true, false, BayState.Load)]
    [InlineData(true, true, false, true, true, BayState.Unload)]
    [InlineData(true, true, true, true, false, BayState.Blocked)]
    public void BaySignalUsesRealArrivalAndBlocker(bool occupied, bool assigned, bool blocked, bool arrived,
        bool unloading, BayState state) =>
        Assert.Equal(state, LoadPlan.State(occupied, assigned, blocked, arrived, unloading));

    [Theory]
    [InlineData("garage-bay-01", 1)]
    [InlineData("garage-bay-08", 8)]
    [InlineData("garage-bay-00", 0)]
    [InlineData("garage-bay-09", 9)]
    [InlineData("garage-bay-10", 10)]
    [InlineData("garage-bay-24", 24)]
    [InlineData("garage-bay-25", 0)]
    [InlineData("garage-bay-1/", 0)]
    [InlineData("garage-bay-0:", 0)]
    [InlineData("garage-bay-001", 0)]
    [InlineData("garage-bay-04extra", 0)]
    [InlineData("b1-garage", 0)]
    public void OnlyTheNumberedMotorPoolDocksAreAccepted(string id, int number) =>
        Assert.Equal(number, DispatchBoard.Number(id));

    [Fact]
    public void ReadOnlyProgressFollowsTheCurrentOperation()
    {
        var run = new DispatchBoard.Run { Stage = RunStage.Load, Quantity = 16, Aboard = 8 };
        Assert.Equal(8, run.Progress());
        run.Stage = RunStage.Deliver;
        run.Aboard = 16;
        Assert.Equal(16, run.Progress());
        run.Stage = RunStage.Unload;
        Assert.Equal(0, run.Progress());
        run.Stage = RunStage.Handoff;
        run.Delivered = 4;
        run.Aboard = 12;
        Assert.Equal(4, run.Progress());
    }

    [Fact]
    public void InvalidReportsDoNotReplaceTheLastValidState()
    {
        var row = new DispatchBoard.Run { Key = "driver", Driver = "Alice", Quantity = 9, Aboard = 5, Delivered = 4 };
        var board = new DispatchBoard { Drivers = new[] { row } };
        Assert.True(board.Valid());
        row.Delivered = 6;
        Assert.False(board.Valid());
        row.Delivered = -1;
        Assert.False(board.Valid());
        row.Delivered = 0;
        row.Stage = (RunStage)721;
        Assert.False(board.Valid());
        row.Stage = RunStage.Unload;
        row.Status = new string('x', 201);
        Assert.False(board.Valid());
        row.Status = "Unloading";
        board.Bays = new[] { new DispatchBoard.Bay { Number = 3 }, new DispatchBoard.Bay { Number = 3 } };
        Assert.False(board.Valid());
        board.Bays[1].Number = 4;
        Assert.True(board.Valid());
        var staff = new DispatchBoard.Staff { Name = "Ari", Role = "Botanist", Bunker = true };
        board.Crew = new[] { staff };
        Assert.True(board.Valid());
        Assert.False(staff.NeedsHelp());
        staff.Issue = true;
        Assert.True(staff.NeedsHelp());
        staff.Issue = false;
        staff.Unpaid = true;
        Assert.True(staff.NeedsHelp());
        staff.Note = new string('x', 121);
        Assert.False(board.Valid());
        staff.Note = "";
        board.Bays[1].State = (BayState)(-1);
        Assert.False(board.Valid());
    }

    [Fact]
    public void LabelsAreSingleLinePlainTextAndDoNotSplitSurrogates()
    {
        Assert.Equal("‹b›A B", DispatchBoard.Clean("<b>A\nB ", 30));
        Assert.Equal("A…", DispatchBoard.Clean("A🚚BC", 3));
        Assert.Equal("", DispatchBoard.Clean(null, 30));
    }

    [Fact]
    public void LargeCrewAndCustomBayNamesSurviveOutOfOrderCoopParts()
    {
        var board = new DispatchBoard
        {
            Crew = Enumerable.Range(1, 35).Select(n => new DispatchBoard.Staff
            {
                Name = "Worker " + n, Site = "Bunker", Role = "Delivery Driver", Note = new string('x',120)
            }).ToArray(),
            Bays = Enumerable.Range(1, GarageLayout.BayCount).Select(n => new DispatchBoard.Bay { Name = "Café " + n, Number = n }).ToArray(),
            Drivers = Enumerable.Range(1, 35).Select(n => new DispatchBoard.Run
            {
                Driver = "Driver " + n, Key = "ID" + n, Status = new string('x', 200), Quantity = 99, Aboard = 9
            }).ToArray()
        };
        var json = new JsonSerializerOptions { IncludeFields = true };
        var receiver = new GroupTransfer();
        var parts = GroupTransfer.Split(receiver.Ticket, JsonSerializer.Serialize(board, json)).Reverse().ToArray();
        Assert.True(parts.Length > 1);
        string? payload = null;
        foreach (var part in parts) payload = receiver.Receive(part);
        var result = JsonSerializer.Deserialize<DispatchBoard>(payload!, json)!;
        Assert.True(result.Valid());
        Assert.Equal("Worker 35", result.Crew[34].Name);
        Assert.Equal("Café 8", result.Bays[7].Name);
        Assert.Equal("Café 24", result.Bays[23].Name);
        Assert.Equal("Driver 35", result.Drivers[34].Driver);
    }

    [Fact]
    public void HandlerProgressRestartsTheWaitAndFinishingSuppressesIt()
    {
        var wait = new DockWait();
        for (int t = 0; t < 20; t++) Assert.False(wait.Due(t, t < 10 ? 40 : 20));
        Assert.False(wait.Due(20, 0));
        Assert.False(wait.Due(37, 20));
        for (int t = 38; t < 52; t++) Assert.False(wait.Due(t, 20));
        Assert.True(wait.Due(52, 20));
    }

    [Fact]
    public void MissingOrRewoundTicksDoNotCountTowardsTimeAtTheBay()
    {
        var wait = new DockWait();
        for (int t = 0; t <= 14; t++) Assert.False(wait.Due(t, 20));
        Assert.False(wait.Due(19, 20));
        Assert.False(wait.Due(5, 20));
        for (int i = 0; i < 40; i++) Assert.False(wait.Due(6, 20));
    }
}
