using System;
using System.Collections.Generic;
using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public sealed class GuestPlacementQueueTests
{
    [Fact]
    public void ReplaysOnlyEntriesWhoseParentGuidIsReady()
    {
        var queue = new GuestPlacementQueue();
        var shelf = new object();
        var pot = new object();
        var replayed = new List<string>();

        Assert.True(queue.Enqueue(shelf, "grid-b3", () => replayed.Add("shelf")));
        Assert.True(queue.Enqueue(pot, "grid-b2", () => replayed.Add("pot")));
        Assert.Equal(2, queue.Count);

        var first = queue.DrainReady(guid => guid == "grid-b3", _ => true);
        Assert.Equal((1, 1, 0), first);
        Assert.Equal(new[] { "shelf" }, replayed);

        var second = queue.DrainReady(guid => guid == "grid-b2", _ => true);
        Assert.Equal((1, 0, 0), second);
        Assert.Equal(new[] { "shelf", "pot" }, replayed);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void DeduplicatesByTargetAndKeepsLatestReplay()
    {
        var queue = new GuestPlacementQueue();
        var station = new object();
        int version = 0;

        Assert.True(queue.Enqueue(station, "grid-b3", () => version = 1));
        Assert.True(queue.Enqueue(station, "grid-b1", () => version = 2));
        Assert.Equal(1, queue.Count);

        var result = queue.DrainReady(guid => guid == "grid-b1", _ => true);
        Assert.Equal((1, 0, 0), result);
        Assert.Equal(2, version);
    }

    [Fact]
    public void DropsDestroyedTargetsAndIsolatesReplayErrors()
    {
        var queue = new GuestPlacementQueue();
        var alive = new object();
        var destroyed = new object();
        var failing = new object();
        var ran = new List<string>();
        var errors = new List<string>();

        queue.Enqueue(destroyed, "grid-b3", () => ran.Add("destroyed"));
        queue.Enqueue(failing, "grid-b3", () => throw new InvalidOperationException("boom"));
        queue.Enqueue(alive, "grid-b3", () => ran.Add("alive"));

        var result = queue.DrainReady(
            _ => true,
            target => !ReferenceEquals(target, destroyed),
            (guid, ex) => errors.Add($"{guid}:{ex.Message}"));

        Assert.Equal((1, 0, 2), result);
        Assert.Equal(new[] { "alive" }, ran);
        Assert.Equal(new[] { "grid-b3:boom" }, errors);
        Assert.False(queue.IsReplaying);
    }

    [Fact]
    public void ClearDuringReplayAbortsRemainingEntriesSafely()
    {
        var queue = new GuestPlacementQueue();
        var first = new object();
        var second = new object();
        bool secondRan = false;

        queue.Enqueue(first, "grid-b3", () =>
        {
            Assert.True(queue.IsReplaying);
            queue.Clear();
        });
        queue.Enqueue(second, "grid-b3", () => secondRan = true);

        var result = queue.DrainReady(_ => true, _ => true);
        Assert.Equal((1, 0, 0), result);
        Assert.False(secondRan);
        Assert.False(queue.IsReplaying);
    }

    [Fact]
    public void FindsFishNetRpcLogicBeforeFallbackInitializer()
    {
        var rpcMethods = GuestPlacementQueue.FindClientInitializers(
            typeof(FakeGridItemWithRpc),
            "RpcLogic___InitializeGridItem_Client_",
            "InitializeGridItem_Client",
            parameterCount: 6);
        Assert.Single(rpcMethods);
        Assert.Equal(nameof(FakeGridItemWithRpc.RpcLogic___InitializeGridItem_Client_1883577149), rpcMethods[0].Name);

        var fallbackMethods = GuestPlacementQueue.FindClientInitializers(
            typeof(FakeGridItemFallbackOnly),
            "RpcLogic___InitializeGridItem_Client_",
            "InitializeGridItem_Client",
            parameterCount: 6);
        Assert.Single(fallbackMethods);
        Assert.Equal(nameof(FakeGridItemFallbackOnly.InitializeGridItem_Client), fallbackMethods[0].Name);
    }

    private sealed class FakeGridItemWithRpc
    {
        public void InitializeGridItem_Client(object a, object b, string c, object d, int e, string f) { }
        public void RpcLogic___InitializeGridItem_Client_1883577149(object a, object b, string c, object d, int e, string f) { }
        public void RpcLogic___InitializeGridItem_Client_WrongArity(object a) { }
    }

    private sealed class FakeGridItemFallbackOnly
    {
        public void InitializeGridItem_Client(object a, object b, string c, object d, int e, string f) { }
    }
}
