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
        private static MethodInfo _set = null!, _sync = null!;
        private static MethodInfo? _change, _duration, _atContainer;
        private static int _session;
        private static float _next;
        private static bool _initialized, _ready, _warned, _reported, _observed;

        public int Order => 56;
        public void OnPreLoad() => OnPreSceneChange();
        public void OnLoadComplete() => _ready = _initialized;

        public void OnPreSceneChange()
        {
            _session++;
            Sprays.Clear();
            Spraying.Clear();
            Recent.Clear();
            Finished.Clear();
            _next = 0;
            _ready = _warned = _reported = _observed = false;
        }

        public void Initialize()
        {
            try
            {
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

            // The host observer also works when the game skips this callback
            // or IL2CPP cannot patch the inherited method.
            try
            {
                var item = RequiredType("ScheduleOne.ItemFramework.ItemInstance");
                var success = AccessTools.Method(_water, "OnActionSuccess", new[] { item })
                    ?? throw new MissingMethodException(_water.FullName, "OnActionSuccess");
                new HarmonyLib.Harmony("schedule2.mushroom-misting").Patch(success,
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
            internal bool Active, Done;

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

        internal static void Tick()
        {
            if (!_ready) return;
            float now = Time.time;
            if (now < _next) return;
            _next = now + MistingProgress.Interval;
            try
            {
                Spraying.Clear();
                if (!GameBridge.IsHost) { Sprays.Clear(); return; }
                foreach (var spray in Sprays.Values) spray.Active = false;
                foreach (var employee in DispatchNative.Employees())
                {
                    if (GameBridge.GetMember(employee, "EmployeeType") is Enum role && Excluded(role)) continue;
                    if (GameBridge.GetMember(employee, "Behaviour") is not { } control ||
                        GameBridge.GetMember(control, "activeBehaviour") is not { } action ||
                        DispatchNative.Cast(action, _water) is not Component water || water == null ||
                        GameBridge.GetMember(water, "_currentState")?.ToString() != "PerformingAction") continue;
                    var bed = Target(water);
                    if (bed == null || _atContainer?.Invoke(water, null) is false) continue;
                    int id = water.GetInstanceID();
                    string? staffId = GameBridge.GetMember(employee, "ID") as string;
                    var normalized = GameBridge.GetMember(bed, "NormalizedMoistureAmount") as float?;
                    if (staffId != null && normalized is float moisture && moisture is >= 0 and <= 1)
                        Spraying[staffId] = Mathf.RoundToInt(moisture * 100);
                    if (Sprays.TryGetValue(id, out var spray) && spray.Bed == bed && spray.Done)
                    {
                        // A completed or cancelled job can stay in PerformingAction.
                        // Keep its live display without repeatedly inspecting the colony.
                        spray.Active = true;
                        continue;
                    }
                    var reading = Read(bed, normalized);
                    if (spray == null || spray.Bed != bed)
                    {
                        Sprays.Remove(id);
                        if (!reading.NeedsMisting) continue;
                        float duration = _duration?.Invoke(water, null) is float seconds ? seconds : 10f;
                        float speed = GameBridge.GetMember(employee, "CurrentWorkSpeed") is float value ? value : 1f;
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
                    if (!spray.Done && !spray.Progress.Observe(reading, now)) spray.Done = true;
                }
                Finished.Clear();
                foreach (var pair in Sprays)
                {
                    var spray = pair.Value;
                    if (!spray.Active)
                    {
                        Finished.Add(pair.Key);
                        if (!string.IsNullOrEmpty(spray.Worker))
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
            // Give the native write and the deferred recovery time to settle.
            // This is a display reading only. It can never trigger watering.
            yield return null;
            yield return null;
            yield return null;
            try
            {
                if (!_ready || session != _session || !GameBridge.IsHost || spray.Bed == null ||
                    spray.Worker == null || Spraying.ContainsKey(spray.Worker)) yield break;
                var after = Read(spray.Bed);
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
                if (__runOriginal && __state?.StillDry() == true)
                    MelonCoroutines.Start(Confirm(__state));
            }
            catch (Exception error) { Warn(error); }
        }

        private static IEnumerator Confirm(Mist mist)
        {
            // Give native updates and the other observation path time to finish.
            yield return null;
            yield return null;
            try
            {
                if (!mist.StillDry()) yield break;
                var current = Read(mist.Bed);
                float target = current.BotanistAmount(UnityEngine.Random.value);
                _change?.Invoke(mist.Bed, new object[] { target - current.Amount });
                if (current.StillDryWithoutGain(Read(mist.Bed)))
                    _set.Invoke(mist.Bed, new object[] { target });
                if (!current.WasWatered(Read(mist.Bed)))
                {
                    Warn(new InvalidOperationException("The mushroom bed did not register the moisture change."));
                    yield break;
                }
                _sync.Invoke(mist.Bed, null);
                if (!_reported)
                {
                    _reported = true;
                    Logger.Msg("Recovered and synced a botanist misting that left a mushroom bed dry.");
                }
            }
            catch (Exception error) { Warn(error); }
        }

        private static void Warn(Exception error)
        {
            if (_warned) return;
            _warned = true;
            Logger.Warning($"Botanist misting recovery. {error.GetBaseException().Message}");
        }
    }
}
