using System;
using System.Collections.Generic;
using HarmonyLib;
using S1API.Logging;
using Schedule2.Core.Inventory;
using Schedule2.Logistics;
using UnityEngine;
using UnityEngine.Events;

namespace Schedule2.Inventory
{
    internal static class DealerStorage
    {
        private const string Inventory = "ScheduleOne.NPCs.NPCInventory";
        private const string Dealer = "ScheduleOne.Economy.Dealer";
        private static readonly Log Logger = new("Schedule2.Dealers");
        private static readonly Dictionary<int, (Component Owner, DealerCapacity Plan)> Plans = new();

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            void Hook(string name, string method, bool before)
            {
                try
                {
                    if (GameBridge.GetGameType(name) is not { } type ||
                        AccessTools.Method(type, method, Type.EmptyTypes) is not { } target) return;
                    var hook = new HarmonyMethod(typeof(DealerStorage), before ? nameof(BeforeTrade) : nameof(Check))
                        { priority = before ? Priority.First : Priority.Last };
                    if (before) harmony.Patch(target, prefix: hook);
                    else harmony.Patch(target, postfix: hook);
                }
                catch (Exception ex) { Logger.Warning($"Dealer {method} hook unavailable. " + ex.GetBaseException().Message); }
            }
            // Allocate real slots before native save/replication can address them.
            // Start and TradeItems also cover reinitialised inventories and late dealers.
            Hook(Inventory, "Awake", false);
            Hook(Inventory, "Start", false);
            Hook(Dealer, "TradeItems", true);
            DealerDisplay.Install(harmony);
        }

        private static void BeforeTrade(Component __instance)
        {
            Check(__instance);
            DealerDisplay.Trade(__instance);
        }

        internal static object? Slots(Component dealer)
        {
            var inventory = GameBridge.GetMember(dealer, "Inventory") as Component ??
                GameBridge.GetNativeComponent(dealer.gameObject, Inventory) as Component;
            return inventory == null ? null : GameBridge.GetMember(inventory, "ItemSlots");
        }

        internal static void Loaded()
        {
            try
            {
                foreach (var npc in DispatchNative.Dealers())
                    if (GameBridge.GetMember(npc, "S1NPC") is Component native && native != null) Check(native);
            }
            catch (Exception ex) { Logger.Warning("Checking loaded dealers. " + ex.GetBaseException().Message); }
        }

        // NPCInventory owns the playable slots. Dealer.ItemSlots are private
        // overflow for splitting packages and must never be counted as trade space.
        internal static void Check(Component __instance)
        {
            try
            {
                if (__instance == null ||
                    GameBridge.GetNativeComponent(__instance.gameObject, Dealer) is not Component dealer ||
                    dealer == null) return;
                var inventory = GameBridge.GetMember(dealer, "Inventory") as Component ??
                    GameBridge.GetNativeComponent(dealer.gameObject, Inventory) as Component;
                if (inventory == null || GameBridge.GetMember(inventory, "ItemSlots") is not { } slots) return;
                int Count() => GameBridge.GetMember(slots, "Count") as int? ?? -1;
                int current = Count();
                if (current < 0) return;
                int configured = GameBridge.GetMember(inventory, "SlotCount") as int? ?? 0;
                int id = inventory.GetInstanceID();
                if (!Plans.TryGetValue(id, out var entry) || entry.Owner != inventory)
                {
                    int dataCount = GameBridge.GetMember(dealer, "NPCData") is { } data &&
                        GameBridge.GetMember(data, "Inventory") is { } settings
                        ? GameBridge.GetMember(settings, "InventorySlotCount") as int? ?? 0 : 0;
                    var plan = new DealerCapacity(configured, dataCount, current);
                    if (plan.Target == 0) return;
                    Plans[id] = entry = (inventory, plan);
                }
                int target = entry.Plan.Target;
                if (current < target)
                {
                    var type = GameBridge.GetGameType("ScheduleOne.ItemFramework.ItemSlot")!;
                    var bind = AccessTools.Method(type, "SetSlotOwner") ??
                        throw new MissingMethodException("ItemSlot.SetSlotOwner");
                    var owner = DispatchNative.Cast(inventory, bind.GetParameters()[0].ParameterType) ??
                        throw new InvalidCastException("NPCInventory slot owner");
                    var signal = GameBridge.GetMember(inventory, "onContentsChanged") as UnityEvent;
                    entry.Plan.Fill(Count, () =>
                    {
                        var slot = Activator.CreateInstance(type)!;
                        if (signal != null) Listen(slot, signal);
                        // SetSlotOwner appends once and gives RPCs their native slot index.
                        bind.Invoke(slot, new[] { owner });
                    });
                    Logger.Msg($"Dealer trade slots {current} → {Count()} (target {target}).");
                }
                int actual = Count();
                if (configured > 0 && configured < actual)
                    DispatchNative.SetMember(inventory, "SlotCount", actual);
            }
            catch (Exception ex) { Logger.Warning("Expanding dealer inventory. " + ex.GetBaseException().Message); }
        }

        private static void Listen(object slot, UnityEvent signal)
        {
            var type = slot.GetType();
            var callback = AccessTools.Property(type, "onItemDataChanged")?.PropertyType ??
                AccessTools.Field(type, "onItemDataChanged")?.FieldType;
            Action notify = () => { if (signal != null) signal.Invoke(); };
            object? action = callback == typeof(Action) ? notify :
                callback?.GetMethod("op_Implicit", new[] { typeof(Action) })?.Invoke(null, new object[] { notify });
            if (action != null) DispatchNative.SetMember(slot, "onItemDataChanged", action);
        }

        internal static void Clear() => Plans.Clear();
    }
}
