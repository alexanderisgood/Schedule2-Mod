using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using S1API.Money;
using S1API.Shops;
using Schedule2.Core.Logistics;
using static Schedule2.Logistics.DispatchNative;

namespace Schedule2.Logistics
{
    // Read the shop listings themselves. No shopping cart, app, delivery ID or
    // shop vehicle is borrowed from a manual order.
    internal sealed class ManagerSupply
    {
        internal readonly Dictionary<string, ManagerOrder.Listing> Listings = new();
        private readonly Dictionary<string, object> _rows = new();

        // S1API can cache a partial shop list during load. Refresh when the
        // picker opens or a saved order's shop is missing from that snapshot.
        private static Shop[] RefreshShops()
        {
            typeof(ShopManager).GetMethod("InvalidateCache", BindingFlags.Static | BindingFlags.NonPublic)
                ?.Invoke(null, null);
            return ShopManager.GetAllShops();
        }

        internal static string[] Stores() => RefreshShops().Select(s => s.Name)
            .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().Where(s => Read(s).Listings.Count > 0)
            .OrderBy(s => s).ToArray();

        internal static ManagerSupply Read(string name)
        {
            var supply = new ManagerSupply();
            var shop = ShopManager.GetAllShops().FirstOrDefault(s => s.Name == name) ??
                RefreshShops().FirstOrDefault(s => s.Name == name);
            if (shop == null || GameBridge.GetMember(shop, "S1ShopInterface") is not { } native) return supply;
            foreach (var row in Members(native, "Listings"))
            {
                if (GameBridge.GetMember(row, "CanBeDelivered") is not true ||
                    GameBridge.GetMember(row, "Item") is not { } item ||
                    GameBridge.GetMember(item, "IsUnlocked") is not true ||
                    Method(row, "ShouldShow", 0)?.Invoke(row, null) is not true ||
                    GameBridge.GetMember(item, "ID") is not string id || id.Length == 0 ||
                    GameBridge.GetMember(item, "StackLimit") is not int limit || limit < 1 ||
                    GameBridge.GetMember(row, "Price") is not float price || !(price > 0) || float.IsInfinity(price))
                    continue;
                int stock = GameBridge.GetMember(row, "IsUnlimitedStock") is true ? int.MaxValue :
                    GameBridge.GetMember(row, "CurrentStockMinusCart") as int? ?? 0;
                supply.Listings[id] = new ManagerOrder.Listing(id, ReadString(item, "Name", id), limit, stock, price);
                supply._rows[id] = row;
            }
            return supply;
        }

        internal object[] Packs(Dictionary<string, int> cart)
        {
            var packs = new List<object>();
            foreach (var line in cart)
            {
                var item = GameBridge.GetMember(_rows[line.Key], "Item")!;
                var make = Method(item, "GetDefaultInstance", 1) ?? throw new MissingMethodException("GetDefaultInstance");
                if (Listings[line.Key].Stock != int.MaxValue && Method(_rows[line.Key], "RemoveStock", 1) == null)
                    throw new MissingMethodException("RemoveStock");
                int remaining = line.Value;
                while (remaining > 0)
                {
                    int amount = Math.Min(remaining, Listings[line.Key].Limit);
                    if (make.Invoke(item, new object[] { amount }) is not { } pack ||
                        ReadString(pack, "ID") != line.Key || GameBridge.GetMember(pack, "Quantity") is not int qty ||
                        qty != amount) throw new InvalidOperationException("Order contents changed.");
                    packs.Add(pack);
                    remaining -= amount;
                }
            }
            return packs.ToArray();
        }

        internal void Charge(ManagerOrder order, float price, string site)
        {
            var taken = new List<(object Row, int Stock)>();
            float before = Money.GetOnlineBalance();
            if (!(before >= price) || price <= 0) throw new InvalidOperationException("Check bank balance.");
            bool charging = false;
            try
            {
                foreach (var line in order.Cart)
                {
                    if (Listings[line.Key].Stock == int.MaxValue) continue;
                    var row = _rows[line.Key];
                    if (GameBridge.GetMember(row, "CurrentStock") is not int stock || stock < line.Value ||
                        Method(row, "SetStock", 2) == null) throw new InvalidOperationException("Stock unavailable.");
                    taken.Add((row, stock));
                    Method(row, "RemoveStock", 1)!.Invoke(row, new object[] { line.Value });
                    if (!Equals(GameBridge.GetMember(row, "CurrentStock"), stock - line.Value))
                        throw new InvalidOperationException("Could not reserve stock.");
                }
                // A normal return commits the order. The synchronized balance
                // can still show the old value until a later network update.
                charging = true;
                Money.CreateOnlineTransaction(order.Store, -price, 1, site);
            }
            catch
            {
                // S1API raises OnBalanceChanged after submitting the debit.
                if (charging && Money.GetOnlineBalance() < before) return;
                foreach (var (row, stock) in taken)
                    Method(row, "SetStock", 2)!.Invoke(row, new object[] { stock, true });
                throw;
            }
        }
    }
}
