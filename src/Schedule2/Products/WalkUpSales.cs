using System.Collections.Generic;
using S1API.Entities;
using S1API.Money;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using UnityEngine;

namespace Schedule2.Products
{
    // The server sees the completed transaction. Only the offering player
    // has a matching local OfferMode submission. Never credit a preview.
    internal static class WalkUpSales
    {
        private sealed class Receipt
        {
            public string Customer = "";
            public float Paid;
            public Dictionary<string, int> Items = new();
        }

        private static readonly WalkUpOffer Local = new();
        internal static void Reset() => Local.Clear();
        internal static void Submitted(string customer, float amount, SaleContents stock) =>
            Local.Submit(customer, amount, stock.Units, Time.realtimeSinceStartup);

        internal static void Confirm(string customer, float amount, SaleContents stock)
        {
            if (!GameBridge.IsHost || !float.IsFinite(amount) || amount <= 0) return;
            var sale = new Receipt { Customer = customer, Paid = amount, Items = new Dictionary<string, int>(stock.Units) };
            if (!Pay(sale) && Player.All.Count > 1) CoopLink.Broadcast('W', sale);
        }

        internal static void Receive(int? peer, string body)
        {
            if (!peer.HasValue && !GameBridge.IsHost && CoopLink.Read<Receipt>(body) is { Items.Count: > 0 } receipt)
                Pay(receipt);
        }

        private static bool Pay(Receipt sale)
        {
            int extra = Local.Confirm(sale.Customer, sale.Paid, sale.Items, Time.realtimeSinceStartup);
            if (extra <= 0) return false;
            Money.ChangeCashBalance(extra);
            return true;
        }
    }
}
