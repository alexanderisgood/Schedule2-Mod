using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using S1API.Map;
using Schedule2.Core.Market;
using UnityEngine;

namespace Schedule2.Market
{
    // Only the customer's displayed values travel to the guest. Purchase history
    // and all changes to the underlying game economy stay on the server.
    internal static class DependenceSync
    {
        // Short A and P packets are reserved for the bunker handshake.
        internal const char DirectoryChannel = 'U';
        private sealed class Row
        {
            public string Id = "";
            public double Level;
            public double Change;
        }

        private sealed class Card
        {
            public string Id = "";
            public string Last = "";
            public Row[] Rows = Array.Empty<Row>();
        }

        private static string? _id;
        private static CustomerDependence? _card;
        private static float _refresh;
        private static readonly Dictionary<int, float> LastDirectoryReply = new();
        private static int _hostFrame = -1;
        private static List<(string Id, string Name, Region Area)> _hostRows = new(), _nextRows = new();
        private static CustomerContact[]? _hostDirectory;
        private static string? _hostPayload;
        private static CustomerContact[]? _contacts;
        private static string? _guestPayload;
        private static GroupTransfer? _pending;
        private static float _nextDirectory;

        // The phone and several incoming requests can all run in the same frame.
        // Share their display data only. Membership and order checks always read live NPCs.
        private static CustomerContact[] Capture()
        {
            int frame = Time.frameCount;
            if (_hostFrame == frame && _hostDirectory != null) return _hostDirectory;
            _nextRows.Clear();
            foreach (var (npc, id, name) in CustomerMarket.UnlockedBuyers())
                _nextRows.Add((id, name, npc.Region));
            // Preserve the phone's index and area filters while the live rows
            // are unchanged, including their order for duplicate ID resolution.
            if (_hostDirectory == null || !_nextRows.SequenceEqual(_hostRows))
            {
                _hostDirectory = CustomerDirectory.Index(_nextRows.Select(row => new CustomerContact
                    {
                        Id = row.Id, Name = row.Name,
                        Area = Core.Bellhaven.BellhavenPlan.Find(row.Id) is { } local
                            ? "Bellhaven / " + local.District.Name : row.Area.ToString()
                    }));
                (_hostRows, _nextRows) = (_nextRows, _hostRows);
                _hostPayload = null;
            }
            _hostFrame = frame;
            return _hostDirectory;
        }

        // Some guests have not had the native relationship unlock delivered yet.
        // Read the host's directory on demand, independently of the group chat.
        internal static CustomerContact[]? Contacts(bool opening)
        {
            if (GameBridge.IsHost) return Capture();
            if (Time.unscaledTime >= _nextDirectory || opening && _pending == null)
            {
                _pending = new GroupTransfer();
                _nextDirectory = Time.unscaledTime + 4;
                CoopLink.Send(null, DirectoryChannel, _pending.Ticket);
            }
            return _contacts;
        }

        internal static void ReceiveDirectory(int? peer, string body)
        {
            if (peer is int sender)
            {
                if (body.Length != 34 || CoopLink.Read<string>(body) is not { } ticket ||
                    !Guid.TryParseExact(ticket, "N", out _) ||
                    LastDirectoryReply.TryGetValue(sender, out float last) && Time.unscaledTime - last < 1) return;
                LastDirectoryReply[sender] = Time.unscaledTime;
                var directory = Capture();
                string payload = _hostPayload ??= JsonConvert.SerializeObject(directory, Formatting.None);
                foreach (var part in GroupTransfer.Split(ticket, payload))
                    if (!CoopLink.Send(sender, DirectoryChannel, part)) break;
                return;
            }

            if (_pending == null || CoopLink.Read<GroupTransfer.Part>(body) is not { } partReceived ||
                _pending.Receive(partReceived) is not { } json) return;
            if (json != _guestPayload)
            {
                if (CoopLink.Read<CustomerContact[]>(json) is not { Length: <= 1024 } contacts) return;
                _contacts = CustomerDirectory.Index(contacts);
                _guestPayload = json;
            }
            _pending = null;
            _nextDirectory = Time.unscaledTime + 10;
        }

        internal static void Request(string customerId)
        {
            if (GameBridge.IsHost || string.IsNullOrEmpty(customerId) || customerId.Length > 96) return;
            if (_id != customerId) { _id = customerId; _card = null; }
            _refresh = Time.unscaledTime + 3f;
            CoopLink.Send(null, 'D', customerId);
        }

        internal static CustomerDependence? Get(string customerId)
        {
            if (string.IsNullOrEmpty(customerId) || customerId.Length > 96) return null;
            if (GameBridge.IsHost) return CustomerMarket.Dependence(customerId);
            if (_id != customerId || Time.unscaledTime >= _refresh) Request(customerId);
            return _card;
        }

        internal static void Receive(int? peer, string body)
        {
            if (peer.HasValue)
            {
                if (body.Length > 128 || CoopLink.Read<string>(body) is not { Length: > 0 and <= 96 } id) return;
                var history = CustomerMarket.Dependence(id);
                CoopLink.Send(peer, 'D', new Card {
                    Id = id, Last = history?.LastPurchase ?? "",
                    Rows = CustomerDirectory.Breakdown(history).Take(20)
                        .Select(p => new Row { Id = p.Id, Level = p.Level, Change = p.Change }).ToArray()
                });
                return;
            }
            if (CoopLink.Read<Card>(body) is not { } card || card.Id != _id ||
                card.Rows is not { Length: <= 20 }) return;
            var current = new CustomerDependence { LastPurchase = card.Last };
            foreach (var row in card.Rows)
            {
                if (row?.Id is not { Length: > 0 and <= 96 } || !double.IsFinite(row.Level) || !double.IsFinite(row.Change)) return;
                current.Substances[row.Id] = new SubstanceDependence { Level = Math.Clamp(row.Level, 0, 1), Change = row.Change };
            }
            _card = current;
        }

        internal static void Reset()
        {
            _id = null;
            _card = null;
            _refresh = 0;
            _hostFrame = -1;
            _hostRows.Clear();
            _nextRows.Clear();
            _hostDirectory = null;
            _hostPayload = null;
            _guestPayload = null;
            _contacts = null;
            _pending = null;
            _nextDirectory = 0;
            LastDirectoryReply.Clear();
        }
    }
}
