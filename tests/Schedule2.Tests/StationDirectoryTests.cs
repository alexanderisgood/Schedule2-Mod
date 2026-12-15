using System;
using Schedule2.Core.Lab;
using Xunit;

namespace Schedule2.Tests;

public sealed class StationDirectoryTests
{
    [Fact]
    public void MatchesByGuidOrNetworkObjectIdAndRejectsUnknownEquipment()
    {
        var dir = new StationDirectory();
        string blotterGuid = Guid.NewGuid().ToString("D");
        string pressGuid = Guid.NewGuid().ToString("D");

        Assert.True(dir.Record(new StationIdentityRecord
        {
            Station = blotterGuid,
            NetId = 412,
            Equipment = LabRecipe.BlotterStation
        }));
        Assert.True(dir.Record(new StationIdentityRecord
        {
            Station = pressGuid,
            NetId = 413,
            Equipment = LabRecipe.PillPress
        }));

        // Rejects real clocks, empty GUIDs, malformed GUIDs, and invalid net IDs.
        Assert.False(dir.Record(new StationIdentityRecord { Station = Guid.NewGuid().ToString("D"), NetId = 500, Equipment = "grandfatherclock" }));
        Assert.False(dir.Record(new StationIdentityRecord { Station = Guid.Empty.ToString("D"), NetId = 501, Equipment = LabRecipe.BlotterStation }));
        Assert.False(dir.Record(new StationIdentityRecord { Station = "not-a-guid", NetId = 502, Equipment = LabRecipe.BlotterStation }));
        Assert.False(dir.Record(new StationIdentityRecord { Station = Guid.NewGuid().ToString("D"), NetId = -2, Equipment = LabRecipe.BlotterStation }));
        Assert.Equal(2, dir.Count);

        // Matches orphaned bunker Blotter Station with empty/missing GUID via exact NetworkObject.ObjectId.
        Assert.True(dir.TryMatch(null, 412, out var byNet));
        Assert.Equal(blotterGuid, byNet?.Station);
        Assert.Equal(LabRecipe.BlotterStation, byNet?.Equipment);

        // Matches normal replicated station by GUID even if NetId is unavailable.
        Assert.True(dir.TryMatch(pressGuid, -1, out var byGuid));
        Assert.Equal(LabRecipe.PillPress, byGuid?.Equipment);

        // Never matches an unrelated clock.
        Assert.False(dir.TryMatch(Guid.NewGuid().ToString("D"), 999, out _));
        Assert.False(dir.TryMatch(null, -1, out _));
    }

    [Fact]
    public void UpdatingNetworkIdReplacesStaleMapping()
    {
        var dir = new StationDirectory();
        string guid = Guid.NewGuid().ToString("D");

        Assert.True(dir.Record(new StationIdentityRecord { Station = guid, NetId = 100, Equipment = LabRecipe.BlotterStation }));
        Assert.True(dir.Record(new StationIdentityRecord { Station = guid, NetId = 200, Equipment = LabRecipe.BlotterStation }));

        Assert.False(dir.TryMatch(null, 100, out _));
        Assert.True(dir.TryMatch(null, 200, out var updated));
        Assert.Equal(guid, updated?.Station);
    }

    private static StationIdentityRecord Station(int netId) => new()
    {
        Station = Guid.NewGuid().ToString("D"), NetId = netId, Equipment = LabRecipe.PillPress
    };

    [Fact]
    public void AReusedSpawnCannotStealOrDeleteTheReplacementMapping()
    {
        var directory = new StationDirectory();
        var old = Station(15);
        var next = Station(15);
        Assert.True(directory.Record(old));
        Assert.True(directory.Record(next));
        Assert.False(directory.TryMatch(old.Station, -1, out _));
        Assert.False(directory.TryMatch(old.Station, 15, out _));
        old.NetId = 16;
        Assert.True(directory.Record(old));
        Assert.True(directory.TryMatch(null, 15, out var replacement));
        Assert.Equal(next.Station, replacement?.Station);
        Assert.Equal(2, directory.Count);
    }

    [Fact]
    public void OnlyAMissingGuidAllowsNetworkOnlyRecovery()
    {
        var directory = new StationDirectory();
        var record = Station(0);
        Assert.True(directory.Record(record));
        Assert.True(directory.TryMatch(Guid.Empty.ToString("D"), 0, out _));
        Assert.True(directory.TryMatch("", 0, out _));
        Assert.True(directory.TryMatch(record.Station.ToUpperInvariant(), -1, out _));
        Assert.False(directory.TryMatch("bad", 0, out _));
        Assert.False(directory.TryMatch(Guid.NewGuid().ToString("D"), 0, out _));
        Assert.False(directory.TryMatch(record.Station, 42, out _));
        Assert.False(directory.TryMatch(null, -1, out _));
    }

    [Fact]
    public void AnExistingGuestPromptCannotFollowAReusedSpawnOrConflictingLocalItem()
    {
        var directory = new StationDirectory();
        var station = Station(55);
        Assert.True(directory.Record(station));
        bool Confirmed(string? guid = null, string? item = null) =>
            directory.Confirms(station.Station, station.Equipment, guid, 55, item);
        Assert.True(Confirmed());
        Assert.True(Confirmed(station.Station, StationDirectory.DonorClockId));
        Assert.False(Confirmed(Guid.NewGuid().ToString("D")));
        Assert.False(Confirmed(item: "storagerackmedium"));
        Assert.False(Confirmed(item: LabRecipe.BlotterStation));
        Assert.True(directory.Record(Station(55)));
        Assert.False(Confirmed());
        directory = new StationDirectory();
        Assert.False(Confirmed());
    }

    [Fact]
    public void RosterPublishesOnlyCompleteRepliesToTheCurrentRequest()
    {
        var request = new StationRoster();
        var first = new[] { Station(10) };
        var second = new[] { Station(11) };
        Assert.Null(request.Receive(Guid.NewGuid(), 0, 1, first));
        Assert.Null(request.Receive(request.Ticket, 1, 2, second));
        Assert.Null(request.Receive(request.Ticket, 1, 2, second));
        Assert.Null(request.Receive(request.Ticket, 0, 1, first));
        var directory = request.Receive(request.Ticket, 0, 2, first);
        Assert.NotNull(directory);
        Assert.Equal(2, directory.Count);
        Assert.Null(request.Receive(request.Ticket, 0, 2, first));

        var empty = new StationRoster();
        var page = Assert.Single(StationDirectory.Chunk(Array.Empty<StationIdentityRecord>()));
        Assert.Null(empty.Receive(request.Ticket, 0, 1, first));
        var cleared = empty.Receive(empty.Ticket, 0, 1, page);
        Assert.NotNull(cleared);
        Assert.False(cleared.TryMatch(null, 10, out _));
        Assert.Equal(0, cleared.Count);
    }

    [Fact]
    public void InvalidOversizeAndConflictingRepliesCannotPublish()
    {
        var request = new StationRoster();
        var row = Station(10);
        Assert.Null(request.Receive(request.Ticket, 0, StationRoster.MaxParts + 1, new[] { row }));
        Assert.Null(request.Receive(request.Ticket, 0, 1, Enumerable.Range(0, 9).Select(Station).ToArray()));
        Assert.Null(request.Receive(request.Ticket, 0, 2, Array.Empty<StationIdentityRecord>()));
        Assert.Null(request.Receive(request.Ticket, 0, 1, new[] { row, Station(10) }));
        var invalid = new StationRoster();
        Assert.Null(invalid.Receive(invalid.Ticket, 0, 1, new[] { Station(-2) }));
    }

    [Theory]
    [InlineData(null, LabRecipe.BlotterStation, true)]
    [InlineData("", LabRecipe.BlotterStation, true)]
    [InlineData("grandfatherclock", LabRecipe.BlotterStation, true)]
    [InlineData(LabRecipe.BlotterStation, LabRecipe.BlotterStation, true)]
    [InlineData(LabRecipe.PillPress, LabRecipe.BlotterStation, false)]
    [InlineData("storagerackmedium", LabRecipe.BlotterStation, false)]
    public void ValidatesTargetItemCompatibility(string? itemId, string expectedEquipment, bool compatible)
    {
        Assert.Equal(compatible, StationDirectory.IsCompatibleTargetItem(itemId, expectedEquipment));
    }

    [Fact]
    public void ChunksValidRosterEntriesIntoBoundedBatches()
    {
        var list = new StationIdentityRecord[19];
        for (int i = 0; i < 18; i++)
        {
            list[i] = new StationIdentityRecord
            {
                Station = Guid.NewGuid().ToString("D"),
                NetId = 1000 + i,
                Equipment = i % 2 == 0 ? LabRecipe.BlotterStation : LabRecipe.PillPress
            };
        }
        list[18] = new StationIdentityRecord { Station = "", NetId = -5, Equipment = "invalid" };

        var chunks = StationDirectory.Chunk(list, maxPerChunk: 8);
        Assert.Equal(3, chunks.Count);
        Assert.Equal(8, chunks[0].Length);
        Assert.Equal(8, chunks[1].Length);
        Assert.Equal(2, chunks[2].Length);
    }
}
