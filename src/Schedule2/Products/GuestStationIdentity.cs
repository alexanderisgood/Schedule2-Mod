using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Schedule2.Core.Lab;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        // Some observers only receive the donor ID (or an uninitialized bunker GridItem
        // whose InitializeGridItem_Client ran before the bunker floor grids were ready).
        // Appearance, position and prefab name are never evidence that a real clock is a
        // station — only an exact host-confirmed station GUID or FishNet NetworkObject ID.
        private const string ClockId = StationDirectory.DonorClockId;
        private static readonly Dictionary<string, (Component Item, Guid Ticket)> Clocks = new();
        private static readonly Queue<string> ClockChecks = new();
        private static readonly Dictionary<int, float> LastIdentification = new();
        private static readonly Dictionary<int, float> LastRosterSync = new();
        private static readonly StationDirectory GuestDirectory = new();
        private static float _nextCheck, _retryClocks, _nextRosterRequest, _nextDirectoryApply;
        private static bool _rosterRequested;

        private static void ObserveClock(Component item)
        {
            if (GameBridge.IsHost || item == null) return;
            if (Stations.TryGetValue(item.gameObject.GetInstanceID(), out var station) &&
                station.Target != null && station.Prompt is { IsRemoved: false }) return;

            string? key = GameBridge.GetMember(item, "GUID")?.ToString();
            int netId = CoopLink.NetworkId(item.gameObject);
            if (GuestDirectory.TryMatch(key, netId, out var knownStation) && knownStation != null &&
                DefinitionFor(knownStation.Equipment) is { } matchedDef)
            {
                Attach(item.gameObject, item, matchedDef, knownStation.Station);
                return;
            }

            if (key == null || !Guid.TryParseExact(key, "D", out var guid) || guid == Guid.Empty)
            {
                RequestRosterSoon();
                return;
            }
            if (Clocks.TryGetValue(key, out var known) && known.Item == item) return;
            Clocks[key] = (item, Guid.Empty);
            ClockChecks.Enqueue(key);
        }

        private static void RequestRosterSoon()
        {
            if (GameBridge.IsHost) return;
            float now = Time.unscaledTime;
            if (_nextRosterRequest == 0f || _nextRosterRequest > now + 1.5f)
                _nextRosterRequest = now + 0.5f;
        }

        private static void CheckClocks(float now)
        {
            if (GameBridge.IsHost) return;

            // Request the host's authoritative station roster on join and periodically
            // until every replicated Blotter Station / Pill Press is attached locally.
            if (!_rosterRequested || (_nextRosterRequest > 0f && now >= _nextRosterRequest))
            {
                _rosterRequested = true;
                bool sent = CoopLink.Send(null, Channel, new Request
                {
                    Operation = Action.Roster,
                    Station = Guid.Empty.ToString("D"),
                    Ticket = Guid.NewGuid()
                });
                _nextRosterRequest = now + (sent ? 15f : 2f);
            }

            if (GuestDirectory.Count > 0 && now >= _nextDirectoryApply)
            {
                _nextDirectoryApply = now + (ApplyDirectory() ? 2.5f : 15f);
            }

            if (Clocks.Count == 0 || now < _nextCheck || ClockChecks.Count == 0 && now < _retryClocks)
                return;
            if (ClockChecks.Count == 0)
            {
                foreach (string key in Clocks.Keys) ClockChecks.Enqueue(key);
            }
            string id = ClockChecks.Dequeue();
            _nextCheck = now + .6f;
            _retryClocks = now + 15f;
            if (!Clocks.TryGetValue(id, out var clock) || !IsClock(clock.Item, id))
            {
                Clocks.Remove(id);
                return;
            }
            if (GuestDirectory.TryMatch(id, CoopLink.NetworkId(clock.Item.gameObject), out var known) &&
                known != null && DefinitionFor(known.Equipment) is { } matched)
            {
                Clocks.Remove(id);
                Attach(clock.Item.gameObject, clock.Item, matched, known.Station);
                return;
            }
            var ticket = Guid.NewGuid();
            Clocks[id] = (clock.Item, ticket);
            CoopLink.Send(null, Channel, new Request { Operation = Action.Identify, Station = id, Ticket = ticket });
        }

        private static bool IsClock(Component item, string id) =>
            item != null && GameBridge.GetMember(item, "GUID")?.ToString() == id &&
            GameBridge.GetMember(item, "ItemInstance") is { } instance &&
            GameBridge.GetMember(instance, "ID") as string == ClockId;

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
            {
                CoopLink.Send(peer, Channel, new Response
                {
                    Station = id,
                    Ticket = ticket,
                    Equipment = station.Station.Id,
                    NetId = CoopLink.NetworkId(station.Target)
                });
            }
        }

        private static void SendRoster(int peer, Guid ticket)
        {
            float now = Time.unscaledTime;
            if (!GameBridge.IsHost || (LastRosterSync.TryGetValue(peer, out var last) && now - last < 1.5f) ||
                CoopLink.PlayerFor(peer) == null) return;
            LastRosterSync[peer] = now;

            var entries = new List<StationIdentityRecord>();
            foreach (var station in Stations.Values)
            {
                if (station.Target == null || station.Id is not { } guid || !station.HasStationItem) continue;
                var record = new StationIdentityRecord
                {
                    Station = guid,
                    NetId = CoopLink.NetworkId(station.Target),
                    Equipment = station.Station.Id
                };
                if (record.IsValid()) entries.Add(record);
            }

            foreach (var chunk in StationDirectory.Chunk(entries))
            {
                CoopLink.Send(peer, Channel, new Response
                {
                    Ticket = ticket,
                    Roster = chunk
                });
            }
        }

        private static void BroadcastStationIdentity(InstalledStation installed)
        {
            if (!GameBridge.IsHost || !Clinic.ClinicModule.Ready || installed.Target == null ||
                installed.Id is not { } guid || !installed.HasStationItem) return;
            var record = new StationIdentityRecord
            {
                Station = guid,
                NetId = CoopLink.NetworkId(installed.Target),
                Equipment = installed.Station.Id
            };
            if (!record.IsValid()) return;
            CoopLink.Broadcast(Channel, new Response { Roster = new[] { record } });
        }

        private static void ReceiveRoster(StationIdentityRecord[] roster)
        {
            if (GameBridge.IsHost || roster == null || roster.Length == 0) return;
            bool added = false;
            foreach (var entry in roster)
                if (GuestDirectory.Record(entry)) added = true;
            if (added) _nextDirectoryApply = 0f;
            ApplyDirectory();
        }

        // Resolves host-confirmed stations via O(1) FishNet NetworkObject lookup and
        // tracked clock GUIDs so orphaned bunker GridItems are restored without scene scans.
        // Returns true while any host-confirmed station still needs another pass.
        private static bool ApplyDirectory()
        {
            if (GameBridge.IsHost || GuestDirectory.Count == 0) return false;
            bool pending = false;
            foreach (var entry in GuestDirectory.Entries)
            {
                if (DefinitionFor(entry.Equipment) is not { } definition) continue;

                // Already attached with its local model?
                if (Locate(entry.Station, includeInactive: true) is { } existing && existing.Target != null)
                {
                    if (existing.Target.transform.Find("FurnitureVisual") == null)
                        Attach(existing.Target, existing.Buildable ?? (object)existing.Target, definition, entry.Station);
                    continue;
                }

                Component? buildable = null;
                if (Clocks.TryGetValue(entry.Station, out var clock) && clock.Item != null)
                {
                    buildable = clock.Item;
                }
                else if (entry.NetId >= 0 && FindSpawnedNetworkObject(entry.NetId) is { } netObj)
                {
                    buildable = GameBridge.GetNativeComponent(netObj.gameObject, "ScheduleOne.EntityFramework.BuildableItem") as Component;
                }

                if (buildable == null)
                {
                    pending = true;
                    continue;
                }

                string? itemId = GameBridge.GetMember(buildable, "ItemInstance") is { } instance
                    ? GameBridge.GetMember(instance, "ID") as string
                    : null;
                if (!StationDirectory.IsCompatibleTargetItem(itemId, entry.Equipment))
                    continue;

                Clocks.Remove(entry.Station);
                Attach(buildable.gameObject, buildable, definition, entry.Station);
            }
            return pending;
        }

        private static Component? FindSpawnedNetworkObject(int netId)
        {
            if (netId < 0) return null;
            try
            {
                var finder = GameBridge.GetGameType("FishNet.InstanceFinder");
                var client = finder?.GetProperty("ClientManager", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                var objects = client == null ? null : GameBridge.GetMember(client, "Objects");
                var spawned = objects == null ? null : GameBridge.GetMember(objects, "Spawned");
                if (spawned == null) return null;
                if (DispatchNative.Method(spawned, "ContainsKey", 1)?.Invoke(spawned, new object[] { netId }) is not true)
                    return null;
                var indexer = spawned.GetType().GetProperty("Item", new[] { typeof(int) });
                return indexer?.GetValue(spawned, new object[] { netId }) as Component;
            }
            catch
            {
                return null;
            }
        }

        private static void RestoreClock(string id, Guid ticket, string equipment, int netId)
        {
            if (GameBridge.IsHost || string.IsNullOrEmpty(id) || ticket == Guid.Empty ||
                Definitions.FirstOrDefault(s => s.Id == equipment) is not { } station) return;

            GuestDirectory.Record(new StationIdentityRecord { Station = id, NetId = netId, Equipment = equipment });

            if (Clocks.TryGetValue(id, out var clock) && clock.Ticket == ticket && IsClock(clock.Item, id))
            {
                Clocks.Remove(id);
                Attach(clock.Item.gameObject, clock.Item, station, id);
                return;
            }

            ApplyDirectory();
        }

        private static void ResetClocks()
        {
            Clocks.Clear();
            ClockChecks.Clear();
            LastIdentification.Clear();
            LastRosterSync.Clear();
            GuestDirectory.Clear();
            _nextCheck = _retryClocks = _nextRosterRequest = _nextDirectoryApply = 0;
            _rosterRequested = false;
        }
    }
}
