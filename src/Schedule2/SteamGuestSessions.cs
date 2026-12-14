using System;
using System.Collections.Generic;
using System.Reflection;
using S1API.Logging;
using Schedule2.Core.Coop;
using Schedule2.Logistics;

namespace Schedule2
{
    // Observe the host's completed FishNet authentication. Never handle tickets,
    // change a result or close a session in response to a failed join.
    internal sealed class SteamGuestSessions
    {
        private static readonly Log Logger = new("Schedule2.Join");
        private static SteamGuestSessions? _current;
        private static bool _warned;
        private readonly GuestSessions _guests = new();
        private readonly List<(MethodInfo Remove, object Handler)> _listeners = new();
        private readonly object _manager, _server;
        private readonly MethodInfo _localUser, _endSession;
        private readonly ConstructorInfo _steamId;

        private SteamGuestSessions(object manager, object server)
        {
            _manager = manager;
            _server = server;
            var user = GameBridge.GetGameType("Steamworks.SteamUser") ?? throw new TypeLoadException("SteamUser");
            _localUser = user.GetMethod("GetSteamID", Type.EmptyTypes) ?? throw new MissingMethodException("GetSteamID");
            var account = _localUser.ReturnType;
            _steamId = account.GetConstructor(new[] { typeof(ulong) }) ?? throw new MissingMethodException("CSteamID");
            _endSession = user.GetMethod("EndAuthSession", new[] { account }) ?? throw new MissingMethodException("EndAuthSession");
        }

        internal static void Bind()
        {
            try
            {
                var finder = GameBridge.GetGameType("FishNet.InstanceFinder");
                if (finder?.GetProperty("NetworkManager")?.GetValue(null) is not { } manager ||
                    GameBridge.GetMember(manager, "ServerManager") is not { } server ||
                    (_current != null && GuestSessions.SameConnection(_current._server, server))) return;
                Unbind();
                var next = new SteamGuestSessions(manager, server);
                _current = next;
                next.Listen("OnRemoteConnectionState", nameof(RemoteState));
                next.Listen("OnServerConnectionState", nameof(ServerState));
                next.Listen("OnAuthenticationResult", nameof(Authenticated));
                Logger.Msg("Steam guest disconnect cleanup ready.");
            }
            catch (Exception error)
            {
                Unbind();
                Warn("binding guest disconnect events", error);
            }
        }

        // IL2CPP exposes event accessors taking Il2CppSystem.Action<...>.
        // Keep the exact converted delegates for removal when managers change.
        private void Listen(string name, string callback)
        {
            var server = _server.GetType();
            var add = server.GetMethod("add_" + name) ?? throw new MissingMethodException(name);
            var type = add.GetParameters()[0].ParameterType;
            var remove = server.GetMethod("remove_" + name, new[] { type }) ?? throw new MissingMethodException(name);
            var args = type.GetGenericArguments();
            var signature = (args.Length == 1 ? typeof(Action<>) : typeof(Action<,>)).MakeGenericType(args);
            var method = GetType().GetMethod(callback, BindingFlags.Instance | BindingFlags.NonPublic)!;
            var action = method.MakeGenericMethod(args).CreateDelegate(signature, this);
            object handler = type.IsInstanceOfType(action) ? action :
                GameBridge.GetGameType("Il2CppInterop.Runtime.DelegateSupport")?.GetMethod("ConvertDelegate")?
                    .MakeGenericMethod(type).Invoke(null, new object[] { action }) ?? throw new MissingMethodException(name);
            add.Invoke(_server, new[] { handler });
            _listeners.Add((remove, handler));
        }

        internal static void Unbind()
        {
            var old = _current;
            _current = null;
            if (old == null) return;
            foreach (var (remove, handler) in old._listeners)
            {
                try { remove.Invoke(old._server, new[] { handler }); }
                catch (Exception error) { Warn("removing guest disconnect events", error); }
            }
        }

        private void Authenticated<TConnection, TResult>(TConnection connection, TResult accepted)
        {
            if (this != _current || accepted is not true || connection == null) return;
            try
            {
                if (!GameBridge.IsHost || !GuestSessions.IsRemote(connection) ||
                    GameBridge.GetMember(connection, "ClientId") is not int peer || peer < 0) return;
                if (GameBridge.GetMember(_manager, "TransportManager") is not { } transports) return;
                // A manager can wrap multiple transports. Only accept addresses
                // from the Steam transport which owns this connection.
                var steam = GameBridge.GetGameType("FishySteamworks.FishySteamworks");
                var transport = DispatchNative.Cast(GameBridge.GetMember(transports, "Transport"), steam);
                if (transport == null && GameBridge.GetMember(connection, "TransportIndex") is int index)
                {
                    var inner = transports.GetType().GetMethod("GetTransport", new[] { typeof(int) })?
                        .Invoke(transports, new object[] { index });
                    transport = DispatchNative.Cast(inner, steam);
                }
                if (transport == null)
                {
                    Warn("locating the Steam transport", null);
                    return;
                }
                var address = transport.GetType().GetMethod("GetConnectionAddress", new[] { typeof(int) })?
                    .Invoke(transport, new object[] { peer }) as string;
                if (_localUser.Invoke(null, null) is not { } self || GameBridge.GetMember(self, "m_SteamID") is not ulong local ||
                    !_guests.Remember(peer, connection, address, local))
                    Warn("reading the authenticated Steam transport address", null);
                else Logger.Msg($"Tracking authenticated guest {peer} until disconnect.");
            }
            catch (Exception error) { Warn("recording the authenticated guest", error); }
        }

        private void RemoteState<TConnection, TArgs>(TConnection connection, TArgs args)
        {
            if (this != _current || connection == null || args == null) return;
            try
            {
                if (GameBridge.GetMember(args, "ConnectionState")?.ToString() != "Stopped" ||
                    GameBridge.GetMember(connection, "ClientId") is not int peer ||
                    (GameBridge.GetMember(args, "ConnectionId") is int id && id != peer)) return;
                if (_guests.Disconnected(peer, connection) is ulong guest) End(guest);
            }
            catch (Exception error) { Warn("handling a guest disconnect", error); }
        }

        private void ServerState<TArgs>(TArgs args)
        {
            if (this != _current || args == null) return;
            try
            {
                // FishNet can clear all clients without individual stop events.
                if (GameBridge.GetMember(args, "ConnectionState")?.ToString() != "Stopped" ||
                    GameBridge.GetMember(_server, "Started") is not false) return;
                foreach (var guest in _guests.ServerStopped()) End(guest);
            }
            catch (Exception error) { Warn("handling host shutdown", error); }
        }

        private void End(ulong guest)
        {
            try
            {
                _endSession.Invoke(null, new[] { _steamId.Invoke(new object[] { guest }) });
                Logger.Msg("Closed the disconnected guest's Steam session.");
            }
            catch (Exception error) { Warn("ending the disconnected guest's Steam session", error); }
        }

        private static void Warn(string action, Exception? error)
        {
            if (_warned) return;
            _warned = true;
            Logger.Warning($"Steam cleanup skipped while {action} ({error?.GetBaseException().GetType().Name ?? "unknown address"}).");
        }
    }
}
