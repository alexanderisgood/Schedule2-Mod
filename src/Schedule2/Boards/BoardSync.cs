using System;
using System.Collections.Generic;
using S1API.Entities;
using S1API.Logging;
using Schedule2.Core.Boards;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Boards
{
    // FishNet owns the skateboard and all motion. These snapshots only drive
    // an instance-local skin on the matching remote player's spawned board.
    internal static class BoardSync
    {
        private sealed class Replica
        {
            internal readonly int? Peer;
            internal BoardSignal Signal;
            internal Player? Rider;
            internal Component? Board;
            internal BoardSkin? Skin;
            internal bool Linked, Relay;
            internal float Changed, Seen, CheckAt;

            internal Replica(int? peer, BoardSignal signal, Player? sender)
            {
                Peer = peer;
                Signal = signal;
                Rider = sender;
                Changed = Time.unscaledTime;
            }
        }

        private static readonly Log Logger = new("Schedule2.Afterburner");
        private static readonly List<Replica> Peers = new();
        private static float _next, _checkPlayersAt;
        private static BoardSignal? _last;
        private static int _players;
        private static bool _warned, _reportedReplica;

        private static int Id(object native)
        {
            var network = GameBridge.GetMember(native, "NetworkObject") ?? native;
            if (GameBridge.GetMember(network, "IsSpawned") is false) return -1;
            return GameBridge.GetMember(network, "ObjectId") switch
            {
                int id => id,
                ushort id when id != ushort.MaxValue => id,
                short id => id,
                uint id when id <= int.MaxValue => (int)id,
                _ => -1
            };
        }

        private static int RiderId(Player player) =>
            GameBridge.GetMember(player, "S1Player") is { } native ? Id(native) : -1;

        private static void Send(BoardSignal signal)
        {
            if (GameBridge.IsHost) CoopLink.Broadcast('K', signal);
            else CoopLink.Send(null, 'K', signal);
        }

        internal static void Publish(Player player, Component board, BoostDrive drive, float now)
        {
            // Check for joins at the remote mount check cadence, including solo.
            // Mode changes and the landing refill still publish immediately.
            if (now >= _checkPlayersAt)
            {
                int players = Player.All.Count;
                if (players != _players) _next = 0;
                _players = players;
                _checkPlayersAt = now + .08f;
            }
            if (_players < 2) return;
            bool refilled = _last is { Jump: true, Fuel: < 1 } && drive.JumpGauge && drive.Charge(Time.time) >= 1;
            if (!refilled && _last?.Mode == drive.Mode && now < _next) return;
            int id = Id(board), rider = RiderId(player);
            if (id < 0 || rider < 0) return;
            _next = now + (drive.Mode == JetMode.Coasting ? .75f : .15f);
            _last = BoardSignal.Capture(id, rider, drive, Time.time);
            Send(_last);
        }

        internal static void Receive(int? peer, string body)
        {
            if (body.Length > 96 || GameBridge.IsHost != peer.HasValue ||
                CoopLink.Read<BoardSignal>(body) is not { } signal || !signal.Valid()) return;

            Player? sender = null;
            if (peer is int client)
            {
                // Authenticate before queuing. A guest can't select a different
                // rider, even if it happens to know that board's network ID.
                sender = CoopLink.PlayerFor(client);
                if (sender == null || sender.IsLocal) return;
                int rider = RiderId(sender);
                if (rider < 0 || !signal.MatchesRider(rider)) return;
                signal.Rider = rider;
            }
            else if (signal.Rider >= 0 && Player.Local is { } local && RiderId(local) == signal.Rider) return;

            int index = 0;
            for (; index < Peers.Count; ++index)
            {
                var p = Peers[index];
                if (p.Peer == peer && (peer.HasValue ||
                    (signal.Rider >= 0 ? p.Signal.Rider == signal.Rider : p.Signal.Board == signal.Board))) break;
            }
            Replica? replica = index < Peers.Count ? Peers[index] : null;
            if (signal.Mode == JetMode.Dismounted)
            {
                if (replica != null && replica.Signal.Board == signal.Board &&
                    replica.Signal.Rider == signal.Rider) Remove(index);
                return;
            }
            if (replica != null && (replica.Signal.Board != signal.Board || peer.HasValue && replica.Rider != sender))
            {
                Remove(index);
                replica = null;
            }
            float now = Time.unscaledTime;
            if (replica == null)
            {
                if (Peers.Count >= 32) return;
                replica = new Replica(peer, signal, sender);
                Peers.Add(replica);
            }
            else if (replica.Signal.Mode != signal.Mode) replica.Changed = now;
            else if (now - replica.Seen < .08f) return;
            replica.Signal = signal;
            replica.Seen = now;
            replica.Relay = peer.HasValue;
        }

        // The owner's IsSkating and Equippable are input/viewmodel state.
        // Observers can receive the K message before either native mount link,
        // or only see the spawned donor object when joining an existing ride.
        internal static Component? Mounted(Player rider) =>
            GameBridge.GetMember(rider, "S1Player") is { } native
                ? GameBridge.GetMember(native, "ActiveSkateboard") as Component : null;

        internal static bool? RiderMatches(Player player, Component board)
        {
            if (GameBridge.GetMember(board, "Rider") is not Component rider || rider == null ||
                GameBridge.GetMember(player, "S1Player") is not Component native || native == null) return null;
            if (rider == native || rider.gameObject == native.gameObject) return true;
            return native.GetType().IsInstanceOfType(rider) ? false : null;
        }

        private static Component? Spawned(int board)
        {
            var manager = GameBridge.GetGameType("FishNet.InstanceFinder")?.GetProperty("NetworkManager")?.GetValue(null);
            if (manager == null || GameBridge.GetMember(manager, GameBridge.IsHost ? "ServerManager" : "ClientManager")
                is not { } side || GameBridge.GetMember(side, "Objects") is not { } objects ||
                GameBridge.GetMember(objects, "Spawned") is not { } spawned ||
                DispatchNative.Method(spawned, "TryGetValue", 2) is not { } lookup) return null;
            var args = new object?[] { Convert.ChangeType(board, lookup.GetParameters()[0].ParameterType), null };
            if (lookup.Invoke(spawned, args) is not true || args[1] is not Component network || network == null)
                return null;
            return GameBridge.GetNativeComponent(network.gameObject, "ScheduleOne.Skating.Skateboard") as Component;
        }

        internal static int Owner(Component board)
        {
            var network = GameBridge.GetMember(board, "NetworkObject") ?? board;
            if (GameBridge.GetMember(network, "Owner") is { } owner &&
                GameBridge.GetMember(owner, "ClientId") is int id && id >= 0) return id;
            return GameBridge.GetMember(network, "OwnerId") as int? ?? -1;
        }

        private static bool Resolve(Replica replica)
        {
            var signal = replica.Signal;
            var rider = replica.Rider;
            var players = Player.All;
            if (rider == null)
            {
                // Older senders supplied only the board ID.
                foreach (var candidate in players)
                {
                    if (candidate == null || candidate.IsLocal) continue;
                    if (signal.Rider >= 0 ? RiderId(candidate) == signal.Rider :
                        Mounted(candidate) is { } b && b != null && Id(b) == signal.Board)
                    {
                        rider = candidate;
                        break;
                    }
                }
            }
            else if (!players.Contains(rider)) return false;
            if (rider == null || rider.IsLocal) return false;

            var mounted = Mounted(rider);
            if (mounted == null && replica.Linked) return false;
            var board = replica.Board;
            if (replica.Skin == null) board = mounted != null ? mounted : Spawned(signal.Board);
            if (board == null || !board.gameObject.activeInHierarchy || mounted != null && mounted != board) return false;

            int owner = CoopLink.Connection(rider) is { } connection &&
                GameBridge.GetMember(connection, "ClientId") is int client ? client : -1;
            if (Player.Local is { } local && Mounted(local) == board ||
                replica.Peer.HasValue && replica.Peer != owner ||
                !signal.MatchesMount(Id(board), RiderId(rider), GameBridge.GetMember(board, "IsOwner") is true,
                    mounted != null, Owner(board), owner, !replica.Peer.HasValue, RiderMatches(rider, board))) return false;

            // The native network prefab can still say goldenskateboard. Only
            // an owner-published Afterburner signal for this exact spawn can
            // override that placeholder. A normal gold board never sends one.
            if (GameBridge.GetMember(board, "Equippable") is Component equip && equip != null &&
                GameBridge.GetMember(equip, "itemInstance") is { } item &&
                GameBridge.GetMember(item, "ID") is string equipped &&
                equipped.Length > 0 && equipped != BoardCatalog.Id && equipped != BoardCatalog.DonorId) return false;

            replica.Rider = rider;
            replica.Board = board;
            replica.Linked = mounted != null;
            return true;
        }

        private static bool Step(Replica replica, float now)
        {
            float age = now - replica.Seen;
            if (age >= BoardSignal.Lifetime) return false;
            if (replica.Skin != null && (replica.Board == null || !replica.Board.gameObject.activeInHierarchy ||
                replica.Skin.Root == null || replica.Rider == null)) return false;

            // Retain an early snapshot until spawn, without extending its age
            // or binding an already skinned object to a new pooled instance.
            // Resolve checks roster membership here and before every relay.
            if (now >= replica.CheckAt || replica.Relay && replica.Skin != null)
            {
                replica.CheckAt = now + .08f;
                if (!Resolve(replica)) return replica.Skin == null;
                if (replica.Relay)
                {
                    CoopLink.Broadcast('K', replica.Signal);
                    replica.Relay = false;
                }
                replica.Skin ??= new BoardSkin(replica.Board!.transform, true);
                if (!_reportedReplica)
                {
                    Logger.Msg("Afterburner attached to a remote rider.");
                    _reportedReplica = true;
                }
            }
            if (replica.Skin != null)
            {
                var signal = replica.Signal;
                replica.Skin.Art.Step(signal.ModeAt(age) is JetMode.Forward or JetMode.Lifting,
                    signal.Charge(age), signal.TiltAt(age, now - replica.Changed));
            }
            return true;
        }

        private static void Remove(int index)
        {
            var replica = Peers[index];
            Peers.RemoveAt(index);
            if (replica.Peer.HasValue && replica.Skin != null) CoopLink.Broadcast('K', replica.Signal.Dismount());
            replica.Skin?.Dispose();
        }

        internal static void Tick(float now)
        {
            for (int i = Peers.Count - 1; i >= 0; --i)
            {
                try { if (Step(Peers[i], now)) continue; }
                catch (Exception ex)
                {
                    if (!_warned) Logger.Warning($"Dropping stale board effects. {ex.GetBaseException().Message}");
                    _warned = true;
                }
                Remove(i);
            }
        }

        internal static void Unmount()
        {
            var last = _last;
            _last = null;
            _checkPlayersAt = 0;
            if (BoostBoard.Loaded && last != null) Send(last.Dismount());
        }

        internal static void Clear()
        {
            foreach (var peer in Peers) peer.Skin?.Dispose();
            Peers.Clear();
            _warned = _reportedReplica = false;
            _last = null;
            _checkPlayersAt = _next = 0;
            _players = 0;
        }
    }
}
