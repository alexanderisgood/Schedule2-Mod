using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using S1API.Logging;
using Schedule2.Core.Coop;

namespace Schedule2.Properties
{
    // MapExpansions runs on IL2CPP. The generated FishNet and Il2CppSystem assemblies
    // only exist on the player's machine. Resolve their signatures once, at load time.
    internal sealed class BunkerBroadcast
    {
        private static readonly Log Logger = new("Schedule2.Join");
        private static readonly Lazy<Type> Packet = new(CreatePacketType);
        private readonly Type _packet = Packet.Value;
        private readonly MethodInfo _read, _write;
        private readonly object _reliable, _writer, _reader;
        private object? _client, _server, _fromHost, _fromClient;
        private MethodInfo? _toHost, _toClient, _lookupPeer;
        private string? _sending, _received;

        private static Type Native(string name) =>
            GameBridge.GetGameType(name) ?? throw new TypeLoadException(name);

        private static object Member(object value, string name) =>
            GameBridge.GetMember(value, name) ?? throw new MissingMemberException(value.GetType().Name, name);

        private static Type CreatePacketType()
        {
            // FishNet needs a distinct, stable IBroadcast identifier on both machines.
            var parent = Native("Il2CppSystem.Object");
            var injector = Native("Il2CppInterop.Runtime.Injection.ClassInjector");
            var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Schedule2.BunkerMessages"),
                AssemblyBuilderAccess.Run);
            var type = assembly.DefineDynamicModule("Bunker").DefineType("Schedule2.BunkerLayoutV1",
                TypeAttributes.Public | TypeAttributes.Sealed, parent);

            // Interop wraps existing native instances through .ctor(IntPtr).
            var pointer = new[] { typeof(IntPtr) };
            var baseCtor = parent.GetConstructor(pointer) ?? throw new MissingMethodException(parent.FullName, ".ctor(IntPtr)");
            var ctor = type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, pointer);
            var il = ctor.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Call, baseCtor);
            il.Emit(OpCodes.Ret);

            // FishNet's generated RegisterBroadcast<T> retains the CLR new() constraint.
            // New packets must allocate the injected class and initialise its managed handle.
            var allocate = injector.GetMethod("DerivedConstructorPointer")!.MakeGenericMethod(type);
            var initialize = injector.GetMethod("DerivedConstructorBody")!;
            var create = type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, Type.EmptyTypes);
            il = create.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, allocate);
            il.Emit(OpCodes.Call, baseCtor);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, initialize);
            il.Emit(OpCodes.Ret);

            var contract = Native("Il2CppFishNet.Broadcast.IBroadcast");
            var implements = Native("Il2CppInterop.Runtime.Attributes.Il2CppImplementsAttribute");
            type.SetCustomAttribute(new CustomAttributeBuilder(implements.GetConstructor(new[] { typeof(Type[]) })!,
                new object[] { new[] { contract } }));
            var result = type.CreateType()!;
            injector.GetMethod("RegisterTypeInIl2Cpp", new[] { typeof(Type) })!.Invoke(null, new object[] { result });
            return result;
        }

        internal BunkerBroadcast()
        {
            _reliable = Enum.Parse(Native("Il2CppFishNet.Transporting.Channel"), "Reliable");
            _write = Native("Il2CppFishNet.Serializing.Writer").GetMethod("WriteString", new[] { typeof(string) })
                ?? throw new MissingMethodException("FishNet Writer.WriteString");
            _read = Native("Il2CppFishNet.Serializing.Reader").GetMethod("ReadString", Type.EmptyTypes)
                ?? throw new MissingMethodException("FishNet Reader.ReadString");
            _writer = Serializer("GenericWriter", "Write", nameof(WriteMessage));
            _reader = Serializer("GenericReader", "Read", nameof(ReadMessage));
        }

        private object NewPacket() => Activator.CreateInstance(_packet)!;

        private object Serializer(string store, string name, string callback)
        {
            var type = Native("Il2CppFishNet.Serializing." + store + "`1").MakeGenericType(_packet);
            var property = type.GetProperty(name);
            var field = type.GetField(name);
            var handler = Adapt(property?.PropertyType ?? field?.FieldType ??
                throw new MissingMemberException(type.Name, name), callback);
            if (property != null) property.SetValue(null, handler);
            else field!.SetValue(null, handler);
            return handler;
        }

        // Il2CppInterop checks each delegate parameter against the native signature.
        private object Adapt(Type nativeDelegate, string callback)
        {
            var args = nativeDelegate.GetGenericArguments();
            var signature = callback == nameof(ReadMessage) ? typeof(Func<,>) :
                args.Length == 1 ? typeof(Action<>) : typeof(Action<,>);
            var method = GetType().GetMethod(callback, BindingFlags.NonPublic | BindingFlags.Instance)!;
            var handler = method.MakeGenericMethod(args).CreateDelegate(signature.MakeGenericType(args), this);
            var convert = Native("Il2CppInterop.Runtime.DelegateSupport").GetMethod("ConvertDelegate")!;
            return convert.MakeGenericMethod(nativeDelegate).Invoke(null, new object[] { handler })
                ?? throw new InvalidOperationException("Could not bind " + callback);
        }

        private MethodInfo Broadcast(object manager, string name, int count) =>
            manager.GetType().GetMethods().Single(m => m.Name == name && m.IsGenericMethodDefinition &&
                m.GetGenericArguments().Length == 1 && m.GetParameters() is var p && p.Length == count &&
                (name != "Broadcast" || (count == 2 ? p[0].ParameterType.IsGenericParameter :
                    p[0].ParameterType.FullName == "Il2CppFishNet.Connection.NetworkConnection" &&
                    p[1].ParameterType.IsGenericParameter && p[2].ParameterType == typeof(bool))) &&
                (name != "Broadcast" || p[count - 1].ParameterType == _reliable.GetType())).MakeGenericMethod(_packet);

        internal bool Bind()
        {
            var manager = Native("Il2CppFishNet.InstanceFinder").GetProperty("NetworkManager")!.GetValue(null);
            if (manager == null) return false;
            var client = Member(manager, "ClientManager");
            var server = Member(manager, "ServerManager");
            if (_client != null && _server != null && client.Equals(_client) && server.Equals(_server)) return true;
            Unbind();
            var listenClient = Broadcast(client, "RegisterBroadcast", 1);
            var listenServer = Broadcast(server, "RegisterBroadcast", 2);
            _toHost = Broadcast(client, "Broadcast", 2);
            _toClient = Broadcast(server, "Broadcast", 4);
            _fromHost ??= Adapt(listenClient.GetParameters()[0].ParameterType, nameof(ReceiveLayout));
            _fromClient ??= Adapt(listenServer.GetParameters()[0].ParameterType, nameof(ReceiveReceipt));
            listenClient.Invoke(client, new[] { _fromHost });
            _client = client;
            try
            {
                listenServer.Invoke(server, new[] { _fromClient, true });
                _server = server;
            }
            catch { Unbind(); throw; }
            Logger.Msg("Bunker snapshot channel registered.");
            return true;
        }

        internal void Unbind()
        {
            void Remove(object? manager, object? callback)
            {
                if (manager == null || callback == null) return;
                try { Broadcast(manager, "UnregisterBroadcast", 1).Invoke(manager, new[] { callback }); }
                catch (Exception error) { Logger.Warning("Closing bunker channel: " + error.GetBaseException().Message); }
            }
            Remove(_server, _fromClient);
            Remove(_client, _fromHost);
            _server = _client = null;
            _lookupPeer = null;
            _received = _sending = null;
        }

        internal object Peer(int peer) => ConnectionFor(peer)
            ?? throw new InvalidOperationException("Waiting for an authenticated joining player.");

        internal object? ConnectionFor(int? peer)
        {
            if (peer == null)
                return _client != null && GameBridge.GetMember(_client, "Connection") is { } local &&
                    Authenticated(local) ? local : null;
            if (_server == null) return null;
            var clients = Member(_server, "Clients");
            var lookup = _lookupPeer ??= clients.GetType().GetMethods().FirstOrDefault(m => m.Name == "TryGetValue" &&
                m.GetParameters() is var p && p.Length == 2 && p[0].ParameterType == typeof(int) &&
                p[1].ParameterType.IsByRef);
            var values = new object?[] { peer.Value, null };
            var connection = lookup == null
                ? clients.GetType().GetMethod("get_Item", new[] { typeof(int) })?.Invoke(clients, new object[] { peer.Value })
                : lookup.Invoke(clients, values) is true ? values[1] : null;
            return connection != null && Authenticated(connection) && (int)Member(connection, "ClientId") == peer
                ? connection : null;
        }

        internal void ToClient(int peer, string message) =>
            Send(_server!, _toClient!, message, new[] { Peer(peer), NewPacket(), true, _reliable });

        internal bool TryToHost(string message)
        {
            // The Unity scene can outlive the FishNet connection during teardown.
            if (ConnectionFor(null) == null) return false;
            Send(_client!, _toHost!, message, new[] { NewPacket(), _reliable });
            return true;
        }

        private static bool Authenticated(object connection) =>
            GameBridge.GetMember(connection, "Authenticated") is true && GameBridge.GetMember(connection, "IsHost") is not true;

        // FishNet serializes and dispatches broadcasts synchronously. Keep the string
        // in managed memory across that call, independent of native wrapper identity.
        private void Send(object manager, MethodInfo method, string message, object[] args)
        {
            if (_sending != null || message.Length > CoopLink.MaxLength) throw new InvalidOperationException("Invalid co-op message.");
            _sending = message;
            try
            {
                method.Invoke(manager, args);
                if (_sending != null) throw new InvalidOperationException("FishNet did not serialize the bunker message.");
            }
            finally { _sending = null; }
        }

        private void WriteMessage<TWriter, TPacket>(TWriter writer, TPacket packet)
        {
            var content = _sending ?? throw new InvalidOperationException("Missing bunker message.");
            _sending = null;
            _write.Invoke(writer, new object[] { content });
        }

        private TPacket ReadMessage<TReader, TPacket>(TReader reader)
        {
            _received = null;
            if (_read.Invoke(reader, null) is string text && text.Length is > 0 and <= CoopLink.MaxLength) _received = text;
            return (TPacket)NewPacket();
        }

        private void ReceiveLayout<TPacket>(TPacket packet)
        {
            var text = _received;
            _received = null;
            if (text == null || GameBridge.IsHost) return;
            if (text[0] == 'S' && text.Length <= 128) BunkerJoin.Receive(text);
            else if (ConnectionFor(null) is { } local) CoopLink.Enqueue(new CoopMessage(null, local, text));
        }

        private void ReceiveReceipt<TConnection, TPacket>(TConnection sender, TPacket packet)
        {
            var text = _received;
            _received = null;
            if (text == null || sender == null || !GameBridge.IsHost || !Authenticated(sender)) return;
            if (GameBridge.GetMember(sender, "ClientId") is not int peer) return;
            if (text[0] is 'A' or 'P' && text.Length <= 128) BunkerJoin.Reply(peer, sender, text);
            else CoopLink.Enqueue(new CoopMessage(peer, sender, text));
        }
    }
}
