using System;
using System.Linq;
using S1API.Items;
using S1API.Products;
using Schedule2.Clinic;
using Schedule2.Core.Lab;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        private sealed partial class Bench
        {
            private LabBatch? _resolved;
            private ItemDefinition? _product;
            private object? _sample;

            private static bool InUse(Component? shelf, out object storage)
            {
                storage = null!;
                if (shelf == null || GameBridge.GetMember(shelf, "StorageEntity") is not { } inventory ||
                    GameBridge.GetMember(inventory, "IsOpened") is true ||
                    GameBridge.GetMember(shelf, "NPCUserObject") is UnityEngine.Object user && user != null ||
                    GameBridge.GetMember(shelf, "PlayerUserObject") is UnityEngine.Object player && player != null)
                    return true;
                storage = inventory;
                return false;
            }

            private bool Input(out object slot, out LabBatch batch)
            {
                slot = batch = null!;
                if (InUse(Source, out var storage))
                { Report("Waiting for the supply shelf to close."); return false; }
                foreach (var stack in DispatchNative.Stocks(storage, false, requiredId: Order.Input))
                {
                    if (stack.Id != Order.Input || MixingStations.Packaged(stack.Item) ||
                        GameBridge.GetMember(stack.Slot, "IsLocked") is true) continue;
                    var proposed = ResolveInput(Order.Equipment, stack.Id, stack.Quantity, ClinicModule.Now);
                    if (proposed == null) continue;
                    if (!Allowed(proposed, out var message)) { Report(message, true); return false; }
                    if (proposed.Recipe() is { } plain && ItemManager.GetDefinition(plain.Output) is not CustomProductDefinition)
                    { Report("Recipe unavailable.", true); return false; }
                    batch = proposed;
                    slot = stack.Slot;
                    return true;
                }
                Report($"Refill with loose {ItemManager.GetDefinition(Order.Input)?.Name ?? "supplies"}.", true);
                return false;
            }

            private static int Count(object slot, string id) =>
                GameBridge.GetMember(slot, "ItemInstance") is { } item && GameBridge.GetMember(item, "ID") as string == id &&
                GameBridge.GetMember(slot, "Quantity") is int qty ? qty : 0;

            // The host mutates the local slot once, updates the paid batch,
            // then replicates that slot. Never replay a write on an RPC error.
            internal void StartBatch()
            {
                if (!Input(out var slot, out var batch) || LabSaveData.Batches is not { } batches) return;
                if (DispatchNative.Method(slot, "ChangeQuantity", 2) is not { } debit ||
                    DispatchNative.Method(slot, "ReplicateStoredInstance", 0) is not { } sync)
                { Report("Can't update the supply shelf.", true); return; }
                if (!Order.Load(batches, batch, ClinicModule.Now, () => Count(slot, Order.Input),
                        n => debit.Invoke(slot, new object[] { -n, true })))
                { Report("Check the supply stack.", true); return; }
                Report("Batch started");
                sync.Invoke(slot, null);
                if (Order.Equipment == PillPress) StrikePress(Order.Station);
            }

            private static object? NativeStack(ItemDefinition item, int count)
            {
                var stack = GameBridge.GetMember(item.CreateInstance(count), "S1ItemInstance");
                return stack != null && CountOf(stack) == count && GameBridge.GetMember(stack, "ID") as string == item.ID &&
                    !MixingStations.Packaged(stack) ? stack : null;
                static int CountOf(object item) => GameBridge.GetMember(item, "Quantity") is int count ? count : 0;
            }

            private static int Space(object slot, string id, object sample)
            {
                if (GameBridge.GetMember(slot, "IsLocked") is true ||
                    GameBridge.GetMember(slot, "IsAddLocked") is true ||
                    GameBridge.GetMember(slot, "ItemInstance") is { } existing &&
                    (GameBridge.GetMember(existing, "ID") as string != id || MixingStations.Packaged(existing)))
                    return 0;
                return DispatchNative.Method(slot, "GetCapacityForItem", 2)?.Invoke(slot, new[] { sample, true })
                    is int free ? Math.Max(0, free) : 0;
            }

            private bool CanStore(out object inventory, out ItemDefinition product, out object sample)
            {
                sample = inventory = product = null!;
                if (Batch == null) return false;
                if (!Allowed(Batch, out var reason)) { Report(reason, true); return false; }
                if (InUse(Output, out inventory)) { Report("Waiting for the output shelf to close."); return false; }
                if (_resolved != Batch || _product == null)
                {
                    _product = MixFor(Batch) is { } mix ? BatchProducts.Create(mix) :
                        ItemManager.GetDefinition(Batch.Recipe()!.Output);
                    _resolved = Batch;
                    _sample = null;
                }
                if (_product == null || (_sample ??= NativeStack(_product, 1)) is not { } probe)
                { Report("Output unavailable. Collect by hand.", true); return false; }
                product = _product;
                sample = probe;
                int needed = Batch.OutputCount();
                foreach (var slot in DispatchNative.Members(inventory, "ItemSlots"))
                {
                    needed -= Space(slot, product.ID, probe);
                    if (needed <= 0) return true;
                }
                Report($"Make room for {Batch.OutputCount()} × {product.Name} or check filters.", true);
                return false;
            }

            internal void FinishBatch()
            {
                if (Batch == null || LabSaveData.Batches is not { } batches ||
                    !CanStore(out var storage, out var product, out var probe)) return;
                if (MixFor(Batch) is { } data) Announce(product.ID, data);
                int stored = 0;
                foreach (var slot in DispatchNative.Members(storage, "ItemSlots")
                             .OrderBy(s => Count(s, product.ID) == 0))
                {
                    int space = Space(slot, product.ID, probe);
                    if (space == 0 || DispatchNative.Method(slot, "AddItem", 2) is not { } add ||
                        DispatchNative.Method(slot, "ReplicateStoredInstance", 0) is not { } sync) continue;
                    int moved = Order.Store(batches, Batch, ClinicModule.Now, space, () => Count(slot, product.ID),
                        n =>
                        {
                            if (NativeStack(product, n) is { } items) add.Invoke(slot, new[] { items, true });
                        });
                    if (moved == 0) continue;
                    stored += moved;
                    sync.Invoke(slot, null);
                    if (!batches.ContainsKey(Order.Station)) break;
                }
                if (stored == 0) { Report("Check output shelf filters.", true); return; }
                RecordPress(Batch, product.ID);
                Discover(product);
                Report($"Stored {stored} × {product.Name}");
                _resolved = null;
                _product = null;
                _sample = null;
            }
        }
    }
}
