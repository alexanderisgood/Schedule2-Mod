using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using S1API.Items;
using S1API.Products;
using Schedule2.Clinic;
using Schedule2.Core.Lab;
using Schedule2.Logistics;
using UnityEngine.UI;

namespace Schedule2.Products
{
    internal static partial class MixingStations
    {
        private const string BrickStation = "ScheduleOne.ObjectScripts.BrickPress";
        private static string _brickCanvas = "ScheduleOne.UI.Stations.BrickPressInterface";
        private static bool _brickReady;
        private static (string Key, string Inputs, object Preview, bool Finished)? _brickStroke;
        private static readonly Dictionary<string, (BatchProducts.BatchDescriptor Batch, int Capacity, object Preview)>
            BrickVisuals = new();

        private static void InstallBrickPress(HarmonyLib.Harmony harmony)
        {
            try
            {
                var press = GameBridge.GetGameType(BrickStation);
                if (GameBridge.GetGameType(_brickCanvas) == null) _brickCanvas = "ScheduleOne.UI.Stations.BrickPressCanvas";
                var ui = GameBridge.GetGameType(_brickCanvas);
                if (press == null) throw new TypeLoadException("Missing Brick Press.");
                var enough = Find(press, "HasSufficientProduct");
                var product = enough.GetParameters().Single().ParameterType.GetElementType();
                if (product?.Name != "ProductItemInstance") throw new MissingMethodException("HasSufficientProduct(out product)");
                // Enable powder input only once both ends of the native task are hooked.
                harmony.Patch(Find(press, "CompletePress"), prefix: new HarmonyMethod(typeof(MixingStations), nameof(BrickComplete)));
                var check = AccessTools.Method(typeof(MixingStations), nameof(BrickEnough))!.MakeGenericMethod(product);
                harmony.Patch(enough, prefix: new HarmonyMethod(check));
                InstallHandlerPress(harmony);
                if (ui == null)
                {
                    _brickReady = _handlerReady;
                    Logger.Warning("Missing Brick Press interface. Manual powder pressing is unavailable.");
                    return;
                }
                harmony.Patch(Find(ui, "BeginButtonPressed"), prefix: new HarmonyMethod(typeof(MixingStations), nameof(BrickBegin)));
                _brickReady = true;
                Logger.Msg("Unpressed batches enabled on the Brick Press.");
                var status = ui.Name == "BrickPressCanvas" ? Find(ui, "Update") :
                    AccessTools.DeclaredMethod(ui, "UpdateInstruction", Type.EmptyTypes) ?? Find(ui, "Update");
                harmony.Patch(status, postfix: new HarmonyMethod(typeof(MixingStations), nameof(BrickHint)));
            }
            catch (Exception e) { Logger.Warning($"Brick Press powder support unavailable. {e.GetBaseException().Message}"); }
        }

        private static object? ViewedPress(object screen) =>
            GameBridge.GetMember(screen, "Press") ?? GameBridge.GetMember(screen, "Station");

        private static bool BrickInput(object slot)
        {
            var press = GameBridge.GetMember(slot, "SlotOwner") is { } owner && GameBridge.GetGameType(BrickStation) is { } type
                ? DispatchNative.Cast(owner, type) : null;
            if (press == null && GameBridge.NativeSingleton(_brickCanvas) is { } screen)
                press = ViewedPress(screen);
            return press != null && DispatchNative.Members(press, "ProductSlots").Any(s => SameSlot(slot, s));
        }

        private sealed class BrickLoad
        {
            internal readonly object[] Slots;
            internal readonly object Output;
            internal readonly PackagingDefinition Wrapper;
            internal readonly PowderBrick Plan;
            internal readonly BatchProducts.BatchDescriptor Batch;

            internal BrickLoad(object[] slots, object output, PackagingDefinition wrapper, PowderBrick plan,
                BatchProducts.BatchDescriptor batch)
            {
                Slots = slots;
                Output = output;
                Wrapper = wrapper;
                Plan = plan;
                Batch = batch;
            }
        }

        // A null hint means native stock. Invalid powder stays in the press
        // and never falls through to the game's loose-product conversion.
        private static BrickLoad? ReadBrick(object press, out string? hint, object? operatorObject = null)
        {
            hint = null;
            var slots = DispatchNative.Members(press, "ProductSlots").ToArray();
            string? Id(object slot) => GameBridge.GetMember(slot, "ItemInstance") is { } item
                ? GameBridge.GetMember(item, "ID") as string : null;
            if (slots.Length != 2) return null;
            var first = Id(slots[0]);
            var second = Id(slots[1]);
            if (first?.StartsWith(PillBatches.Prefix, StringComparison.Ordinal) != true &&
                second?.StartsWith(PillBatches.Prefix, StringComparison.Ordinal) != true) return null;

            hint = "Check the powder and brick packaging";
            if (!ClinicModule.Ready || SameSlot(slots[0], slots[1]) ||
                GameBridge.GetMember(press, "BrickPackaging") is not { } packaging ||
                GameBridge.GetMember(packaging, "ID") is not string id ||
                (ItemManager.GetDefinition(id) as PackagingDefinition ?? ProductPopulator.GetPackaging(id))
                    is not { Quantity: > 0 } wrapper ||
                GameBridge.GetMember(press, "OutputSlot") is not { } output || slots.Any(s => SameSlot(s, output)))
                return null;
            if (first != null && second != null && first != second)
            { hint = "Use the same unpressed mix in both slots"; return null; }
            int a = Quantity(slots[0]), b = Quantity(slots[1]);
            if (a + b < wrapper.Quantity)
            { hint = $"Unpressed mix · {a + b}/{wrapper.Quantity} for one brick"; return null; }
            if (PowderBrick.Plan(first, a, second, b, wrapper.Quantity) is not { } plan ||
                PillBatches.Packet(plan.Packet) is not { } batch)
            { hint = "Missing the recipe for this mix"; return null; }
            operatorObject ??= GameBridge.GetMember(press, "PlayerUserObject");
            if (slots.Any(s => ReservedForOther(s, operatorObject) || GameBridge.GetMember(s, "IsRemovalLocked") is true ||
                    GameBridge.GetMember(s, "ItemInstance") is { } item && Packaged(item)))
            { hint = "Check the input slot locks"; return null; }
            if (LabRecipe.Restriction(batch.Composition) is { } unlock && !unlock.Available(ClinicModule.Rank))
            { hint = $"{unlock.Name} requires {LabProducts.RequiredRank(unlock)}"; return null; }
            if (!PowderBrick.CanUseTray(GameBridge.GetMember(output, "ItemInstance") != null || Quantity(output) != 0,
                    ReservedForOther(output, operatorObject), GameBridge.GetMember(output, "IsAddLocked") is true,
                    GameBridge.GetMember(output, "SlotOwner") is { } owner && SameSlot(owner, press)))
            { hint = "Clear the output slot first"; return null; }
            hint = $"{plan.Capacity} × {batch.Name} → 1 brick";
            return new BrickLoad(slots, output, wrapper, plan, batch);
        }

        // The native pouring and handle task needs a ProductItemInstance. Give
        // it an unsaved visual of the parent product, never an inventory item.
        private static object? BrickVisual(object press, BrickLoad load)
        {
            if (StationId(press) is not { } key) return null;
            if (BrickVisuals.TryGetValue(key, out var cache) && cache.Batch == load.Batch &&
                cache.Capacity == load.Plan.Capacity)
                return cache.Preview;
            if (ItemManager.GetDefinition(load.Batch.Composition.Primary) is not CustomProductDefinition parent ||
                GameBridge.GetMember(parent.CreateInstance(load.Plan.Capacity, load.Batch.Quality), "S1ProductInstance")
                    is not { } preview) return null;
            preview = ProductItem(preview);
            BrickVisuals[key] = (load.Batch, load.Plan.Capacity, preview);
            return preview;
        }

        private static bool BrickEnough<T>(object __instance, ref T? __0, ref bool __result) where T : class
        {
            if (!_brickReady) return true;
            bool worker = _handlerReady && GameBridge.IsHost && !InUse(__instance, "PlayerUserObject");
            var load = ReadBrick(__instance, out var hint, worker ? GameBridge.GetMember(__instance, "NPCUserObject") : null);
            if (hint == null) return true;
            __0 = null;
            __result = false;
            if (load == null || Pending(__instance) || _transferring || worker && HandlerCooling(__instance, load)) return false;
            if (worker && HandlerPreview(__instance, load) is { } handler) __0 = handler as T;
            else if (_brickStroke is { Finished: false } stroke && stroke.Key == StationId(__instance) &&
                stroke.Inputs == load.Plan.Fingerprint) __0 = stroke.Preview as T;
            else if (worker || InUse(__instance, "PlayerUserObject") || GameBridge.NativeSingleton(_brickCanvas) is { } ui &&
                ViewedPress(ui) is { } viewed && SameSlot(viewed, __instance))
                __0 = BrickVisual(__instance, load) as T;
            __result = __0 != null;
            return false;
        }

        private static void BrickHint(object __instance)
        {
            if (!_brickReady || GameBridge.GetMember(__instance, "isOpen") is false ||
                ViewedPress(__instance) is not { } press) return;
            var load = ReadBrick(press, out var hint);
            if (hint == null) return;
            bool waiting = Pending(press);
            var busy = InUse(press, "NPCUserObject");
            var canStart = load != null && !busy && BrickVisual(press, load) != null;
            if (GameBridge.GetMember(__instance, "BeginButton") is Button begin)
                begin.interactable = !waiting && !_transferring && canStart;
            var error = StationError(press);
            SetText(__instance, "InstructionLabel", waiting ? "Waiting for the host…" :
                error.Length > 0 ? error : busy ? "Handler using the press" :
                load != null && !canStart ? "Waiting for the product to load" : hint);
        }

        private static bool BrickBegin(object __instance)
        {
            if (!_brickReady || ViewedPress(__instance) is not { } press) return true;
            _brickStroke = null;
            var load = ReadBrick(press, out var hint);
            if (hint == null) return true;
            if (load == null || _transferring || Pending(press) || InUse(press, "NPCUserObject") ||
                StationId(press) is not { } key ||
                BrickVisual(press, load) is not { } preview) return false;
            _brickStroke = (key, load.Plan.Fingerprint, preview, false);
            BrickVisuals.Remove(key);
            return true;
        }

        private static bool BrickComplete(object __instance, object __0)
        {
            if (!_brickReady) return true;
            if (__0 == null)
            {
                ReadBrick(__instance, out var message);
                return message == null;
            }
            var key = StationId(__instance);
            if (key != null && CompleteHandlerPress(__instance, key, __0)) return false;
            if (_brickStroke is not { } stroke || key != stroke.Key ||
                !SameSlot(stroke.Preview, __0) && (stroke.Finished ||
                    GameBridge.GetMember(__0, "ID") as string != GameBridge.GetMember(stroke.Preview, "ID") as string))
            {
                ReadBrick(__instance, out var hint);
                return hint == null;
            }
            // Only the native completion callback spends stock. Leaving the
            // task, opening the UI and previewing a full mould spend nothing.
            if (stroke.Finished || Pending(__instance) || _transferring) return false;
            _brickStroke = (stroke.Key, stroke.Inputs, stroke.Preview, true);
            if (!GameBridge.IsHost) RequestStart(stroke.Key, stroke.Inputs, brick: true);
            else if (SealBrick(__instance, stroke.Inputs) is { Length: > 0 } error) Error(stroke.Key, error);
            return false;
        }

        private static string SealBrick(object press, string expected, object? operatorObject = null)
        {
            if (!GameBridge.IsHost || _transferring || !_brickReady ||
                operatorObject == null && InUse(press, "NPCUserObject")) return "The press is busy.";
            var load = ReadBrick(press, out var hint, operatorObject);
            if (load == null || load.Plan.Fingerprint != expected) return load == null && hint != null ? hint : "Check both input stacks.";
            var plan = load.Plan;
            var slots = load.Slots;
            var output = load.Output;
            if (BatchProducts.Create(load.Batch) is not { } product || product.ID != plan.Product ||
                product.CreatePackagedInstance(1, load.Wrapper, load.Batch.Quality) is not { } package ||
                GameBridge.GetMember(package, "S1ProductInstance") is not { } brick || !ValidBrick(brick))
                return "Check the brick packaging.";
            // ReadBrick already verified the empty, machine-owned output in
            // this case. A player deposit capacity of zero is normal there.
            if (GameBridge.GetMember(output, "IsAddLocked") is not true &&
                (DispatchNative.Method(output, "GetCapacityForItem", 2)?.Invoke(output, new[] { brick, (object)false }) is not int room ||
                 room < 1)) return "Check the output slot.";

            bool ValidBrick(object item)
            {
                var actual = ProductItem(item);
                return GameBridge.GetMember(actual, "ID") as string == product.ID &&
                    GameBridge.GetMember(actual, "Quantity") is 1 &&
                    GameBridge.GetMember(actual, "AppliedPackaging") is { } wrap &&
                    GameBridge.GetMember(wrap, "ID") as string == load.Wrapper.ID &&
                    GameBridge.GetMember(actual, "Quality") is { } grade && Convert.ToInt32(grade) == (int)load.Batch.Quality &&
                    DispatchNative.Method(actual, "GetTotalAmount", 0)?.Invoke(actual, null) is int units && units == plan.Capacity;
            }

            var before = slots.Select(s => GameBridge.GetMember(s, "ItemInstance")).ToArray();
            var left = new[] { plan.FirstLeft, plan.SecondLeft };
            bool[] debit = { left[0] != Quantity(slots[0]), left[1] != Quantity(slots[1]) };
            bool committed = false;
            _transferring = true;
            try
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (debit[i]) SetItem(slots[i], Copy(before[i]!, left[i]));
                    if (!Matches(slots[i], plan.Packet, left[i])) return "Could not take the powder.";
                }
                SetItem(output, brick);
                if (GameBridge.GetMember(output, "ItemInstance") is not { } placed || !ValidBrick(placed))
                    return "The output slot refused the brick.";
                committed = true;
            }
            finally
            {
                try
                {
                    if (!committed)
                    {
                        if (GameBridge.GetMember(output, "ItemInstance") != null) SetItem(output, null);
                        for (int i = 0; i < slots.Length; i++)
                            if (debit[i]) SetItem(slots[i], before[i]);
                    }
                }
                finally { _transferring = false; }
            }

            // Register the finished recipe on peers before sending its native stack.
            LabStations.Announce(product.ID, load.Batch);
            Replicate(slots[0], slots[1], output);
            if (!ProductManager.DiscoveredProducts.Any(p => p.ID == product.ID)) product.Discover();
            return "";
        }

        private static void Replicate(params object[] slots)
        {
            foreach (var slot in slots)
            {
                try { DispatchNative.Method(slot, "ReplicateStoredInstance", 0)?.Invoke(slot, null); }
                catch (Exception e) { Logger.Warning($"Syncing the station slot failed. {e.GetBaseException().Message}"); }
            }
        }
    }
}
