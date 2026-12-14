using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Schedule2.Logistics;

namespace Schedule2.Products
{
    internal static partial class MixingStations
    {
        // Handler selection happens before anybody opens the UI. Keep each
        // actual packaging animation separate from the local player's stroke.
        private static bool _handlerReady;
        private static readonly Dictionary<string, HandlerStroke> HandlerStrokes = new();

        private sealed class HandlerStroke
        {
            internal readonly object Action, Preview;
            internal readonly string Inputs;
            internal bool Finished;

            internal HandlerStroke(object action, object preview, string inputs) =>
                (Action, Preview, Inputs) = (action, preview, inputs);
        }

        private static void InstallHandlerPress(HarmonyLib.Harmony harmony)
        {
            try
            {
                var action = GameBridge.GetGameType("ScheduleOne.NPCs.Behaviour.BrickPressBehaviour")
                    ?? throw new TypeLoadException("Missing BrickPressBehaviour.");
                var begin = new HarmonyMethod(typeof(MixingStations), nameof(BeginHandlerPress));
                var cancel = new HarmonyMethod(typeof(MixingStations), nameof(CancelHandlerPress));
                harmony.Patch(Find(action, "BeginPackaging"), prefix: begin);
                foreach (string name in new[] { "Pause", "Disable", "Deactivate" })
                    harmony.Patch(Find(action, name), prefix: cancel);
                _handlerReady = true;
                // Some versions start the server routine before sending the animation RPC.
                if (AccessTools.Method(action, "StartPackaging", Type.EmptyTypes) is { } start)
                    harmony.Patch(start, prefix: begin);
                if (AccessTools.Method(action, "IsStationReady") is { } ready)
                    harmony.Patch(ready, postfix: new HarmonyMethod(typeof(MixingStations), nameof(OfferHandlerPress)));
            }
            catch (Exception e) { Logger.Warning($"Handler Brick Press hooks: {e.GetBaseException().Message}"); }
        }

        private static bool ReservedForOther(object slot, object? operatorObject) =>
            GameBridge.GetMember(slot, "IsLocked") is true &&
            (operatorObject == null || GameBridge.GetMember(slot, "ActiveLock") is not { } active ||
             GameBridge.GetMember(active, "LockOwner") is not { } owner || !SameSlot(owner, operatorObject));

        // The native readiness check can reject an ingredient before consulting
        // HasSufficientProduct. Only extend a negative result for the assigned
        // Handler and a complete, unlocked packet load.
        private static void OfferHandlerPress(object __instance, object __0, ref bool __result)
        {
            if (__result || !_brickReady || !_handlerReady || _transferring || __0 == null || !GameBridge.IsHost)
                return;
            try
            {
                if (ReadBrick(__0, out _, workerProbe: true) is not { } load ||
                    InUse(__0, "NPCUserObject") || StationId(__0) == null ||
                    GameBridge.GetMember(__instance, "PackagingInProgress") is true ||
                    !HandlerAssigned(__instance, __0, out _, selecting: true)) return;
                __result = BrickVisual(__0, load) != null;
            }
            catch (Exception e) { Logger.Warning($"Checking a Handler brick: {e.GetBaseException().Message}"); }
        }

        private static bool HandlerAssigned(object action, object press, out object? network, bool selecting = false)
        {
            network = null;
            if (action is UnityEngine.Object destroyed && destroyed == null ||
                GameBridge.GetMember(action, "Npc") is not { } worker ||
                InUse(press, "PlayerUserObject") || InUse(press, "CurrentPlayerConfigurer") ||
                GameBridge.GetMember(worker, "Fired") is true) return false;
            if (!selecting && (GameBridge.GetMember(action, "Active") is false ||
                GameBridge.GetMember(action, "Press") is not { } current || !SameSlot(current, press) ||
                DispatchNative.Method(action, "IsAtStation", 0)?.Invoke(action, null) is not true)) return false;

            network = GameBridge.GetMember(worker, "NetworkObject");
            if (InUse(press, "NPCUserObject") && (network == null ||
                !SameSlot(network, GameBridge.GetMember(press, "NPCUserObject")!))) return false;
            var config = GameBridge.GetMember(press, "stationConfiguration");
            var selected = config != null && GameBridge.GetMember(config, "AssignedPackager") is { } field
                ? GameBridge.GetMember(field, "SelectedNPC") : null;
            if (selected != null && !SameSlot(worker, selected)) return false;
            // Prefer the live clipboard. Its typed cache may be a tick behind.
            var packager = DispatchNative.Cast(worker, GameBridge.GetGameType("ScheduleOne.Employees.Packager"));
            if (packager != null && GameBridge.GetMember(packager, "configuration") is { } assignments)
            {
                var list = GameBridge.GetMember(assignments, "Stations") is { } stations
                    ? GameBridge.GetMember(stations, "SelectedObjects") : null;
                list ??= GameBridge.GetMember(assignments, "AssignedBrickPresses");
                if (list != null) return DispatchNative.Items(list).Any(item => SameSlot(item, press));
            }
            return selected != null;
        }

        private static object? HandlerPreview(object press, BrickLoad load) =>
            _handlerReady && HandlerStrokes.Count > 0 && GameBridge.IsHost && StationId(press) is { } key &&
            HandlerStrokes.TryGetValue(key, out var stroke) && !stroke.Finished && stroke.Inputs == load.Plan.Fingerprint
                ? stroke.Preview : null;

        private static void BeginHandlerPress(object __instance)
        {
            if (!_brickReady || !_handlerReady || !GameBridge.IsHost || _transferring) return;
            try
            {
                if (GameBridge.GetMember(__instance, "Press") is not { } press ||
                    StationId(press) is not { } key || !HandlerAssigned(__instance, press, out var network) ||
                    ReadBrick(press, out _, network) is not { } load) return;
                if (HandlerStrokes.TryGetValue(key, out var prior) && !prior.Finished &&
                    SameSlot(prior.Action, __instance)) return;
                if (BrickVisual(press, load) is not { } preview) return;
                HandlerStrokes[key] = new HandlerStroke(__instance, preview, load.Plan.Fingerprint);
                BrickVisuals.Remove(key);
                if (_brickStroke?.Key == key) _brickStroke = null;
            }
            catch (Exception e) { Logger.Warning($"Starting a Handler brick: {e.GetBaseException().Message}"); }
        }

        private static void CancelHandlerPress(object __instance)
        {
            if (HandlerStrokes.Count == 0 || GameBridge.GetMember(__instance, "Press") is not { } press ||
                StationId(press) is not { } key || !HandlerStrokes.TryGetValue(key, out var stroke) ||
                !SameSlot(stroke.Action, __instance)) return;
            // Remember the spent visual until the next job. A late callback
            // must never consume ordinary stock put in after cancellation.
            stroke.Finished = true;
        }

        private static bool CompleteHandlerPress(object press, string key, object product)
        {
            if (!_handlerReady || !GameBridge.IsHost || !HandlerStrokes.TryGetValue(key, out var stroke)) return false;
            if (stroke.Finished) return SameSlot(stroke.Preview, product);
            // A stale callback for the same parent drug is not the current
            // animation. The game's sufficient-product query returns our token.
            if (!SameSlot(stroke.Preview, product)) return false;
            stroke.Finished = true;
            try
            {
                if (!_transferring && HandlerAssigned(stroke.Action, press, out var network) &&
                    SealBrick(press, stroke.Inputs, network) is { Length: > 0 } reason)
                    Logger.Warning($"Handler left the brick in the press. {reason}");
            }
            catch (Exception e) { Logger.Warning($"Finishing a Handler brick: {e.GetBaseException().Message}"); }
            return true;
        }
    }
}
