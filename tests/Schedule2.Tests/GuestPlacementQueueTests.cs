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
    public void FreshWrappersForOneNativeObjectReplaceOrCancelPendingWork()
    {
        var queue = new GuestPlacementQueue(target => ((Wrapper)target).Id);
        int version = 0;
        queue.Enqueue(new Wrapper(1), "b1", () => version = 1);
        queue.Enqueue(new Wrapper(1), "b2", () => version = 2);
        Assert.Equal((1, 0, 0), queue.DrainReady(_ => true, _ => true));
        Assert.Equal(2, version);

        queue.Enqueue(new Wrapper(1), "b3", () => version = 3);
        queue.Cancel(new Wrapper(1)); // A newer placement went straight to the game.
        Assert.Equal((0, 0, 0), queue.DrainReady(_ => true, _ => true));
        Assert.Equal(2, version);
    }

    [Fact]
    public void SupersededCallbackInCurrentDrainDoesNotOverwriteNewerPlacement()
    {
        var queue = new GuestPlacementQueue();
        var shelf = new object();
        int version = 0;
        queue.Enqueue(new object(), "grid", () =>
        {
            queue.Cancel(shelf);
            version = 2;
        });
        queue.Enqueue(shelf, "grid", () => version = 1);
        Assert.Equal((1, 0, 0), queue.DrainReady(_ => true, _ => true));
        Assert.Equal(2, version);
    }

    [Fact]
    public void SceneChangeCannotReplayOldItemsOrConsumeFollowUpWork()
    {
        var queue = new GuestPlacementQueue(target => ((Wrapper)target).Id);
        var history = new List<int>();
        queue.Enqueue(new Wrapper(1), "old", () =>
        {
            queue.Clear();
            queue.Enqueue(new Wrapper(2), "new", () => history.Add(2));
        });
        queue.Enqueue(new Wrapper(2), "old", () => history.Add(1));
        Assert.Equal((1, 1, 0), queue.DrainReady(_ => true, _ => true));
        Assert.Empty(history);
        Assert.Equal((1, 0, 0), queue.DrainReady(_ => true, _ => true));
        Assert.Equal(new[] { 2 }, history);
    }

    [Fact]
    public void FullQueueAcceptsANewerPlacementForAnExistingItem()
    {
        var queue = new GuestPlacementQueue();
        var item = new object();
        queue.Enqueue(item, "floor", () => { });
        for (int n = 1; n < GuestPlacementQueue.MaxEntries; n++)
            Assert.True(queue.Enqueue(new object(), "floor", () => { }));
        Assert.False(queue.Enqueue(new object(), "floor", () => { }));
        Assert.True(queue.Enqueue(item, "wall", () => { }));
        Assert.Equal((1, GuestPlacementQueue.MaxEntries - 1, 0), queue.DrainReady(p => p == "wall", _ => true));
    }

    private sealed class Wrapper
    {
        public int Id { get; }
        public Wrapper(int id) => Id = id;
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

    [Theory]
    [InlineData(nameof(Parents.Grid), 2, 5)]
    [InlineData(nameof(Parents.Surface), 3, 2)]
    [InlineData(nameof(Parents.Interop), 2, 5)]
    public void OnlyBunkerParentsQualifyAcrossArgumentLayouts(string methodName, int parent, int item)
    {
        var method = typeof(Parents).GetMethod(methodName)!;
        var known = Guid.NewGuid();
        var parents = new HashSet<Guid> { known };
        var args = new object?[6];
        args[item] = Guid.NewGuid().ToString();
        foreach (string other in new[] { "", Guid.Empty.ToString(), "invalid", Guid.NewGuid().ToString() })
        {
            args[parent] = other;
            Assert.Null(GuestPlacementQueue.FindParent(method, args, parents));
        }
        args[parent] = known.ToString("N");
        Assert.Equal(known.ToString("N"), GuestPlacementQueue.FindParent(method, args, parents));
        Assert.Null(GuestPlacementQueue.FindParent(method, args, new HashSet<Guid>()));
    }

    [Fact]
    public void NamedItemGuidCannotBeMistakenForABunkerParent()
    {
        var method = typeof(Parents).GetMethod(nameof(Parents.Surface))!;
        var known = Guid.NewGuid();
        var args = new object?[] { null, null, known.ToString(), Guid.NewGuid().ToString(), null, null };
        Assert.Null(GuestPlacementQueue.FindParent(method, args, new HashSet<Guid> { known }));
    }

    [Fact]
    public void NeverPatchesOutgoingWrapperIfRpcLogicIsMissing() =>
        Assert.Empty(GuestPlacementQueue.FindClientInitializers(typeof(WriterOnly),
            "RpcLogic___InitializeGridItem_Client_", "InitializeGridItem_Client", 6));

    private sealed class Parents
    {
        public void Grid(object conn, object instance, string gridGUID, object origin, int rotation, string GUID) { }
        public void Surface(object conn, object instance, string GUID, string surfaceGUID, object pos, object rot) { }
        public void Interop(object a, object b, string c, object d, int e, string f) { }
    }

    private sealed class WriterOnly
    {
        public void InitializeGridItem_Client(object a, object b, string c, object d, int e, string f) { }
        public void RpcWriter___Target_InitializeGridItem_Client_123(object a, object b, string c, object d, int e, string f) { }
    }

    private sealed class FakeGridItemWithRpc
    {
        public void InitializeGridItem_Client(object a, object b, string c, object d, int e, string f) { }
        public void RpcLogic___InitializeGridItem_Client_1883577149(object a, object b, string c, object d, int e, string f) { }
        public void RpcLogic___InitializeGridItem_Client_WrongArity(object a) { }
        public void RpcLogic___InitializeGridItem_Client_WrongTypes(object a, object b, int c, object d, int e, string f) { }
    }

    private sealed class FakeGridItemFallbackOnly
    {
        public void InitializeGridItem_Client(object a, object b, string c, object d, int e, string f) { }
    }
}
