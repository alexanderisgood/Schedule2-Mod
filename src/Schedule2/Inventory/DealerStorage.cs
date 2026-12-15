using System;
using System.Collections.Generic;
using HarmonyLib;
using S1API.Logging;
using Schedule2.Core.Inventory;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Inventory
{
    internal static class DealerStorage
    {
        private static readonly Log Logger = new("Schedule2.Dealers");
        private static readonly Dictionary<int, Component> Expanded = new();

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (GameBridge.GetGameType("ScheduleOne.NPCs.NPCInventory") is not { } inventory ||
                AccessTools.Method(inventory, "Awake", Type.EmptyTypes) is not { } awake) return;
            harmony.Patch(awake, prefix: new HarmonyMethod(typeof(DealerStorage), nameof(Expand))
                { priority = Priority.First });
        }

        // Trade, deliveries, saves and network replication all use the dealer's
        // NPCInventory. Let the game build and own the additional slots in Awake.
        // The separate Dealer.ItemSlots list is the game's overflow reserve.
        private static void Expand(Component __instance)
        {
            try
            {
                int id = __instance.GetInstanceID();
                if (Expanded.TryGetValue(id, out var existing) && existing == __instance) return;
                if (GameBridge.GetNativeComponent(__instance.gameObject, "ScheduleOne.Economy.Dealer") is not Component dealer ||
                    dealer == null) return;
                var inventory = GameBridge.GetNativeComponent(__instance.gameObject, "ScheduleOne.NPCs.NPCInventory") ?? __instance;
                if (GameBridge.GetMember(inventory, "SlotCount") is not int count) return;
                var slots = GameBridge.GetMember(inventory, "ItemSlots");
                int size = CarryCapacity.DealerSlots(count, slots == null ? 0 : GameBridge.GetMember(slots, "Count") as int? ?? 0);
                if (count == size || !DispatchNative.SetMember(inventory, "SlotCount", size)) return;
                Expanded[id] = __instance;
            }
            catch (Exception ex) { Logger.Warning("Could not expand dealer inventory. " + ex.GetBaseException().Message); }
        }

        internal static void Clear() => Expanded.Clear();
    }
}
