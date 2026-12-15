using System.Reflection;
using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests
{
    public sealed class JoinStringFieldTests
    {
        private sealed class Replicator
        {
            public Action ReceiveStringField(Action apply)
            {
                void Do() => apply();
                return Do;
            }

            public Action ReceiveNPCField(Action apply)
            {
                void Do() => apply();
                return Do;
            }

            public Action ReceiveNumberField(Action apply)
            {
                void Do() => apply();
                return Do;
            }

            public Action ReceiveObjectListField(Action apply)
            {
                void Do() => apply();
                return Do;
            }

            public Action SendNPCField(Action apply)
            {
                void Do() => apply();
                return Do;
            }
        }

        private sealed class InteropReplicator
        {
            public sealed class DisplayClass
            {
                public void Method_Internal_Void_0() { }
                public void Other() { }
                public void _ReceiveStringField_g__Do_0(int field) { }
                public int _ReceiveStringField_g__Do_1() => 1;
                public static void _ReceiveStringField_g__Do_2() { }
            }

            public sealed class NpcDisplayClass
            {
                public void Method_Internal_Void_0() { }
            }
        }

        [Fact]
        public void FindsOnlyTheCapturedStringListener()
        {
            var source = new Replicator();
            var callback = JoinStringField.Find(typeof(Replicator), null);
            Assert.Equal(source.ReceiveStringField(() => { }).Method, callback);
            Assert.NotEqual(source.ReceiveNumberField(() => { }).Method, callback);
        }

        [Fact]
        public void FindsAllCapturedReceiveFieldListeners()
        {
            var source = new Replicator();
            var callbacks = JoinStringField.FindAll(typeof(Replicator), null).Values.ToList();

            Assert.Equal(4, callbacks.Count);
            Assert.Contains(source.ReceiveStringField(() => { }).Method, callbacks);
            Assert.Contains(source.ReceiveNPCField(() => { }).Method, callbacks);
            Assert.Contains(source.ReceiveNumberField(() => { }).Method, callbacks);
            Assert.Contains(source.ReceiveObjectListField(() => { }).Method, callbacks);
            Assert.DoesNotContain(source.SendNPCField(() => { }).Method, callbacks);
        }

        [Fact]
        public void NativeIdentityIsRequiredForObscuredNames()
        {
            var type = typeof(InteropReplicator);
            Assert.Null(JoinStringField.Find(type, null));
            Assert.Empty(JoinStringField.FindAll(type, null));

            var callback = JoinStringField.Find(type, m =>
                m.DeclaringType == typeof(InteropReplicator.DisplayClass) && m.Name == "Method_Internal_Void_0"
                    ? "<ReceiveStringField>g__Do|0"
                    : m.DeclaringType == typeof(InteropReplicator.NpcDisplayClass) && m.Name == "Method_Internal_Void_0"
                        ? "<ReceiveNPCField>g__Do|0"
                        : "<ReceiveNumberField>g__Do|0");
            Assert.Equal(typeof(InteropReplicator.DisplayClass), callback?.DeclaringType);
            Assert.Equal("Method_Internal_Void_0", callback?.Name);
            Assert.Null(JoinStringField.Find(type, _ => "<ReceiveStringField>g__Do|0"));

            var all = JoinStringField.FindAll(type, m =>
                m.DeclaringType == typeof(InteropReplicator.DisplayClass) && m.Name == "Method_Internal_Void_0"
                    ? "<ReceiveStringField>g__Do|0"
                    : m.DeclaringType == typeof(InteropReplicator.NpcDisplayClass) && m.Name == "Method_Internal_Void_0"
                        ? "<ReceiveNPCField>g__Do|0"
                        : null);
            Assert.Equal(2, all.Count);
            Assert.Contains(all.Values, m => m.DeclaringType == typeof(InteropReplicator.DisplayClass));
            Assert.Contains(all.Values, m => m.DeclaringType == typeof(InteropReplicator.NpcDisplayClass));
        }

        [Theory]
        [InlineData("<ReceiveStringField>g__Do|0", true)]
        [InlineData("_ReceiveStringField_g__Do_12", true)]
        [InlineData("<ReceiveStringField>g__Do|", false)]
        [InlineData("<ReceiveStringField>g__Do|0More", false)]
        [InlineData("<ReceiveStringField>g__Dont|0", false)]
        [InlineData("<SendStringField>g__Do|0", false)]
        [InlineData("RpcLogic___ReceiveStringField_2801973956", false)]
        [InlineData("Method_Internal_Void_0", false)]
        [InlineData(null, false)]
        public void LimitsScopeToKnownCallbackNames(string? name, bool match) =>
            Assert.Equal(match, JoinStringField.IsCallback(name));

        [Theory]
        [InlineData("<ReceiveItemField>g__Do|0", true)]
        [InlineData("<ReceiveNPCField>g__Do|0", true)]
        [InlineData("<ReceiveNumberField>g__Do|0", true)]
        [InlineData("<ReceiveObjectField>g__Do|0", true)]
        [InlineData("<ReceiveObjectListField>g__Do|0", true)]
        [InlineData("<ReceiveQualityField>g__Do|0", true)]
        [InlineData("<ReceiveRecipeField>g__Do|0", true)]
        [InlineData("<ReceiveRouteListField>g__Do|0", true)]
        [InlineData("<ReceiveStringField>g__Do|0", true)]
        [InlineData("_ReceiveNPCField_g__Do_0", true)]
        [InlineData("_ReceiveObjectListField_g__Do_4", true)]
        [InlineData("<ReceiveUnknownField>g__Do|0", false)]
        [InlineData("<ReceiveNpcField>g__Do|0", false)]
        [InlineData("<ReceiveNPCField>g__Other|0", false)]
        [InlineData("<ReceiveField>g__Do|0", false)]
        [InlineData("<Receive123Field>g__Do|0", false)]
        [InlineData("<SendNPCField>g__Do|0", false)]
        [InlineData("<ReceiveNPCField>g__Dont|0", false)]
        [InlineData("<ReceiveNPCField>g__Do|", false)]
        [InlineData("RpcLogic___ReceiveNPCField_1687693739", false)]
        [InlineData("Method_Internal_Void_0", false)]
        [InlineData(null, false)]
        public void MatchesAllConfigurationReplicatorFieldCallbacks(string? name, bool match) =>
            Assert.Equal(match, JoinStringField.IsFieldCallback(name));

        private static JoinConfigurationBatch NewBatch() => new(100,
            JoinStringField.FindAll(typeof(Replicator), null)
                .ToDictionary(entry => (MethodBase)entry.Value, entry => entry.Key));

        [Fact]
        public void FailedTextThenNpcAssignmentDoesNotStopLaterSettingsOrRetrySuccessfulListeners()
        {
            var batch = NewBatch();
            var source = new Replicator();
            var calls = new List<string>();
            var warnings = new List<string>();
            bool ready = false;
            Action text = source.ReceiveStringField(() =>
            {
                calls.Add("text");
                throw new NullReferenceException();
            });
            Action npc = source.ReceiveNPCField(() =>
            {
                calls.Add("npc");
                if (!ready) throw new Il2CppInterop.Runtime.Il2CppException("System.NullReferenceException: missing");
            });
            Action number = source.ReceiveNumberField(() => { calls.Add("number"); ready = true; });
            foreach (var listener in new[] { text, npc, number })
            {
                try { listener(); }
                catch (Exception error)
                {
                    Assert.Null(batch.OnFailure(listener.Method, listener.Target!, error, 100, true));
                }
            }
            batch.Retry(() => true, warnings.Add);
            batch.Retry(() => true, warnings.Add);
            Assert.Equal(new[] { "text", "npc", "number", "text", "npc" }, calls);
            string summary = Assert.Single(warnings);
            Assert.Contains("ReceiveStringField", summary);
            Assert.Contains("ReceiveNPCField", summary);
            Assert.Contains("1 still unavailable", summary);
        }

        [Fact]
        public void SeparateTargetsSharingAReceiverStopOnDisconnect()
        {
            var batch = NewBatch();
            var source = new Replicator();
            var calls = new List<int>();
            bool connected = true;
            foreach (int id in new[] { 1, 2, 3 })
            {
                Action field = source.ReceiveNPCField(() => { calls.Add(id); if (id == 2) connected = false; });
                Assert.Null(batch.OnFailure(field.Method, field.Target!, new NullReferenceException(), 100, true));
            }
            batch.Retry(() => connected, Assert.Fail);
            batch.Retry(() => true, Assert.Fail);
            Assert.Equal(new[] { 1, 2 }, calls);
        }

        [Fact]
        public void FinalizerDuringRetryCountsTheFailureOnlyOnce()
        {
            var batch = NewBatch();
            var warnings = new List<string>();
            var error = new NullReferenceException();
            Action field = null!;
            field = new Replicator().ReceiveNPCField(() =>
                Assert.Null(batch.OnFailure(field.Method, field.Target!, error, 100, true)));
            Assert.Null(batch.OnFailure(field.Method, field.Target!, error, 100, true));
            batch.Retry(() => true, warnings.Add);
            Assert.Contains("1 deferred field(s) (ReceiveNPCField), 1 still unavailable", Assert.Single(warnings));
            Assert.Same(error, batch.OnFailure(field.Method, field.Target!, error, 100, true));
        }

        [Fact]
        public void UnrelatedFailuresHostAndLaterFramesAreNotSuppressed()
        {
            var batch = NewBatch();
            var source = new Replicator();
            Action field = source.ReceiveNPCField(() => { });
            Action sender = source.SendNPCField(() => { });
            var missing = new NullReferenceException();
            var other = new InvalidOperationException();
            Assert.Same(missing, batch.OnFailure(sender.Method, sender.Target!, missing, 100, true));
            Assert.Same(missing, batch.OnFailure(field.Method, field.Target!, missing, 100, false));
            Assert.Same(missing, batch.OnFailure(field.Method, field.Target!, missing, 101, true));
            Assert.Same(other, batch.OnFailure(field.Method, field.Target!, other, 100, true));
            batch.Retry(() => true, Assert.Fail);
        }

        [Fact]
        public void FailedMetadataLookupDoesNotDiscardOtherCallbacks()
        {
            var errors = new List<Exception>();
            var callbacks = JoinStringField.FindAll(typeof(InteropReplicator), method =>
                method.Name == "Other" ? throw new InvalidOperationException() :
                method.DeclaringType == typeof(InteropReplicator.NpcDisplayClass)
                    ? "<ReceiveNPCField>g__Do|0" : "<ReceiveStringField>g__Do|0", errors.Add);
            Assert.IsType<InvalidOperationException>(Assert.Single(errors));
            Assert.Equal(typeof(InteropReplicator.NpcDisplayClass), callbacks["ReceiveNPCField"].DeclaringType);
            Assert.Equal(typeof(InteropReplicator.DisplayClass), callbacks["ReceiveStringField"].DeclaringType);
        }

        [Fact]
        public void AmbiguousTextCallbackDoesNotDiscardDistinctNpcCallback()
        {
            var callbacks = JoinStringField.FindAll(typeof(InteropReplicator), method =>
                method.DeclaringType == typeof(InteropReplicator.NpcDisplayClass)
                    ? "<ReceiveNPCField>g__Do|0" : "<ReceiveStringField>g__Do|0");
            Assert.Equal("ReceiveNPCField", Assert.Single(callbacks).Key);
        }

        [Fact]
        public void OnlyMissingReferencesAreRecoverable()
        {
            Assert.True(JoinStringField.IsMissingReference(new NullReferenceException()));
            Assert.True(JoinStringField.IsMissingReference(
                new Il2CppInterop.Runtime.Il2CppException("System.NullReferenceException: missing")));
            Assert.False(JoinStringField.IsMissingReference(new ArgumentNullException()));
            Assert.False(JoinStringField.IsMissingReference(new Exception("System.NullReferenceException: missing")));
            Assert.False(JoinStringField.IsMissingReference(
                new Il2CppInterop.Runtime.Il2CppException("OtherException: System.NullReferenceException: missing")));
        }
    }
}

namespace Il2CppInterop.Runtime
{
    internal sealed class Il2CppException(string message) : Exception(message);
}
