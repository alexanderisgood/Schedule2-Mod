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

            public Action ReceiveNumberField(Action apply)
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
        public void NativeIdentityIsRequiredForObscuredNames()
        {
            var type = typeof(InteropReplicator);
            Assert.Null(JoinStringField.Find(type, null));
            var callback = JoinStringField.Find(type, m => m.Name == "Method_Internal_Void_0"
                ? "<ReceiveStringField>g__Do|0" : "<ReceiveNumberField>g__Do|0");
            Assert.Equal("Method_Internal_Void_0", callback?.Name);
            Assert.Null(JoinStringField.Find(type, _ => "<ReceiveStringField>g__Do|0"));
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
