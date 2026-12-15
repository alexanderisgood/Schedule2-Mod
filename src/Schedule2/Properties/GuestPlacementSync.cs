using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using S1API.Logging;
using Schedule2.Core.Logistics;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Properties
{
    // FishNet can deliver GridItem/SurfaceItem client initializers for Sublevel Bunker
    // furniture before the guest's bunker floors and wall surfaces are built. Prepare
    // the bunker immediately when a parent GUID is missing, or defer and replay once
    // that GUID is registered so replicated items and employee assignments stay intact.
    internal static class GuestPlacementSync
    {
        private static readonly Log Logger = new("Schedule2.Join");
        private static readonly GuestPlacementQueue Queue = new();
        private static MethodInfo? _isGuidRegistered;
        private static ConstructorInfo? _guidStringCtor;
        private static bool _installed;
        private static int _replayedTotal;
        private static bool _loggedReplay;

        internal static bool HasPending => Queue.Count > 0;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (_installed) return;
            _installed = true;
            try
            {
                ResolveGuidLookup();
                if (_isGuidRegistered == null || _guidStringCtor == null)
                {
                    Logger.Warning("Guest bunker placement guard unavailable: GUIDManager lookup was not found.");
                    return;
                }

                int patched = 0;
                patched += PatchPlacements(
                    harmony,
                    "ScheduleOne.EntityFramework.GridItem",
                    "RpcLogic___InitializeGridItem_Client_",
                    "InitializeGridItem_Client",
                    parameterCount: 6,
                    nameof(BeforeGridPlacement));
                patched += PatchPlacements(
                    harmony,
                    "ScheduleOne.EntityFramework.SurfaceItem",
                    "RpcLogic___InitializeSurfaceItem_Client_",
                    "InitializeSurfaceItem_Client",
                    parameterCount: 6,
                    nameof(BeforeSurfacePlacement));

                if (patched > 0)
                    Logger.Msg($"Guest bunker placement sync installed on {patched} client initializer(s).");
                else
                    Logger.Warning("Guest bunker placement sync found no client placement initializers to guard.");
            }
            catch (Exception error)
            {
                Logger.Warning($"Guest bunker placement sync unavailable: {error.GetBaseException().Message}");
            }
        }

        private static void ResolveGuidLookup()
        {
            var manager = GameBridge.GetGameType("Il2Cpp.GUIDManager") ?? GameBridge.GetGameType("GUIDManager");
            if (manager == null) return;
            var method = manager.GetMethod("IsGUIDAlreadyRegistered", BindingFlags.Public | BindingFlags.Static);
            if (method == null || method.ReturnType != typeof(bool)) return;
            var parameters = method.GetParameters();
            if (parameters.Length != 1) return;
            var ctor = parameters[0].ParameterType.GetConstructor(new[] { typeof(string) });
            if (ctor == null) return;
            _isGuidRegistered = method;
            _guidStringCtor = ctor;
        }

        private static int PatchPlacements(
            HarmonyLib.Harmony harmony,
            string typeName,
            string rpcPrefix,
            string fallbackName,
            int parameterCount,
            string hookName)
        {
            var type = GameBridge.GetGameType(typeName);
            if (type == null) return 0;
            var methods = GuestPlacementQueue.FindClientInitializers(type, rpcPrefix, fallbackName, parameterCount);
            var prefix = new HarmonyMethod(typeof(GuestPlacementSync), hookName) { priority = Priority.First };
            int count = 0;
            foreach (var method in methods)
            {
                try
                {
                    harmony.Patch(method, prefix: prefix);
                    count++;
                }
                catch (Exception error)
                {
                    Logger.Warning($"Could not guard {type.Name}.{method.Name}: {error.GetBaseException().Message}");
                }
            }
            return count;
        }

        private static bool BeforeGridPlacement(object __instance, MethodBase __originalMethod, object?[] __args) =>
            GuardPlacement(__instance, __originalMethod, __args, parentGuidIndex: 2);

        private static bool BeforeSurfacePlacement(object __instance, MethodBase __originalMethod, object?[] __args) =>
            GuardPlacement(__instance, __originalMethod, __args, parentGuidIndex: 3);

        private static bool GuardPlacement(object instance, MethodBase original, object?[] args, int parentGuidIndex)
        {
            if (Queue.IsReplaying || !VisibilityClient.IsRemote()) return true;
            if (args.Length <= parentGuidIndex || args[parentGuidIndex] is not string parentGuid ||
                string.IsNullOrEmpty(parentGuid) || !Guid.TryParse(parentGuid, out _))
                return true;

            if (IsGuidRegistered(parentGuid)) return true;

            // Prepare the Sublevel Bunker floors/surfaces immediately if the donor property
            // has already spawned on this client.
            BunkerProperty.TryPrepare();
            if (IsGuidRegistered(parentGuid)) return true;

            var snapshot = (object?[])args.Clone();
            if (Queue.Enqueue(instance, parentGuid, () => original.Invoke(instance, snapshot)))
                return false;

            return true;
        }

        private static bool IsGuidRegistered(string guidText)
        {
            if (_isGuidRegistered == null || _guidStringCtor == null) return true;
            try
            {
                object nativeGuid = _guidStringCtor.Invoke(new object[] { guidText });
                return _isGuidRegistered.Invoke(null, new[] { nativeGuid }) is true;
            }
            catch
            {
                return true;
            }
        }

        private static bool IsAlive(object target) =>
            target is UnityEngine.Object unityObject ? unityObject != null : target != null;

        internal static void Flush(bool final = false)
        {
            if (Queue.Count == 0 || Queue.IsReplaying) return;
            if (!VisibilityClient.IsRemote())
            {
                Clear();
                return;
            }

            var (replayed, remaining, dropped) = Queue.DrainReady(
                IsGuidRegistered,
                IsAlive,
                (guid, error) => Logger.Warning(
                    $"Deferred bunker placement for surface/grid {guid} failed: {error.GetBaseException().Message}"));

            _replayedTotal += replayed;
            if (_replayedTotal > 0 && remaining == 0 && !_loggedReplay)
            {
                _loggedReplay = true;
                Logger.Msg($"Replayed {_replayedTotal} deferred guest bunker placement(s) once floors were ready.");
            }
            else if (final && (remaining > 0 || dropped > 0))
            {
                Logger.Warning(
                    $"Guest bunker placement sync replayed {_replayedTotal} item(s), {remaining} still waiting, {dropped} dropped.");
            }
        }

        internal static void Clear()
        {
            Queue.Clear();
            _replayedTotal = 0;
            _loggedReplay = false;
        }
    }
}
