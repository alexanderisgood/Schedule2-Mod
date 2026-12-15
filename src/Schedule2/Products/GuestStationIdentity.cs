using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Lab;
using Schedule2.Core.Performance;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        private const string ClockId = StationDirectory.DonorClockId;
        private static readonly Dictionary<string, (Component Item, Guid Ticket)> Clocks = new();
        private static readonly Queue<string> ClockChecks = new();
        private static readonly Dictionary<int, float> LastIdentification = new();
        private static readonly Dictionary<int, float> LastRosterSync = new();
        private static readonly Queue<StationIdentityRecord> PendingStations = new();
        private static StationDirectory? _guestDirectory;
        private static StationRoster? _incomingRoster;
        private static float _nextCheck, _retryClocks, _nextRosterRequest, _earliestRosterRequest;

        private static string? ItemId(Component item) =>
            NativeMetadata.ReadItemId(GameBridge.GetMember(item, "ItemInstance"));

        // A build event can precede ItemInstance or GUID assignment. Only reuse
        // cached identities by GUID here. A new spawn may reuse an old network ID.
        private static void ObserveGuestItem(Component item, string? id)
        {
            if (!string.IsNullOrEmpty(id) && id != ClockId || GameBridge.IsHost || item == null) return;
            var key = GameBridge.GetMember(item, "GUID")?.ToString();
            if (key == null || !Guid.TryParseExact(key, "D", out var guid) || guid == Guid.Empty)
            {
                if (id == ClockId) RequestRosterSoon();
                return;
            }
            if (_guestDirectory != null && _guestDirectory.TryMatch(key, CoopLink.NetworkId(item), out var known) &&
                known != null)
            {
                AttachConfirmed(item, known);
                return;
            }
            if (id != ClockId || Clocks.TryGetValue(key, out var previous) && previous.Item == item) return;
            Clocks[key] = (item, Guid.Empty);
            ClockChecks.Enqueue(key);
            RequestRosterSoon();
        }

        private static void RequestRosterSoon()
        {
            float soon = Math.Max(_earliestRosterRequest, Time.unscaledTime + .5f);
            if (_nextRosterRequest > soon) _nextRosterRequest = soon;
        }

        private static void CheckClocks(float now)
        {
            if (GameBridge.IsHost) return;
            if (now >= _nextRosterRequest)
            {
                // Keep the full station field. Older hosts reject this empty GUID
                // and continue to answer individual clock requests.
                _incomingRoster = new StationRoster();
                bool sent = CoopLink.Send(null, Channel, new Request
                {
                    Operation = Action.Roster,
                    Station = Guid.Empty.ToString("D"),
                    Ticket = _incomingRoster.Ticket
                });
                _earliestRosterRequest = now + 2f;
                _nextRosterRequest = now + (sent ? 15f : 2f);
            }

            // Use each fresh snapshot once. Missing spawns are retried with
            // the next roster so a cached ID cannot bind to a later clock.
            for (int i = 0; i < StationDirectory.DefaultChunkSize && PendingStations.Count > 0; ++i)
            {
                var entry = PendingStations.Dequeue();
                try
                {
                    if (Clocks.TryGetValue(entry.Station, out var clock) && IsClock(clock.Item, entry.Station))
                        AttachConfirmed(clock.Item, entry);
                    else if (entry.NetId >= 0 && FindSpawnedBuildable(entry.NetId) is { } item && item != null)
                        AttachConfirmed(item, entry);
                }
                catch (Exception error) { Logger.Warning($"Restoring a guest station: {error.GetBaseException().Message}"); }
            }

            if (Clocks.Count == 0) { ClockChecks.Clear(); return; }
            if (now < _nextCheck || ClockChecks.Count == 0 && now < _retryClocks) return;
            if (ClockChecks.Count == 0)
            {
                foreach (string key in Clocks.Keys) ClockChecks.Enqueue(key);
            }
            string id = ClockChecks.Dequeue();
            _nextCheck = now + .6f;
            _retryClocks = now + 30;
            if (!Clocks.TryGetValue(id, out var candidate) || !IsClock(candidate.Item, id))
            {
                Clocks.Remove(id);
                return;
            }
            if (_guestDirectory != null) return;
            var ticket = Guid.NewGuid();
            Clocks[id] = (candidate.Item, ticket);
            CoopLink.Send(null, Channel, new Request { Operation = Action.Identify, Station = id, Ticket = ticket });
        }

        private static bool IsClock(Component item, string id) =>
            item != null && GameBridge.GetMember(item, "GUID")?.ToString() == id && ItemId(item) == ClockId;

        // Only a host with a registered station of this exact GUID can answer.
        // This lookup never takes a reservation or reveals batch contents.
        private static void Identify(int peer, string id, Guid ticket)
        {
            float now = Time.unscaledTime;
            if (!GameBridge.IsHost || LastIdentification.TryGetValue(peer, out var last) && now - last < .4f ||
                CoopLink.PlayerFor(peer) == null) return;
            LastIdentification[peer] = now;
            var station = Stations.Values.FirstOrDefault(s => s.Target != null && s.Id == id && s.HasStationItem);
            if (station != null)
                CoopLink.Send(peer, Channel, new Response { Station = id, Ticket = ticket, Equipment = station.Station.Id });
        }

        private static void SendRoster(int peer, Guid ticket)
        {
            float now = Time.unscaledTime;
            if (!GameBridge.IsHost || LastRosterSync.TryGetValue(peer, out var last) && now - last < 1.5f ||
                CoopLink.PlayerFor(peer) == null) return;
            LastRosterSync[peer] = now;
            // A late build event may have missed the initial host scan. Use
            // the existing sliced recovery pass, never a scene scan per packet.
            if (_rescanAt <= 0) _rescanAt = now + .25f;

            var entries = new List<StationIdentityRecord>();
            foreach (var station in Stations.Values)
            {
                if (station.Target == null || station.Buildable is not { } item || item == null ||
                    GameBridge.GetMember(item, "IsDestroyed") is true || GameBridge.GetMember(item, "isGhost") is true ||
                    station.Id is not { } guid || !station.HasStationItem) continue;
                var record = new StationIdentityRecord
                {
                    Station = guid,
                    NetId = CoopLink.NetworkId(item),
                    Equipment = station.Station.Id
                };
                if (record.IsValid()) entries.Add(record);
                if (entries.Count == StationRoster.MaxStations) break;
            }

            var chunks = StationDirectory.Chunk(entries);
            for (int part = 0; part < chunks.Count; ++part)
            {
                if (!CoopLink.Send(peer, Channel, new Response
                {
                    Ticket = ticket, Roster = chunks[part], RosterPart = part, RosterParts = chunks.Count
                })) break;
            }
        }

        private static void ReceiveRoster(Response reply)
        {
            if (GameBridge.IsHost ||
                _incomingRoster?.Receive(reply.Ticket, reply.RosterPart, reply.RosterParts, reply.Roster) is not { } directory)
                return;
            _incomingRoster = null;
            _guestDirectory = directory;
            PendingStations.Clear();
            foreach (var entry in directory.Entries) PendingStations.Enqueue(entry);
        }

        private static void AttachConfirmed(Component item, StationIdentityRecord entry)
        {
            if (GameBridge.GetMember(item, "IsDestroyed") is true || GameBridge.GetMember(item, "isGhost") is true ||
                !entry.Matches(GameBridge.GetMember(item, "GUID")?.ToString(), CoopLink.NetworkId(item)) ||
                DefinitionFor(entry.Equipment) is not { } station) return;
            Clocks.Remove(entry.Station);
            Attach(item.gameObject, item, station, entry.Station);
        }

        private static Component? FindSpawnedBuildable(int netId)
        {
            var manager = GameBridge.GetGameType("FishNet.InstanceFinder")?.GetProperty("NetworkManager")?.GetValue(null);
            if (manager == null || GameBridge.GetMember(manager, "ClientManager") is not { } client ||
                GameBridge.GetMember(client, "Objects") is not { } objects ||
                GameBridge.GetMember(objects, "Spawned") is not { } spawned ||
                DispatchNative.Method(spawned, "TryGetValue", 2) is not { } lookup) return null;
            var args = new object?[] { Convert.ChangeType(netId, lookup.GetParameters()[0].ParameterType), null };
            if (lookup.Invoke(spawned, args) is not true || args[1] is not Component network || network == null)
                return null;
            return GameBridge.GetNativeComponent(network.gameObject, "ScheduleOne.EntityFramework.BuildableItem") as Component;
        }

        private static void RestoreClock(string id, Guid ticket, string equipment)
        {
            if (GameBridge.IsHost || _guestDirectory != null || string.IsNullOrEmpty(id) || ticket == Guid.Empty ||
                !Clocks.TryGetValue(id, out var clock) || clock.Ticket != ticket || !IsClock(clock.Item, id) ||
                DefinitionFor(equipment) is not { } station) return;
            Clocks.Remove(id);
            Attach(clock.Item.gameObject, clock.Item, station);
        }

        private static void ResetClocks()
        {
            Clocks.Clear();
            ClockChecks.Clear();
            LastIdentification.Clear();
            LastRosterSync.Clear();
            PendingStations.Clear();
            _guestDirectory = null;
            _incomingRoster = null;
            _nextCheck = _retryClocks = _nextRosterRequest = _earliestRosterRequest = 0;
        }
    }
}
