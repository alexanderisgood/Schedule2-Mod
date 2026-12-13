using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        // Some observers only receive the donor ID. Its appearance, position
        // and prefab name are never evidence that a real clock is a station.
        private const string ClockId = "grandfatherclock";
        private static readonly Dictionary<string, (Component Item, Guid Ticket)> Clocks = new();
        private static readonly Queue<string> ClockChecks = new();
        private static readonly Dictionary<int, float> LastIdentification = new();
        private static float _nextCheck, _retryClocks;

        private static void ObserveClock(Component item)
        {
            if (GameBridge.IsHost ||
                Stations.TryGetValue(item.gameObject.GetInstanceID(), out var station) &&
                station.Target != null && station.Prompt is { IsRemoved: false }) return;
            if (GameBridge.GetMember(item, "GUID")?.ToString() is not { } key ||
                !Guid.TryParseExact(key, "D", out var guid) || guid == Guid.Empty) return;
            if (Clocks.TryGetValue(key, out var known) && known.Item == item) return;
            Clocks[key] = (item, Guid.Empty);
            ClockChecks.Enqueue(key);
        }

        private static void CheckClocks(float now)
        {
            if (Clocks.Count == 0 || now < _nextCheck || ClockChecks.Count == 0 && now < _retryClocks ||
                GameBridge.IsHost) return;
            if (ClockChecks.Count == 0)
            {
                foreach (string key in Clocks.Keys) ClockChecks.Enqueue(key);
            }
            string id = ClockChecks.Dequeue();
            _nextCheck = now + .6f;
            _retryClocks = now + 30;
            if (!Clocks.TryGetValue(id, out var clock) || !IsClock(clock.Item, id))
            {
                Clocks.Remove(id);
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
                CoopLink.Send(peer, Channel, new Response { Station = id, Ticket = ticket, Equipment = station.Station.Id });
        }

        private static void RestoreClock(string id, Guid ticket, string equipment)
        {
            if (GameBridge.IsHost || string.IsNullOrEmpty(id) || ticket == Guid.Empty ||
                !Clocks.TryGetValue(id, out var clock) || clock.Ticket != ticket || !IsClock(clock.Item, id) ||
                Definitions.FirstOrDefault(s => s.Id == equipment) is not { } station) return;
            Clocks.Remove(id);
            Attach(clock.Item.gameObject, clock.Item, station);
        }

        private static void ResetClocks()
        {
            Clocks.Clear();
            ClockChecks.Clear();
            LastIdentification.Clear();
            _nextCheck = _retryClocks = 0;
        }
    }
}
