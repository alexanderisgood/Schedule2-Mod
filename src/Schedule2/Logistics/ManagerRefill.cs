using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Logistics;
using Schedule2.Core.Performance;
using static Schedule2.Logistics.DispatchNative;

namespace Schedule2.Logistics
{
    internal static partial class ManagerVan
    {
        // A reserved stack is still on board. Count it, but never change it
        // while a Handler or another interaction owns the slot.
        private static bool Locked(object slot) => GameBridge.GetMember(slot, "IsLocked") is true ||
            GameBridge.GetMember(slot, "IsAddLocked") is true || GameBridge.GetMember(slot, "IsRemovalLocked") is true;

        private static IEnumerable<(string Id, int Quantity)> StockOnBoard(Parked van)
        {
            int seen = 0;
            foreach (var slot in Members(van.Storage, "ItemSlots"))
            {
                seen++;
                var item = GameBridge.GetMember(slot, "ItemInstance");
                if (GameBridge.GetMember(slot, "Quantity") is not int quantity || (item == null && quantity != 0))
                    throw new InvalidOperationException("Cannot read van slot.");
                if (item != null) yield return (NativeMetadata.ReadItemId(item) ?? "", quantity);
            }
            // Members skips null slots during initialization. Never buy goods
            // based on a partial view of the trunk.
            if (seen == 0 || !Equals(GameBridge.GetMember(van.Storage, "SlotCount"), seen))
                throw new InvalidOperationException("Incomplete van inventory.");
        }

        // Same native item format as ItemSet. Keep only the purchased packs so
        // a delayed receipt never restores goods unloaded during the wait.
        private static string SavePack(object item)
        {
            var data = Method(item, "GetItemData", 0)?.Invoke(item, null);
            return Method(data, "GetJson", 1)?.Invoke(data, new object[] { false }) is string { Length: > 0 } json
                ? json : throw new InvalidOperationException("Cannot save a refill.");
        }

        private sealed class Addition
        {
            internal readonly object Slot, Pack;
            internal readonly string Id;
            internal readonly int Before, After;

            internal Addition(object slot, object pack, string id, int before, int amount)
            {
                Slot = slot;
                Id = id;
                Before = before;
                After = checked(before + amount);
                if (Method(slot, "ReplicateStoredInstance", 0) == null ||
                    (before == 0 ? Method(slot, "SetStoredItem", 2) == null || Method(slot, "ClearStoredInstance", 1) == null
                        : Method(slot, "SetQuantity", 2) == null))
                    throw new InvalidOperationException("Cannot sync refill.");
                // Every empty slot needs its own instance and event handlers.
                Pack = before != 0 ? pack :
                    Method(pack, "GetCopy", 1)?.Invoke(pack, new object[] { amount })
                        ?? throw new InvalidOperationException("Cannot split refill stack.");
                if (before == 0 && (NativeMetadata.ReadItemId(Pack) != id ||
                    !Equals(GameBridge.GetMember(Pack, "Quantity"), amount)))
                    throw new InvalidOperationException("Invalid refill stack.");
            }

            internal void Write(bool revert)
            {
                if (Before > 0)
                    Method(Slot, "SetQuantity", 2)!.Invoke(Slot, new object[] { revert ? Before : After, true });
                else if (revert)
                    Method(Slot, "ClearStoredInstance", 1)!.Invoke(Slot, new object[] { true });
                else
                    Method(Slot, "SetStoredItem", 2)!.Invoke(Slot, new[] { Pack, (object)true });
                if (!Equals(GameBridge.GetMember(Slot, "Quantity"), revert ? Before : After) ||
                    (!revert && NativeMetadata.ReadItemId(GameBridge.GetMember(Slot, "ItemInstance")) != Id))
                    throw new InvalidOperationException("Refill quantity changed.");
            }
        }

        // Plan against real filters, free space and stack compatibility before
        // spending anything. No compaction or replacement of existing goods.
        private static List<Addition>? PlanRefill(Parked van, object?[] packs)
        {
            var slots = Members(van.Storage, "ItemSlots").Where(s => !Locked(s)).ToList();
            var changes = new List<Addition>();
            foreach (var group in packs.GroupBy(NativeMetadata.ReadItemId))
            {
                if (string.IsNullOrEmpty(group.Key)) throw new InvalidOperationException("Missing refill item.");
                int remaining = group.Sum(p => GameBridge.GetMember(p!, "Quantity") as int? ?? 0);
                if (remaining <= 0) throw new InvalidOperationException("Invalid refill quantity.");
                var sample = group.First()!;
                // Fill compatible partial stacks before claiming empty slots.
                for (int pass = 0; pass < 2 && remaining > 0; pass++)
                {
                    for (int i = 0; i < slots.Count && remaining > 0; i++)
                    {
                        var slot = slots[i];
                        var item = GameBridge.GetMember(slot, "ItemInstance");
                        if (pass == 0 ? item == null || NativeMetadata.ReadItemId(item) != group.Key : item != null) continue;
                        if (Method(slot, "GetCapacityForItem", 2)?.Invoke(slot, new[] { sample, (object)true }) is not int space ||
                            space <= 0 || GameBridge.GetMember(slot, "Quantity") is not int have) continue;
                        int amount = Math.Min(space, remaining);
                        changes.Add(new Addition(slot, sample, group.Key!, have, amount));
                        slots.RemoveAt(i--);
                        remaining -= amount;
                    }
                }
                if (remaining != 0) return null;
            }
            return changes.Count == 0 ? null : changes;
        }

        private static void ApplyRefill(ManagerOrder job, Stop bay, Parked van, List<Addition> changes)
        {
            if (job.PendingPayment != null || !job.HasRefill || Open(van.Storage) || !GameBridge.IsHost)
                throw new InvalidOperationException("Refill is not ready.");
            int attempted = 0;
            try
            {
                foreach (var change in changes)
                {
                    if (Locked(change.Slot) || !Equals(GameBridge.GetMember(change.Slot, "Quantity"), change.Before) ||
                        (change.Before != 0 && NativeMetadata.ReadItemId(GameBridge.GetMember(change.Slot, "ItemInstance")) != change.Id))
                        throw new InvalidOperationException("Van changed during refill.");
                    attempted++;
                    change.Write(false);
                }
                job.Cargo = ReadCargo(van);
            }
            catch
            {
                // No slot updates have been sent yet. Keep the paid packs for
                // the next attempt and roll back only our own local changes.
                while (attempted > 0) changes[--attempted].Write(true);
                throw;
            }
            job.FinishRefill();
            van.Count = -1;
            van.RefilledSlots = changes.Select(c => c.Slot).ToList();
            van.NeedsReplication = true;
            BindDock(bay, van);
        }
    }
}
