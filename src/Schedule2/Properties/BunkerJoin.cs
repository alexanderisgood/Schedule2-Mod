using System;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;
using Schedule2.Core.Logistics;
using Schedule2.Logistics;
using S1API.Logging;
using UnityEngine;

namespace Schedule2.Properties
{
    // The bunker has one fixed world state. Both sides can prepare the property
    // before player data arrives. Only the joining client can attest its own build.
    internal static class BunkerJoin
    {
        private const long Revision = 1;
        private static readonly Log Logger = new("Schedule2.Join");
        private static readonly Dictionary<int, JoinReceipt> Waiting = new();
        private static int _session;
        private static EventInfo? _requests;
        private static Func<int, long, bool>? _require, _confirm, _progress;
        private static Func<string, string>? _selected;
        private static Func<string, bool>? _applied;
        private static BunkerBroadcast? _channel;
        internal static BunkerBroadcast? Channel => _connected ? _channel : null;
        private static string? _received;
        private static bool _connected, _active, _warned;
        private static float _next;

        internal static void Register(Type api)
        {
            T Method<T>(string name) where T : Delegate =>
                (T)(api.GetMethod(name) ?? throw new MissingMethodException(api.Name, name)).CreateDelegate(typeof(T));
            try
            {
                _require = Method<Func<int, long, bool>>("RequirePeerWorldStateAck");
                _confirm = Method<Func<int, long, bool>>("ConfirmPeerWorldStateAck");
                _progress = Method<Func<int, long, bool>>("ReportPeerWorldStateProgress");
                _selected = Method<Func<string, string>>("GetWorldState");
                _applied = Method<Func<string, bool>>("IsWorldStateApplied");
                var requests = api.GetEvent("PeerWorldStateRequested")
                    ?? throw new MissingMemberException(api.Name, "PeerWorldStateRequested");
                requests.AddEventHandler(null, (Action<int>)Send);
                _requests = requests;
            }
            catch (Exception error) { Logger.Error("Bunker co-op registration failed: " + error.GetBaseException().Message); }
        }

        internal static void Begin()
        {
            if (_requests == null && GameBridge.GetGameType("Il2CppFishNet.InstanceFinder") == null) return;
            _active = true;
            Connect();
        }

        private static bool Connect()
        {
            try { return _connected = (_channel ??= new BunkerBroadcast()).Bind(); }
            catch (Exception error)
            {
                // Bind can fail after detaching the previous network manager.
                // Leave Tick able to retry even if the previous bind succeeded.
                _connected = false;
                WarnOnce("Bunker message channel unavailable", error);
                return false;
            }
        }

        private static string? Layout()
        {
            var id = BunkerProperty.ExpansionId;
            if (BunkerProperty.AppliedBays is not int bays || _selected!(id) != BunkerProperty.StateId ||
                !_applied!(id)) return null;
            return $"{id}/{Revision}/{BunkerProperty.StateId}/{BunkerProperty.FloorCount}/{bays}";
        }

        private static void Send(int peer)
        {
            if (!GameBridge.IsHost) return;
            if (!_connected && !Connect())
            {
                Logger.Warning($"Peer {peer} requested a snapshot before the bunker channel was ready.");
                return;
            }
            if (Layout() is not { } layout)
            {
                Logger.Warning($"Peer {peer} requested a snapshot before the host applied the bunker layout.");
                return;
            }
            try
            {
                var connection = _channel!.Peer(peer);
                if (!_require!(peer, Revision)) return;
                // A retry can overtake the first reply while NPC data is streaming.
                Waiting.TryGetValue(peer, out var prior);
                var receipt = JoinReceipt.Request(prior, connection, Address(connection), layout);
                Waiting[peer] = receipt;
                _channel.ToClient(peer, "S" + receipt.Token);
                if (receipt != prior) Logger.Msg($"Sent bunker snapshot to peer {peer} ({layout}).");
            }
            catch (Exception error) { WarnOnce("Sending bunker snapshot", error); }
        }

        private static IntPtr Address(object connection) =>
            GameBridge.GetMember(connection, "Pointer") is IntPtr pointer ? pointer : IntPtr.Zero;

        internal static void Receive(string message)
        {
            if (!_active || message.Length < 35 || message[0] != 'S' || message[33] != '/' ||
                !Guid.TryParseExact(message.Substring(1, 32), "N", out _)) return;
            _received = message.Substring(1);
            _next = 0;
            Logger.Msg("Received the host's bunker snapshot.");
        }

        // Runs during loading, before the event that the native replication queue is holding.
        internal static void Tick()
        {
            if (!_active || (_connected && _received == null) || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 2f;
            if (!_connected && !Connect()) return;
            if (_received is not { } snapshot || GameBridge.IsHost) return;
            try
            {
                if (Layout() is not { } layout)
                {
                    _channel!.TryToHost("P" + snapshot);
                    return;
                }
                if (snapshot.Substring(33) != layout)
                {
                    _received = null;
                    Logger.Error($"Bunker layout mismatch. The host expected a different layout from {layout}. Check both mod versions.");
                    return;
                }
                if (!_channel!.TryToHost("A" + snapshot)) return;
                _received = null;
                Logger.Msg("Bunker layout applied and acknowledged.");
            }
            catch (Exception error) { WarnOnce("Sending bunker progress", error); }
        }

        // The sender ID comes from the authenticated FishNet connection, never the body.
        internal static void Reply(int peer, object sender, string message)
        {
            try
            {
                if (!Waiting.TryGetValue(peer, out var sent) || !sent.Accepts(sender, Address(sender), message)) return;
                if (message[0] == 'P') _progress!(peer, Revision);
                else if (message[0] == 'A' && sent.Layout == Layout() && _confirm!(peer, Revision))
                {
                    Waiting.Remove(peer);
                    Logger.Msg($"Peer {peer} confirmed the bunker layout. Native loading released.");
                    MelonCoroutines.Start(ReportQueue(peer, sent, _session));
                }
            }
            catch (Exception error) { WarnOnce("Processing bunker acknowledgement", error); }
        }

        // Read only the queue size and category. Never run or remove native jobs.
        private static System.Collections.IEnumerator ReportQueue(int peer, JoinReceipt receipt, int session)
        {
            int elapsed = 0;
            foreach (int delay in new[] { 12, 15, 18 })
            {
                yield return new WaitForSecondsRealtime(delay);
                elapsed += delay;
                if (!_active || !_connected || session != _session || !GameBridge.IsHost) yield break;
                try
                {
                    var connection = _channel!.Peer(peer);
                    if (!receipt.SameConnection(connection, Address(connection))) yield break;
                    var queue = GameBridge.NativeSingleton("ScheduleOne.Networking.ReplicationQueue");
                    if (queue == null || DispatchNative.Method(queue, "GetRequestsForConnection", 1)?
                        .Invoke(queue, new[] { connection }) is not { } requests ||
                        GameBridge.GetMember(requests, "Count") is not int count || count == 0) yield break;
                    var first = requests.GetType().GetMethod("get_Item")?.Invoke(requests, new object[] { 0 });
                    bool npc = first != null && DispatchNative.ReadString(first, "TaskName")
                        .Contains("NPC", StringComparison.OrdinalIgnoreCase);
                    Logger.Msg($"Peer {peer} after {elapsed}s. Pending sync tasks={count}, next NPC={npc}.");
                }
                catch { yield break; } // The peer may already have disconnected.
            }
        }

        private static void WarnOnce(string context, Exception error)
        {
            if (_warned) return;
            _warned = true;
            Logger.Error($"{context}: {error.GetBaseException()}");
        }

        internal static void Clear()
        {
            _session++;
            _active = _connected = _warned = false;
            _next = 0;
            _received = null;
            Waiting.Clear();
            _channel?.Unbind();
        }

        internal static void Unregister()
        {
            Clear();
            _requests?.RemoveEventHandler(null, (Action<int>)Send);
            _requests = null;
        }
    }
}
