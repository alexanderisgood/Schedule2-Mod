using System.Reflection;
using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public sealed class JoinConfigurationBatchTests
{
    private sealed class Replicator
    {
        internal readonly List<string> Changes = new();

        internal Action ReceiveObjectField(int fieldIndex, string item)
        {
            void Do() => Changes.Add($"{fieldIndex}={item}");
            return Do;
        }
    }

    private sealed class NativeReplicator(int pointer)
    {
        public IntPtr Pointer => new(pointer);

        public sealed class Listener(NativeReplicator owner, int index, Action apply)
        {
            public NativeReplicator __4__this => owner;
            public int fieldIndex => index >= 0 ? index : throw new InvalidOperationException();
            public void _ReceiveNPCField_g__Do_0() => apply();
        }
    }

    private static JoinConfigurationBatch Batch<T>() => new(10, JoinStringField.FindAll(typeof(T), null)
        .ToDictionary(entry => (MethodBase)entry.Value, entry => entry.Key));

    private static void Defer(JoinConfigurationBatch batch, Action listener) =>
        Assert.Null(batch.OnFailure(listener.Method, listener.Target!, new NullReferenceException(), 10, true));

    [Fact]
    public void NewerLockerAssignmentCancelsOnlyTheSameReplicatorAndField()
    {
        var first = new Replicator();
        var other = new Replicator();
        var batch = Batch<Replicator>();
        Defer(batch, first.ReceiveObjectField(0, "old locker"));
        Defer(batch, first.ReceiveObjectField(1, "independent"));
        Defer(batch, other.ReceiveObjectField(0, "other"));

        var current = first.ReceiveObjectField(0, "new locker");
        current();
        batch.OnSuccess(current.Method, current.Target!);
        var warnings = new List<string>();
        batch.Retry(() => true, warnings.Add);

        Assert.Equal(new[] { "0=new locker", "1=independent" }, first.Changes);
        Assert.Equal("0=other", Assert.Single(other.Changes));
        Assert.Contains("retried 2 deferred field(s)", Assert.Single(warnings));
    }

    [Fact]
    public void RepeatedFailuresRetryOnlyLatestValuesInDeliveryOrder()
    {
        var source = new Replicator();
        var batch = Batch<Replicator>();
        Defer(batch, source.ReceiveObjectField(0, "old"));
        Defer(batch, source.ReceiveObjectField(1, "other"));
        Defer(batch, source.ReceiveObjectField(0, "new"));

        batch.Retry(() => true, _ => { });

        Assert.Equal(new[] { "1=other", "0=new" }, source.Changes);
    }

    [Fact]
    public void NativeWrappersForTheSameObjectSharePendingAssignments()
    {
        var batch = Batch<NativeReplicator>();
        int stale = 0;
        var old = new NativeReplicator.Listener(new(42), 1, () => stale++);
        var current = new NativeReplicator.Listener(new(42), 1, () => { });
        Defer(batch, old._ReceiveNPCField_g__Do_0);
        Action applied = current._ReceiveNPCField_g__Do_0;
        batch.OnSuccess(applied.Method, applied.Target!);

        batch.Retry(() => true, Assert.Fail);
        Assert.Equal(0, stale);
    }

    [Fact]
    public void UnreadableCaptureKeepsSeparateListenersIndependent()
    {
        var batch = Batch<NativeReplicator>();
        var owner = new NativeReplicator(42);
        int calls = 0;
        Defer(batch, new NativeReplicator.Listener(owner, -1, () => calls++)._ReceiveNPCField_g__Do_0);
        Defer(batch, new NativeReplicator.Listener(owner, -1, () => calls++)._ReceiveNPCField_g__Do_0);
        batch.Retry(() => true, _ => { });
        Assert.Equal(2, calls);
    }
}
