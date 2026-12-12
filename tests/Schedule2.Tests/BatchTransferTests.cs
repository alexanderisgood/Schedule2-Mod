using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public sealed class BatchTransferTests
{
    private const string One = "{\"Name\":\"Test · One\",\"Price\":50.0}";
    private const string Two = "{\"Price\":51.5,\"Name\":\"Test Two\"}";
    private static string Id(string json) => BatchTransfer.DescriptorId(BatchTransfer.Prefix, json);

    [Fact]
    public void FourteenBaseEntriesAndTwoSavedBatchesCanReconcileOutOfOrder()
    {
        var transfer = new BatchTransfer();
        var host = Enumerable.Range(0, 14).Select(i => $"base{i}").ToHashSet();
        var guest = new HashSet<string>(host);
        host.UnionWith(new[] { Id(One), Id(Two) });
        foreach (string id in host) transfer.Require(id);
        transfer.Require(Id(Two));
        Assert.Equal(2, transfer.Remaining);
        var requests = transfer.Requests().ToDictionary(r => BatchTransfer.RequestedId(r)!);
        string second = BatchTransfer.Reply(requests[Id(Two)], Two)!;
        bool Restore(string id, string json) => Id(json) == id && guest.Add(id);
        Assert.True(transfer.Receive(second, Restore));
        Assert.False(transfer.Receive(second, Restore));
        Assert.False(host.SetEquals(guest));
        string retry = Assert.Single(transfer.Requests());
        Assert.Equal(requests[Id(One)], retry);
        Assert.True(transfer.Receive(BatchTransfer.Reply(retry, One)!, Restore));
        Assert.Empty(transfer.Requests());
        Assert.True(host.SetEquals(guest));
    }

    [Fact]
    public void SessionAndHashMustMatchAndRestoreMustSucceed()
    {
        var current = new BatchTransfer();
        var previous = new BatchTransfer();
        current.Require(Id(One));
        previous.Require(Id(One));
        string request = current.Requests().Single();
        string response = BatchTransfer.Reply(request, One)!;
        var received = new List<string>();
        bool Reject(string id, string json) { received.Add(json); return false; }
        Assert.Null(BatchTransfer.Reply(request, Two));
        Assert.False(current.Receive(request + Two, Reject));
        Assert.False(previous.Receive(response, Reject));
        Assert.False(current.Receive(request, Reject));
        Assert.False(current.Receive(request + new string('x', BatchTransfer.MaxLength), Reject));
        Assert.Empty(received);
        Assert.False(current.Receive(response, Reject));
        Assert.Equal(One, Assert.Single(received));
        Assert.Equal(1, current.Remaining);
        Assert.True(current.Receive(response, (_, json) => json == One));
    }

    [Theory]
    [InlineData("")]
    [InlineData("schedule2:batch_")]
    [InlineData("schedule2:batch_3dad095b915e9afba2ab61fg")]
    [InlineData("other_mod:batch_3dad095b915e9afba2ab61f0")]
    [InlineData("schedule2:batch_3dad095b915e9afba2ab61f0/extra")]
    public void OnlyCanonicalBatchIdsCanBeRequested(string id)
    {
        var transfer = new BatchTransfer();
        transfer.Require(id);
        Assert.Empty(transfer.Requests());
        Assert.Null(BatchTransfer.RequestedId("R" + Guid.NewGuid().ToString("N") + id));
    }
}
