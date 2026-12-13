using System;
using System.Collections.Generic;
using S1API.Entities;
using S1API.Logging;
using Schedule2.Core.Boards;
using UnityEngine;

namespace Schedule2.Boards
{
    // FishNet already owns board motion. Only send the cosmetic state for a
    // specific spawned skateboard, with periodic refreshes for late joiners.
    internal static class BoardSync
    {
        private sealed class Signal
        {
            public int Board = -1;
            public JetMode Mode;
            public float Fuel;
        }

        private sealed class Replica
        {
            internal readonly Player Rider;
            internal readonly BoardSkin Skin;
            internal JetMode Mode;
            internal float Changed, Seen, Fuel;
            internal Replica(Player player, Component board)
            {
                Rider = player;
                Skin = new BoardSkin(board.transform, true);
            }
        }

        private static readonly Log Logger = new("Schedule2.Afterburner");
        private static readonly List<Replica> Peers = new();
        private static float _next;
        private static JetMode? _last;
        private static bool _warned;

        private static int Id(Component board)
        {
            var network = GameBridge.GetMember(board, "NetworkObject") ?? board;
            return GameBridge.GetMember(network, "ObjectId") switch
            {
                int id => id,
                ushort id when id != ushort.MaxValue => id,
                _ => -1
            };
        }

        internal static void Publish(Component board, BoostDrive drive)
        {
            if (Player.All.Count < 2 || _last == drive.Mode && Time.unscaledTime < _next) return;
            int id = Id(board);
            if (id < 0) return;
            _last = drive.Mode;
            _next = Time.unscaledTime + (drive.Mode == JetMode.Coasting ? 1f : .2f);
            var signal = new Signal { Board = id, Mode = drive.Mode, Fuel = drive.Charge(Time.time) };
            if (GameBridge.IsHost) CoopLink.Broadcast('K', signal);
            else CoopLink.Send(null, 'K', signal);
        }

        internal static void Receive(int? peer, string body)
        {
            if (body.Length > 96 || GameBridge.IsHost != peer.HasValue ||
                CoopLink.Read<Signal>(body) is not { } signal || signal.Board < 0 ||
                (uint)signal.Mode > (uint)JetMode.Lifting || !(signal.Fuel >= 0 && signal.Fuel <= 1)) return;

            // The sender never gets to select another rider. Guests only accept
            // host relays and never replace their own local board visuals.
            Player? sender = peer.HasValue ? CoopLink.PlayerFor(peer.Value) : null;
            if (peer.HasValue && sender == null) return;
            foreach (Player rider in Player.All)
            {
                if (rider == null || rider.IsLocal || peer.HasValue && rider != sender) continue;
                Component? board = BoostBoard.Active(rider);
                if (board == null || Id(board) != signal.Board) continue;
                if (GameBridge.GetMember(board, "Equippable") is Component equip && equip != null &&
                    GameBridge.GetMember(equip, "itemInstance") is { } item &&
                    GameBridge.GetMember(item, "ID") is string equipped && equipped != BoardCatalog.Id) return;

                var replica = Peers.Find(p => p.Skin.Root == board.transform);
                if (replica == null)
                {
                    replica = new Replica(rider, board);
                    Peers.Add(replica);
                }
                else if (replica.Rider != rider ||
                    replica.Mode == signal.Mode && Time.unscaledTime - replica.Seen < .1f) return;
                if (replica.Mode != signal.Mode) replica.Changed = Time.time;
                replica.Mode = signal.Mode;
                replica.Seen = Time.unscaledTime;
                replica.Fuel = signal.Fuel;
                if (peer.HasValue) CoopLink.Broadcast('K', signal);
                return;
            }
        }

        internal static void Tick()
        {
            for (int i = Peers.Count - 1; i >= 0; --i)
            {
                Replica peer = Peers[i];
                try
                {
                    float age = Time.unscaledTime - peer.Seen;
                    if (age < 2.5f && peer.Skin.Root != null && Player.All.Contains(peer.Rider) &&
                        !peer.Rider.IsLocal && BoostBoard.Active(peer.Rider) is { } board && board != null &&
                        board.transform == peer.Skin.Root)
                    {
                        var mode = age > .55f ? JetMode.Coasting : peer.Mode;
                        float tilt = mode == JetMode.Lifting ? 1 : mode == JetMode.Tilting ?
                            Mathf.Clamp01((Time.time - peer.Changed) / BoostDrive.Hold) : 0;
                        peer.Skin.Art.Step(mode is JetMode.Forward or JetMode.Lifting,
                            Mathf.Clamp01(peer.Fuel + age / BoostDrive.Recharge), tilt);
                        continue;
                    }
                }
                catch (Exception ex)
                {
                    if (!_warned) Logger.Warning($"Dropping stale board effects. {ex.GetBaseException().Message}");
                    _warned = true;
                }
                Peers.RemoveAt(i);
                peer.Skin.Dispose();
            }
        }

        internal static void Unmount() => _last = null;

        internal static void Clear()
        {
            foreach (var peer in Peers) peer.Skin.Dispose();
            Peers.Clear();
            _warned = false;
            _next = 0;
        }
    }
}
