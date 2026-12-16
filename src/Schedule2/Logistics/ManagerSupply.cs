using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using S1API.Money;
using S1API.Shops;
using Schedule2.Core.Logistics;
using Schedule2.Core.Performance;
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
                        NativeMetadata.ReadItemId(pack) != line.Key || GameBridge.GetMember(pack, "Quantity") is not int qty ||
                        qty != amount) throw new InvalidOperationException("Order contents changed.");
                    packs.Add(pack);
                    remaining -= amount;
                }
            }
            return packs.ToArray();
        }

        internal static bool ConfirmFromLedger(ManagerOrder order)
        {
            if (order.PendingPayment is not { } payment) return true;
            var bank = GameBridge.NativeSingleton("ScheduleOne.Money.MoneyManager");
            foreach (var entry in Members(bank, "ledger"))
            {
                if (GameBridge.GetMember(entry, "unit_Amount") is float price &&
                    GameBridge.GetMember(entry, "quantity") is float count &&
                    payment.Matches(ReadString(entry, "transaction_Note"), price, count))
                {
                    order.ConfirmPayment();
                    return true;
                }
            }
            return false;
        }

        internal void Charge(ManagerOrder order, IReadOnlyDictionary<string, int> purchase, float price, string site)
        {
            var taken = new List<(object Row, int Stock)>();
            float before = Money.GetOnlineBalance();
            if (!GameBridge.IsHost || order.PendingPayment != null || !(price > 0 && before >= price && before - price < before))
                throw new InvalidOperationException("Check bank balance.");
            var payment = new ManagerPayment { Amount = price, Reference = $"{site} · {Guid.NewGuid().ToString("N").Substring(0, 12)}" };
            try
            {
                foreach (var line in purchase)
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
                order.PendingPayment = payment;
                Money.CreateOnlineTransaction("Manager · " + order.Store, -price, 1, payment.Reference);
            }
            catch
            {
                // An S1API balance listener can throw after a successful debit.
                if (order.PendingPayment != null && (payment.Debited(before, Money.GetOnlineBalance()) || ConfirmFromLedger(order)))
                {
                    order.ConfirmPayment();
                    return;
                }
                order.PendingPayment = null;
                foreach (var (row, stock) in taken)
                    Method(row, "SetStock", 2)!.Invoke(row, new object[] { stock, true });
                throw;
            }
            if (payment.Debited(before, Money.GetOnlineBalance())) order.ConfirmPayment();
        }
    }
}
