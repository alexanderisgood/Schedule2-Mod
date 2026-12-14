using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class MixingStations
    {
        // Handler selection happens before anybody opens the UI. Keep each
        // actual packaging animation separate from the local player's stroke.
        private static bool _handlerReady;
        private static readonly Dictionary<string, HandlerStroke> HandlerStrokes = new();
        private static float _nextPressCheck;
        private static bool _pressReported, _finishReported;

        private sealed class HandlerStroke
        {
            internal readonly object Action, Press, Preview;
            internal readonly BrickLoad Load;
            internal readonly string Inputs;
            internal readonly float Started, Duration;
            internal float RetryAt;
            internal bool Running, Finished, Committed;
            internal bool Intact => Matches(Load.Slots[0], Load.Plan.Packet, Load.Plan.First) &&
                Matches(Load.Slots[1], Load.Plan.Packet, Load.Plan.Second) && Quantity(Load.Output) == 0;

            internal HandlerStroke(object action, object press, object preview, BrickLoad load)
            {
                (Action, Press, Preview, Load) = (action, press, preview, load);
                Inputs = load.Plan.Fingerprint;
                Started = Time.time;
                var npc = GameBridge.GetMember(action, "Npc");
                var worker = DispatchNative.Cast(npc, GameBridge.GetGameType("ScheduleOne.Employees.Packager")) ?? npc;
                float Speed(string name) => worker != null && GameBridge.GetMember(worker, name) is float speed &&
                    speed > 0 && float.IsFinite(speed) ? speed : 1f;
                // BrickPressBehaviour.BASE_PACKAGING_TIME. The real callback can finish sooner.
                Duration = 15f / Math.Clamp(Speed("CurrentWorkSpeed") * Speed("PackagingSpeedMultiplier"), .1f, 5f);
            }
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
                if (AccessTools.DeclaredMethod(action, "OnActiveTick", Type.EmptyTypes) is { } tick)
                    harmony.Patch(tick, postfix: new HarmonyMethod(typeof(MixingStations), nameof(ObserveHandler)));
                if (AccessTools.DeclaredMethod(action, "StopPackaging", Type.EmptyTypes) is { } stop)
                    harmony.Patch(stop, prefix: new HarmonyMethod(typeof(MixingStations), nameof(StopHandler)));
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
            if (!_brickReady || !_handlerReady || _transferring || __0 == null || !GameBridge.IsHost)
                return;
            try
            {
                if (__result && HandlerStrokes.Count == 0) return;
                if (ReadBrick(__0, out _) is not { } load) return;
                if (HandlerCooling(__0, load)) { __result = false; return; }
                if (__result ||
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
            network = GameBridge.GetMember(worker, "NetworkObject");
            if (InUse(press, "NPCUserObject") && (network == null ||
                !SameSlot(network, GameBridge.GetMember(press, "NPCUserObject")!))) return false;
            if (!selecting && (GameBridge.GetMember(action, "Active") is false ||
                GameBridge.GetMember(action, "Press") is not { } current || !SameSlot(current, press) ||
                !AtPress(action, worker, press))) return false;
            var config = GameBridge.GetMember(press, "stationConfiguration");
            var selected = config != null && GameBridge.GetMember(config, "AssignedPackager") is { } field
                ? GameBridge.GetMember(field, "SelectedNPC") : null;
            if (selected != null && !SameSlot(worker, selected)) return false;
            // Prefer the live clipboard. Its typed cache may be a tick behind.
            var packager = DispatchNative.Cast(worker, GameBridge.GetGameType("ScheduleOne.Employees.Packager"));
            if (packager != null && GameBridge.GetMember(packager, "Fired") is true) return false;
            if (packager != null && GameBridge.GetMember(packager, "configuration") is { } assignments)
            {
                var list = GameBridge.GetMember(assignments, "Stations") is { } stations
                    ? GameBridge.GetMember(stations, "SelectedObjects") : null;
                list ??= GameBridge.GetMember(assignments, "AssignedBrickPresses");
                if (list != null) return DispatchNative.Items(list).Any(item => SameSlot(item, press));
            }
            return selected != null;
        }

        private static bool AtPress(object action, object worker, object press) =>
            DispatchNative.Method(action, "IsAtStation", 0)?.Invoke(action, null) is true ||
            InUse(press, "NPCUserObject") && worker is Component npc && npc != null &&
            GameBridge.GetMember(press, "StandPoint") is Transform point && point != null &&
            (npc.transform.position - point.position).sqrMagnitude <= 1.5f * 1.5f;

        private static bool HandlerCooling(object press, BrickLoad load) =>
            HandlerStrokes.Count > 0 && StationId(press) is { } key &&
            HandlerStrokes.TryGetValue(key, out var stroke) && stroke.RetryAt > Time.time &&
            stroke.Inputs == load.Plan.Fingerprint;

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
                    StationId(press) is not { } key) return;
                if (HandlerStrokes.TryGetValue(key, out var prior) && !prior.Finished &&
                    SameSlot(prior.Action, __instance) && SameSlot(prior.Press, press)) return;
                if (!HandlerAssigned(__instance, press, out var network) ||
                    ReadBrick(press, out _, network) is not { } load || HandlerCooling(press, load)) return;
                if (BrickVisual(press, load) is not { } preview) return;
                HandlerStrokes[key] = new HandlerStroke(__instance, press, preview, load);
                BrickVisuals.Remove(key);
                if (_brickStroke?.Key == key) _brickStroke = null;
                if (!_pressReported)
                {
                    _pressReported = true;
                    Logger.Msg($"Handler started a brick of {load.Plan.Capacity} units of {load.Batch.Name}.");
                }
            }
            catch (Exception e) { Logger.Warning($"Starting a Handler brick: {e.GetBaseException().Message}"); }
        }

        // The IL2CPP routine may run locally without going through the RPC
        // wrapper. Only attach to an actual job, never to a readiness query.
        private static void ObserveHandler(object __instance)
        {
            if (!_handlerReady || !_brickReady || !GameBridge.IsHost ||
                GameBridge.GetMember(__instance, "PackagingInProgress") is not true) return;
            BeginHandlerPress(__instance);
        }

        private static void StopHandler(object __instance)
        {
            if (HandlerStrokes.Count == 0 || !GameBridge.IsHost ||
                GameBridge.GetMember(__instance, "Press") is not { } press ||
                StationId(press) is not { } key || !HandlerStrokes.TryGetValue(key, out var stroke) ||
                stroke.Finished || !SameSlot(stroke.Action, __instance)) return;
            if (stroke.Running && Time.time - stroke.Started >= stroke.Duration)
                FinishHandler(stroke, "end of animation");
            else stroke.Finished = true;
        }

        // Do not depend on the game's temporary product surviving the native
        // coroutine by reference. A complete, uninterrupted packaging cycle
        // also authorizes one commit of the exact load seen at its start.
        internal static void TickHandlerPresses()
        {
            if (HandlerStrokes.Count == 0 || _transferring || Time.time < _nextPressCheck || !GameBridge.IsHost) return;
            float now = Time.time;
            _nextPressCheck = now + .2f;
            foreach (var stroke in HandlerStrokes.Values)
            {
                if (stroke.Finished) continue;
                try
                {
                    if (!HandlerAssigned(stroke.Action, stroke.Press, out _) || !stroke.Intact)
                    { stroke.Finished = true; continue; }
                    bool running = GameBridge.GetMember(stroke.Action, "PackagingInProgress") is true;
                    float elapsed = now - stroke.Started;
                    if (stroke.Running && elapsed >= stroke.Duration) FinishHandler(stroke, "full packaging cycle");
                    else if (running) stroke.Running = true;
                    else if (stroke.Running || elapsed > 1f) stroke.Finished = true;
                }
                catch (Exception e)
                {
                    stroke.Finished = true;
                    Logger.Warning($"Observing the Handler press: {e.GetBaseException().Message}");
                }
            }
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
            bool exact = SameSlot(stroke.Preview, product);
            if (!SameSlot(stroke.Press, press)) return exact;
            if (!exact)
            {
                // Never allow a late copy to run vanilla completion against
                // empty slots once the host has already delivered this brick.
                if (GameBridge.GetMember(product, "ID") as string != stroke.Load.Batch.Composition.Primary)
                    return false;
                if (stroke.Finished)
                    return stroke.Committed && (Quantity(stroke.Load.Output) > 0 ||
                        Quantity(stroke.Load.Slots[0]) + Quantity(stroke.Load.Slots[1]) == 0);
                // A product ID alone is not a job token. Require a full cycle
                // at this station before accepting a copied visual.
                if (!stroke.Running || Time.time - stroke.Started < stroke.Duration) return false;
            }
            if (stroke.Finished) return true;
            FinishHandler(stroke, "native completion");
            return true;
        }

        private static void FinishHandler(HandlerStroke stroke, string source)
        {
            if (stroke.Finished) return;
            stroke.Finished = true;
            try
            {
                if (_transferring || !GameBridge.IsHost || !HandlerAssigned(stroke.Action, stroke.Press, out var network) ||
                    !stroke.Intact) return;
                if (SealBrick(stroke.Press, stroke.Inputs, network) is { Length: > 0 } reason)
                {
                    stroke.RetryAt = Time.time + 30f;
                    Logger.Warning($"Handler left the brick in the press. {reason}");
                }
                else
                {
                    stroke.Committed = true;
                    if (!_finishReported)
                    {
                        _finishReported = true;
                        Logger.Msg($"Handler delivered one brick to the output ({source}).");
                    }
                }
            }
            catch (Exception e)
            {
                stroke.RetryAt = Time.time + 30f;
                Logger.Warning($"Finishing a Handler brick: {e.GetBaseException().Message}");
            }
        }
    }
}
