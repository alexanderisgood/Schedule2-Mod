using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using S1API.Logging;
using Schedule2.Core.Growing;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Growing
{
    public sealed class MushroomMisting : ISchedule2Module
    {
        private static readonly Log Logger = new("Schedule2.Misting");
        private static readonly Dictionary<int, Spray> Sprays = new();
        private static readonly List<int> Finished = new();
        private static readonly Dictionary<string, int> Spraying = new();
        private static readonly Dictionary<string, (float Until, string Text)> Recent = new();
        private static readonly Dictionary<Enum, bool> ExcludedRoles = new();
        internal static string? Activity(string id)
        {
            if (Spraying.TryGetValue(id, out int percent)) return $"Misting mushroom bed · {percent}% moisture";
            return Recent.TryGetValue(id, out var last) && Time.time < last.Until ? last.Text : null;
        }
        private static Type _water = null!, _bed = null!;
        private static Type? _botanist;
        private static readonly Dictionary<int, Component> Started = new();
        private static MethodInfo _set = null!, _sync = null!;
        private static MethodInfo? _change, _duration, _atContainer;
        private static int _session;
        private static float _next;
        private static bool _initialized, _ready, _warned, _reported, _observed, _dryExit;

        public int Order => 56;
        public void OnPreLoad() => OnPreSceneChange();
        public void OnLoadComplete() => _ready = _initialized;

        public void OnPreSceneChange()
        {
            _session++;
            Sprays.Clear();
            Started.Clear();
            Spraying.Clear();
            Recent.Clear();
            Finished.Clear();
            _next = 0;
            _ready = _warned = _reported = _observed = _dryExit = false;
        }

        public void Initialize()
        {
            try
            {
                _botanist = GameBridge.GetGameType("ScheduleOne.Employees.Botanist");
                _water = RequiredType("ScheduleOne.NPCs.Behaviour.WaterPotBehaviour");
                _bed = RequiredType("ScheduleOne.ObjectScripts.MushroomBed");
                _set = AccessTools.Method(_bed, "SetMoistureAmount", new[] { typeof(float) })
                    ?? throw new MissingMethodException(_bed.FullName, "SetMoistureAmount");
                _sync = AccessTools.Method(_bed, "SyncMoistureData", Type.EmptyTypes)
                    ?? throw new MissingMethodException(_bed.FullName, "SyncMoistureData");
                _change = AccessTools.Method(_bed, "ChangeMoistureAmount", new[] { typeof(float) });
                _duration = AccessTools.Method(_water, "GetActionDuration", Type.EmptyTypes);
                _atContainer = AccessTools.Method(_water, "IsAtGrowContainer", Type.EmptyTypes);
                _initialized = true;
            }
            catch (Exception error) { Warn(error); return; }

            var hooks = new HarmonyLib.Harmony("schedule2.mushroom-misting");
            // The animation belongs to GrowContainerBehaviour. Its inherited
            // success callback and the employee's public activity can both be
            // absent on a failed mist, so watch the actual action as well.
            try
            {
                var grow = RequiredType("ScheduleOne.NPCs.Behaviour.GrowContainerBehaviour");
                var start = AccessTools.DeclaredMethod(grow, "OnStartPerformAction", Type.EmptyTypes);
                var stop = AccessTools.DeclaredMethod(grow, "OnStopPerformAction", Type.EmptyTypes);
                if (start != null && stop != null)
                {
                    hooks.Patch(stop, prefix: new HarmonyMethod(typeof(MushroomMisting), nameof(StopSpray)));
                    hooks.Patch(start, prefix: new HarmonyMethod(typeof(MushroomMisting), nameof(StartSpray)));
                }
                if (AccessTools.DeclaredMethod(grow, "OnActiveTick", Type.EmptyTypes) is { } tick)
                    hooks.Patch(tick, postfix: new HarmonyMethod(typeof(MushroomMisting), nameof(ActiveSpray)));
            }
            catch (Exception error) { Logger.Warning($"Misting animation hooks: {error.GetBaseException().Message}"); }

            // The host observer also works when the game skips this callback
            // or IL2CPP cannot patch the inherited method.
            try
            {
                var item = RequiredType("ScheduleOne.ItemFramework.ItemInstance");
                var success = AccessTools.DeclaredMethod(_water, "OnActionSuccess", new[] { item })
                    ?? throw new MissingMethodException(_water.FullName, "OnActionSuccess");
                hooks.Patch(success,
                    prefix: new HarmonyMethod(typeof(MushroomMisting), nameof(Before)),
                    postfix: new HarmonyMethod(typeof(MushroomMisting), nameof(After)) { priority = Priority.Last });
            }
            catch (Exception error)
            {
                Logger.Warning($"Using active misting observation only. {error.GetBaseException().Message}");
            }
        }

        private static Type RequiredType(string name) => GameBridge.GetGameType(name) ?? throw new TypeLoadException(name);

        private sealed class Spray
        {
            internal readonly Component Bed;
            internal readonly MistingProgress Progress;
            internal readonly string? Worker;
            internal readonly MushroomBedReading Start;
            internal bool Active, Done, Watered;

            internal Spray(Component bed, MistingProgress progress, string? worker) =>
                (Bed, Progress, Worker, Start) = (bed, progress, worker, progress.Reading);
        }

        private static Component? Target(object water) =>
            GameBridge.GetMember(water, "_growContainer") is { } container
                ? DispatchNative.Cast(container, _bed) as Component : null;

        private static bool Excluded(Enum role)
        {
            // Read the current role each sample but only format each enum value once.
            if (!ExcludedRoles.TryGetValue(role, out bool excluded))
                ExcludedRoles[role] = excluded = role.ToString() is "Packager" or "Handler" or "Chemist" or "Cleaner";
            return excluded;
        }

        private static void StartSpray(object __instance)
        {
            try
            {
                if (!_ready || !GameBridge.IsHost || DispatchNative.Cast(__instance, _water) is not Component water ||
                    water == null || Target(water) is not { } bed || bed == null) return;
                int id = water.GetInstanceID();
                // Duplicate RPC/animation notifications for the same spray must
                // not continually restart its clock. A real stop clears Started.
                if (!Started.ContainsKey(id) || !Sprays.TryGetValue(id, out var running) || running.Bed != bed)
                    Sprays.Remove(id);
                Started[id] = water;
                var worker = GameBridge.GetMember(water, "_botanist");
                if (InReach(water, bed, worker)) Observe(water, bed, worker, Time.time);
            }
            catch (Exception error) { Warn(error); }
        }

        // A co-op animation can already be running when the worker roster
        // becomes available. Track the concrete action directly in that case.
        private static void ActiveSpray(object __instance)
        {
            try
            {
                if (!_ready || !GameBridge.IsHost || __instance is not Component action || action == null ||
                    Started.ContainsKey(action.GetInstanceID()) || DispatchNative.Cast(action, _water) is not Component water ||
                    water == null || !Performing(water) || Target(water) is not { } bed || bed == null) return;
                Started[action.GetInstanceID()] = water;
                Sample(water, GameBridge.GetMember(water, "_botanist"), Time.time);
            }
            catch (Exception error) { Warn(error); }
        }

        private static void StopSpray(object __instance)
        {
            if (Started.Count == 0 || __instance is not Component action || action == null) return;
            int id = action.GetInstanceID();
            if (!Started.TryGetValue(id, out var water) || !Started.Remove(id) ||
                !Sprays.TryGetValue(id, out var spray) || spray.Done) return;
            spray.Done = true;
            try
            {
                // Record the actual end, before the game clears the target.
                // A short cancelled spray must not age into a completed job.
                if (spray.Progress.Due(Time.time, false) && Target(water) == spray.Bed &&
                    spray.Bed != null && spray.Progress.Reading.StillDryWithoutGain(Read(spray.Bed)))
                    MelonCoroutines.Start(Confirm(new Mist(spray.Bed, spray.Progress.Reading)));
            }
            catch (Exception error) { Warn(error); }
        }

        private static bool Performing(Component water)
        {
            if (GameBridge.GetMember(water, "Active") is false) return false;
            var state = GameBridge.GetMember(water, "_currentState");
            return state is Enum value ? Convert.ToInt32(value) == 3 :
                state is 3 or "PerformingAction" || state == null && GameBridge.GetMember(water, "_performActionRoutine") != null;
        }

        private static bool InReach(Component water, Component bed, object? employee)
        {
            // A navmesh arrival check can turn false while the botanist is
            // already spraying. Accept the animation only within reach.
            if (employee is Component worker && worker != null)
                return (worker.transform.position - bed.transform.position).sqrMagnitude <= 9f;
            return _atContainer?.Invoke(water, null) is true;
        }

        private static void Sample(Component water, object? employee, float now)
        {
            if (water == null || !Performing(water) || Target(water) is not { } bed || bed == null ||
                !InReach(water, bed, employee)) return;
            if (Sprays.TryGetValue(water.GetInstanceID(), out var prior) && prior.Bed != bed)
            {
                prior.Active = prior.Done = true;
                return;
            }
            Observe(water, bed, employee, now);
        }

        private static void Observe(Component water, Component bed, object? employee, float now)
        {
            int id = water.GetInstanceID();
            if (Sprays.TryGetValue(id, out var spray) && spray.Active && spray.Bed == bed) return;
            string? staffId = employee == null ? null : GameBridge.GetMember(employee, "ID") as string;
            var normalized = GameBridge.GetMember(bed, "NormalizedMoistureAmount") as float?;
            if (staffId != null && normalized is float moisture && moisture is >= 0 and <= 1)
                Spraying[staffId] = Mathf.RoundToInt(moisture * 100);
            if (spray != null && spray.Bed == bed && spray.Done)
            {
                spray.Active = true;
                return;
            }
            var reading = Read(bed, normalized);
            if (spray == null || spray.Bed != bed || spray.Progress.Expired(now))
            {
                Sprays.Remove(id);
                if (!reading.NeedsMisting) return;
                float duration = _duration?.Invoke(water, null) is float seconds ? seconds : 10f;
                float speed = employee != null && GameBridge.GetMember(employee, "CurrentWorkSpeed") is float value ? value : 1f;
                spray = new Spray(bed, new MistingProgress(reading, now, duration, speed), staffId);
                if (staffId != null) Recent.Remove(staffId);
                Sprays.Add(id, spray);
                if (!_observed)
                {
                    _observed = true;
                    Logger.Msg($"Observed botanist spraying a dry mushroom bed ({duration:0.##}s at {speed:0.##}x).");
                }
            }
            spray.Active = true;
            if (!spray.Progress.Observe(reading, now)) { spray.Done = true; return; }
            // A native success event or a final polling sample can both be
            // missed when the work routine exits between ticks. Commit while
            // the same worker is still visibly misting this unchanged dry bed.
            if (spray.Progress.Sustained(now))
            {
                spray.Watered = ApplyMoisture(new Mist(bed, reading));
                spray.Done = spray.Watered;
            }
        }

        private static void SampleWorker(object employee, float now)
        {
            if (GameBridge.GetMember(employee, "EmployeeType") is Enum role && Excluded(role)) return;
            // Employee and activeBehaviour can be base-class wrappers in IL2CPP.
            // Read the concrete botanist's dedicated misting behaviour first.
            if (DispatchNative.Cast(employee, _botanist) is { } botanist &&
                GameBridge.GetMember(botanist, "_mistMushroomBedBehaviour") is Component mist &&
                mist != null && Performing(mist))
            {
                Sample(mist, botanist, now);
                return;
            }
            if (GameBridge.GetMember(employee, "Behaviour") is { } control &&
                GameBridge.GetMember(control, "activeBehaviour") is { } action &&
                DispatchNative.Cast(action, _water) is Component water)
                Sample(water, employee, now);
        }

        internal static void Tick()
        {
            if (!_ready) return;
            float now = Time.time;
            if (now < _next) return;
            _next = now + MistingProgress.Interval;
            try
            {
                Spraying.Clear();
                if (!GameBridge.IsHost) { Sprays.Clear(); Started.Clear(); return; }
                foreach (var spray in Sprays.Values) spray.Active = false;
                Finished.Clear();
                foreach (var pair in Started)
                {
                    try
                    {
                        var water = pair.Value;
                        if (water == null || GameBridge.GetMember(water, "Active") is false)
                            Finished.Add(pair.Key);
                        else Sample(water, GameBridge.GetMember(water, "_botanist"), now);
                    }
                    catch (Exception error) { Finished.Add(pair.Key); Warn(error); }
                }
                foreach (int id in Finished) Started.Remove(id);
                try
                {
                    foreach (var employee in DispatchNative.Employees())
                    {
                        try { SampleWorker(employee, now); }
                        catch (Exception error) { Warn(error); }
                    }
                }
                catch (Exception error) { Warn(error); }
                Finished.Clear();
                foreach (var pair in Sprays)
                {
                    var spray = pair.Value;
                    if (!spray.Active)
                    {
                        Finished.Add(pair.Key);
                        if (!_dryExit || spray.Watered || !string.IsNullOrEmpty(spray.Worker))
                            MelonCoroutines.Start(ReportChange(spray, _session));
                    }
                    if (spray.Done || !spray.Progress.Due(now, spray.Active)) continue;
                    spray.Done = true;
                    MelonCoroutines.Start(Confirm(new Mist(spray.Bed, spray.Progress.Reading)));
                }
                foreach (int id in Finished) Sprays.Remove(id);
            }
            catch (Exception error) { Sprays.Clear(); Warn(error); }
        }

        private static IEnumerator ReportChange(Spray spray, int session)
        {
            // A late native snapshot can restore the old value when the NPC
            // releases the bed. Recheck only a fill that we actually performed.
            for (int frame = 0; frame < 5; frame++) yield return null;
            try
            {
                if (!_ready || session != _session || !GameBridge.IsHost || spray.Bed == null) yield break;
                if (spray.Watered) ApplyMoisture(new Mist(spray.Bed, spray.Progress.Reading));
                var after = Read(spray.Bed);
                if (!_dryExit && spray.Start.StillDryWithoutGain(after))
                {
                    _dryExit = true;
                    Logger.Msg($"Botanist stopped after {spray.Progress.ObservedSeconds:0.0}s of observed spray. " +
                        $"Mushroom bed stayed at {after.Percent}% moisture.");
                }
                if (spray.Worker == null || Spraying.ContainsKey(spray.Worker)) yield break;
                if (spray.Start.WasWatered(after) && after.Percent > spray.Start.Percent)
                    Recent[spray.Worker] = (Time.time + 30f, $"Mushroom bed · {spray.Start.Percent}% → {after.Percent}% moisture");
            }
            catch (Exception error) { Warn(error); }
        }

        private sealed class Mist
        {
            internal readonly Component Bed;
            internal readonly MushroomBedReading Before;
            internal readonly int Session = _session;

            internal Mist(Component bed, MushroomBedReading before) => (Bed, Before) = (bed, before);

            internal bool StillDry() => _ready && Session == _session && GameBridge.IsHost &&
                Bed != null && Before.StillDryWithoutGain(Read(Bed));
        }

        private static MushroomBedReading Read(Component bed) =>
            Read(bed, GameBridge.GetMember(bed, "NormalizedMoistureAmount") as float?);

        private static MushroomBedReading Read(Component bed, float? normalized)
        {
            var player = GameBridge.GetMember(bed, "PlayerUserObject");
            if (player != null && (player is not UnityEngine.Object user || user != null)) return default;
            if (normalized is not float moisture || GameBridge.GetMember(bed, "MoistureCapacity") is not float capacity)
                return default;
            if (GameBridge.GetMember(bed, "CurrentColony") is Component colony && colony != null)
            {
                return GameBridge.GetMember(colony, "IsFullyGrown") is false
                    ? new MushroomBedReading(bed.GetInstanceID(), colony.GetInstanceID(), moisture, capacity)
                    : default;
            }
            // Botanists can also mist soil before inoculation. Never carry
            // that job over to a new colony or an emptied bed.
            if (GameBridge.GetMember(bed, "CurrentSoil") is UnityEngine.Object soil && soil != null &&
                GameBridge.GetMember(bed, "NormalizedSoilAmount") is float amount && amount > 0)
                return new MushroomBedReading(bed.GetInstanceID(), soil.GetInstanceID(), moisture, capacity);
            return default;
        }

        private static void Before(object __instance, out Mist? __state)
        {
            __state = null;
            try
            {
                if (!_ready || !GameBridge.IsHost || DispatchNative.Cast(__instance, _water) is not Component water ||
                    water == null || Target(water) is not { } bed || bed == null) return;
                var before = Read(bed);
                if (before.NeedsMisting) __state = new Mist(bed, before);
            }
            catch (Exception error) { Warn(error); }
        }

        private static void After(Mist? __state, bool __runOriginal)
        {
            try
            {
                if (!__runOriginal || __state == null || !_ready || __state.Session != _session ||
                    !GameBridge.IsHost || __state.Bed == null) return;
                // A native success can add a small absolute amount to a large
                // bed and leave it below the watering threshold. Only count a
                // change inside that exact call, never a later player top-up.
                var after = Read(__state.Bed);
                if (after.NeedsMisting && __state.Before.WasWatered(after))
                    __state = new Mist(__state.Bed, after);
                MelonCoroutines.Start(Confirm(__state));
            }
            catch (Exception error) { Warn(error); }
        }

        private static bool ApplyMoisture(Mist mist)
        {
            try
            {
                if (!mist.StillDry()) return false;
                var current = Read(mist.Bed);
                float target = current.BotanistAmount(UnityEngine.Random.value);
                try { _change?.Invoke(mist.Bed, new object[] { target - current.Amount }); }
                catch (Exception error) { Warn(error); }
                if (current.StillDryWithoutGain(Read(mist.Bed)))
                {
                    try { _set.Invoke(mist.Bed, new object[] { target }); }
                    catch (Exception error) { Warn(error); }
                }
                // Some builds route both methods through MushroomBed's same
                // override. Only repair the existing backing amount if it
                // agrees with the normalized reading and both writes failed.
                if (current.StillDryWithoutGain(Read(mist.Bed)) &&
                    GameBridge.GetMember(mist.Bed, "_currentMoistureAmount") is float actual &&
                    Math.Abs(actual - current.Amount) < .0001f)
                {
                    DispatchNative.SetMember(mist.Bed, "_currentMoistureAmount", target);
                }
                if (!current.WasWatered(Read(mist.Bed)))
                {
                    Warn(new InvalidOperationException("The mushroom bed did not register the moisture change."));
                    return false;
                }
                _sync.Invoke(mist.Bed, null);
                if (!_reported)
                {
                    _reported = true;
                    Logger.Msg($"Botanist misted mushroom bed · {current.Percent}% → {Read(mist.Bed).Percent}% moisture, synced by host.");
                }
                return true;
            }
            catch (Exception error) { Warn(error); return false; }
        }

        private static IEnumerator Confirm(Mist mist)
        {
            // Let the native animation and any overlapping success callback
            // settle. Recheck once in case a stale network write undid the fill.
            yield return null;
            yield return null;
            if (!ApplyMoisture(mist)) yield break;
            yield return null;
            yield return null;
            ApplyMoisture(mist);
        }

        private static void Warn(Exception error)
        {
            if (_warned) return;
            _warned = true;
            Logger.Warning($"Botanist misting recovery. {error.GetBaseException().Message}");
        }
    }
}
