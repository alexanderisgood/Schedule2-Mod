using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using S1API.Logging;
using Schedule2.Core.Logistics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Properties
{
    // FishNet can deliver furniture before the guest's bunker floors and walls exist.
    internal static class GuestPlacementSync
    {
        private static readonly Log Logger = new("Schedule2.Join");
        private static readonly GuestPlacementQueue Queue = new(target => ((Object)target).GetInstanceID());
        private static readonly HashSet<Guid> Grids = new(), Surfaces = new();
        private static bool _installed, _warned;
        private static int _attemptFrame = -1;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (_installed) return;
            _installed = true;
            try
            {
                BunkerProperty.PlacementParents(id => Grids.Add(id), id => Surfaces.Add(id));
                Patch(harmony, "GridItem", nameof(BeforeGridPlacement));
                Patch(harmony, "SurfaceItem", nameof(BeforeSurfacePlacement));
            }
            catch (Exception error)
            {
                Logger.Warning($"Guest bunker placement sync unavailable. {error.GetBaseException().Message}");
            }
        }

        private static void Patch(HarmonyLib.Harmony harmony, string itemName, string hook)
        {
            var type = GameBridge.GetGameType("ScheduleOne.EntityFramework." + itemName);
            if (type == null) return;
            string name = $"Initialize{itemName}_Client";
            var methods = GuestPlacementQueue.FindClientInitializers(type, $"RpcLogic___{name}_", name, 6);
            if (methods.Count == 0) Logger.Warning($"No compatible {itemName} client initializer was found.");
            var prefix = new HarmonyMethod(typeof(GuestPlacementSync), hook) { priority = Priority.First };
            foreach (var method in methods)
            {
                try { harmony.Patch(method, prefix: prefix); }
                catch (Exception error)
                {
                    Logger.Warning($"Could not guard {type.Name}.{method.Name}. {error.GetBaseException().Message}");
                }
            }
        }

        // Indexed arguments also work with HarmonyX builds that cannot emit __args.
        private static bool BeforeGridPlacement(object __instance, MethodBase __originalMethod,
            object? __0, object? __1, object? __2, object? __3, object? __4, object? __5) =>
            GuardPlacement(__instance, __originalMethod, Grids, __0, __1, __2, __3, __4, __5);

        private static bool BeforeSurfacePlacement(object __instance, MethodBase __originalMethod,
            object? __0, object? __1, object? __2, object? __3, object? __4, object? __5) =>
            GuardPlacement(__instance, __originalMethod, Surfaces, __0, __1, __2, __3, __4, __5);

        private static bool GuardPlacement(object instance, MethodBase original, HashSet<Guid> parents,
            object? a, object? b, object? c, object? d, object? e, object? f)
        {
            if (!BunkerProperty.WaitingForFloors && Queue.Count == 0) return true;
            bool deferred = false;
            try
            {
                if (instance is not Object target || target == null || !VisibilityClient.IsRemote()) return true;

                // Even a later placement outside the bunker supersedes the pending one.
                Queue.Cancel(target);
                if (Queue.IsReplaying || !BunkerProperty.WaitingForFloors) return true;
                object?[] snapshot = { a, b, c, d, e, f };
                if (GuestPlacementQueue.FindParent(original, snapshot, parents) is not { } parent) return true;
                // Preparing the floors may synchronously flush and move this same item
                // again. Let that newer callback cancel the original before it can run.
                deferred = Queue.Enqueue(target, parent, () => original.Invoke(instance, snapshot));
                if (!deferred)
                {
                    WarnOnce("Guest bunker placement queue is full. Further items use native placement.");
                    return true;
                }
                if (_attemptFrame != Time.frameCount)
                {
                    _attemptFrame = Time.frameCount;
                    BunkerProperty.TryPrepare();
                }
            }
            catch (Exception error)
            {
                WarnOnce($"Guest placement guard failed. {error.GetBaseException().Message}");
            }
            return !deferred;
        }

        // MapExpansions verifies every grid and surface before the world state succeeds.
        // If setup failed, give the native callbacks one isolated attempt at load completion.
        internal static void Flush(bool final = false)
        {
            if (Queue.Count == 0 || Queue.IsReplaying) return;
            if (!VisibilityClient.IsRemote()) { Clear(); return; }
            if (final && BunkerProperty.AppliedBays == null)
                WarnOnce($"Bunker floors unavailable at load completion. Trying {Queue.Count} native placement(s).");
            var (replayed, _, dropped) = Queue.DrainReady(
                _ => final || BunkerProperty.AppliedBays.HasValue,
                target => target is Object item && item != null,
                (guid, error) => WarnOnce($"Guest placement on {guid} failed. {error.GetBaseException().Message}"));
            if (replayed > 0 || dropped > 0)
                Logger.Msg($"Guest bunker placements replayed {replayed}, skipped {dropped}.");
        }

        private static void WarnOnce(string message)
        {
            if (_warned) return;
            _warned = true;
            Logger.Warning(message);
        }

        internal static void Clear()
        {
            Queue.Clear();
            _attemptFrame = -1;
            _warned = false;
        }
    }
}
