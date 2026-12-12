using System;
using System.Linq;
using Schedule2.Core.Market;
using UnityEngine;

namespace Schedule2.Market
{
    // Only the customer's displayed values travel to the guest. Purchase history
    // and all changes to the underlying game economy stay on the server.
    internal static class DependenceSync
    {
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

        internal static void Request(string customerId)
        {
            if (GameBridge.IsHost || string.IsNullOrEmpty(customerId) || customerId.Length > 96) return;
            if (_id != customerId) { _id = customerId; _card = null; }
            _refresh = Time.unscaledTime + 3f;
            CoopLink.Send(null, 'D', customerId);
        }

        internal static CustomerDependence? Get(string customerId)
        {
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
                    Rows = history?.Substances.OrderByDescending(p => p.Value.Level).Take(20)
                        .Select(p => new Row { Id = p.Key, Level = p.Value.Level, Change = p.Value.Change })
                        .ToArray() ?? Array.Empty<Row>()
                });
                return;
            }
            if (CoopLink.Read<Card>(body) is not { } card || card.Id != _id || card.Rows.Length > 20) return;
            var current = new CustomerDependence { LastPurchase = card.Last };
            foreach (var row in card.Rows)
            {
                if (row.Id.Length is 0 or > 96 || !double.IsFinite(row.Level) || !double.IsFinite(row.Change)) return;
                current.Substances[row.Id] = new SubstanceDependence { Level = Math.Clamp(row.Level, 0, 1), Change = row.Change };
            }
            _card = current;
        }

        internal static void Reset()
        {
            _id = null;
            _card = null;
            _refresh = 0;
        }
    }
}
