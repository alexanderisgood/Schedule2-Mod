using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using S1API.Items;
using S1API.Logging;
using S1API.Products;
using Schedule2.Core.Market;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Products
{
    internal static class WeedCuts
    {
        internal static readonly StrainLabels Labels = new();
        private static readonly Log Logger = new("Schedule2.Strains");
        private static bool _active, _warned;
        private static float _checkAt;

        internal static void Register(string id, BatchProducts.BatchDescriptor data)
        {
            if (!StrainLabels.IsPlainCut(data.Composition)) return;
            ProductPackaging.RegisterWeed(id, data.Template);
            if (ItemManager.GetDefinition(data.Template) is ProductDefinition source &&
                source is not CustomProductDefinition && source.PrimaryDrugType == DrugType.Marijuana &&
                Labels.Register(id, data.Composition, source.ID, data.Strain)) _active = true;
        }

        internal static void Reset()
        {
            Labels.Reset();
            _checkAt = 0;
            _active = _warned = false;
        }

        internal static void CheckStock()
        {
            if (!_active || Time.unscaledTime < _checkAt) return;
            _checkAt = Time.unscaledTime + 3f;
            try
            {
                var listed = new HashSet<string>(ProductManager.ListedProducts.Select(p => p.ID),
                    StringComparer.OrdinalIgnoreCase);
                HideOldRows(listed);
                if (!GameBridge.IsHost || listed.Count == 0 || !Labels.AnyListed(listed)) return;
                foreach (var npc in DispatchNative.Dealers())
                {
                    CheckSlots(DispatchNative.DealerInventory(npc));
                    CheckSlots(GameBridge.GetMember(npc.Dealer, "Component"));
                }

                void CheckSlots(object? owner)
                {
                    if (owner == null) return;
                    foreach (var slot in DispatchNative.Members(owner, "ItemSlots").ToArray())
                    {
                        if (GameBridge.GetMember(slot, "ItemInstance") is not { } item ||
                            GameBridge.GetMember(item, "ID") is not string id || !Labels.Hidden(id) ||
                            !listed.Contains(Labels.Listing(id)) || GameBridge.GetMember(slot, "IsRemovalLocked") is true ||
                            GameBridge.GetMember(slot, "IsAddLocked") is true ||
                            CustomerSales.PackagedProduct(item) is not { } packet) continue;
                        StockDealer(slot, packet, Labels.Listing(id));
                    }
                }
            }
            catch (Exception error)
            {
                if (!_warned) Logger.Warning($"Could not match strain stock: {error.GetBaseException().Message}");
                _warned = true;
            }
        }

        // Older saves explicitly discovered (and sometimes listed) the cut. The
        // inventory definition remains registered even when its phone row is gone.
        private static void HideOldRows(HashSet<string> listed)
        {
            var manager = GameBridge.GetGameType("ScheduleOne.Product.ProductManager");
            if (manager == null) return;
            var discovered = AccessTools.Property(manager, "DiscoveredProducts")?.GetValue(null) ??
                AccessTools.Field(manager, "DiscoveredProducts")?.GetValue(null);
            if (discovered == null) return;
            foreach (var product in ProductManager.DiscoveredProducts.OfType<CustomProductDefinition>()
                         .Where(p => Labels.Hidden(p.ID)))
            {
                if (listed.Contains(product.ID))
                {
                    if (!GameBridge.IsHost) continue;
                    product.SetListed(false);
                }
                if (GameBridge.NativeProduct(product) is { } native)
                    DispatchNative.Method(discovered, "Remove", 1)?.Invoke(discovered, new[] { native });
            }
        }

        // Native dealers reserve and consume by exact ID, not by effect or name.
        // At intake only, book sealed stock under the advertised strain. Keep the
        // wrapper, quantity and quality. Loose inventory keeps the recipe id.
        private static void StockDealer(object slot, object packet, string strain)
        {
            if (GameBridge.GetMember(packet, "Quantity") is not int count || count <= 0 ||
                GameBridge.GetMember(packet, "Quality") is not { } grade ||
                GameBridge.GetMember(packet, "AppliedPackaging") is not { } pack ||
                GameBridge.GetMember(pack, "ID") is not string wrap ||
                ItemManager.GetDefinition(wrap) is not PackagingDefinition packaging ||
                ItemManager.GetDefinition(strain) is not ProductDefinition source || source is CustomProductDefinition ||
                source.PrimaryDrugType != DrugType.Marijuana || count > source.StackLimit ||
                source.CreatePackagedInstance(count, packaging) is not { } stock ||
                GameBridge.GetMember(stock, "S1ProductInstance") is not { } native ||
                DispatchNative.Method(slot, "SetStoredItem", 2) is not { } store ||
                DispatchNative.Method(packet, "GetTotalAmount", 0)?.Invoke(packet, null) is not int units || units < 1)
                return;

            if (!Equals(GameBridge.GetMember(native, "Quality"), grade) &&
                !DispatchNative.SetMember(native, "Quality", grade)) return;
            bool Matches(object entry) => GameBridge.GetMember(entry, "ID") as string == strain &&
                GameBridge.GetMember(entry, "Quantity") is int n && n == count &&
                Equals(GameBridge.GetMember(entry, "Quality"), grade) &&
                GameBridge.GetMember(entry, "AppliedPackaging") is { } after &&
                GameBridge.GetMember(after, "ID") as string == wrap &&
                DispatchNative.Method(entry, "GetTotalAmount", 0)?.Invoke(entry, null) is int total && total == units;
            if (!Matches(native) || GameBridge.GetMember(slot, "ItemInstance") is not { } current ||
                !MixingStations.SameSlot(current, packet)) return;
            bool committed = false;
            try
            {
                store.Invoke(slot, new object[] { native, true });
                committed = GameBridge.GetMember(slot, "ItemInstance") is { } item &&
                    CustomerSales.PackagedProduct(item) is { } result && Matches(result);
            }
            finally
            {
                if (!committed) store.Invoke(slot, new object[] { packet, true });
            }
        }
    }
}
