using System;
using System.Collections;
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
        private static Type _mist = null!, _bed = null!;
        private static MethodInfo _set = null!, _sync = null!;
        private static int _session;
        private static bool _ready, _warned, _reported;

        public int Order => 56;
        public void OnPreLoad() => OnPreSceneChange();
        public void OnLoadComplete() => _ready = GameBridge.IsHost;

        public void OnPreSceneChange()
        {
            _session++;
            _ready = _warned = _reported = false;
        }

        public void Initialize()
        {
            try
            {
                _mist = RequiredType("ScheduleOne.NPCs.Behaviour.MistMushroomBedBehaviour");
                _bed = RequiredType("ScheduleOne.ObjectScripts.MushroomBed");
                var item = RequiredType("ScheduleOne.ItemFramework.ItemInstance");
                // MistMushroomBedBehaviour inherits this from WaterPotBehaviour.
                // Observe only success, after the game's own timing and checks.
                var success = AccessTools.Method(_mist, "OnActionSuccess", new[] { item })
                    ?? throw new MissingMethodException(_mist.FullName, "OnActionSuccess");
                _set = AccessTools.Method(_bed, "SetMoistureAmount", new[] { typeof(float) })
                    ?? throw new MissingMethodException(_bed.FullName, "SetMoistureAmount");
                _sync = AccessTools.Method(_bed, "SyncMoistureData", Type.EmptyTypes)
                    ?? throw new MissingMethodException(_bed.FullName, "SyncMoistureData");
                new HarmonyLib.Harmony("schedule2.mushroom-misting").Patch(success,
                    prefix: new HarmonyMethod(typeof(MushroomMisting), nameof(Before)),
                    postfix: new HarmonyMethod(typeof(MushroomMisting), nameof(After)) { priority = Priority.Last });
            }
            catch (Exception error) { Warn(error); }
        }

        private static Type RequiredType(string name) => GameBridge.GetGameType(name) ?? throw new TypeLoadException(name);

        private sealed class Mist
        {
            internal readonly Component Bed;
            internal readonly MushroomBedReading Before;
            internal readonly int Session = _session;

            internal Mist(Component bed, MushroomBedReading before) => (Bed, Before) = (bed, before);

            internal bool Unchanged() => _ready && Session == _session && GameBridge.IsHost &&
                Bed != null && Before.StillDryAndUnchanged(Read(Bed));
        }

        private static MushroomBedReading Read(Component bed)
        {
            if (GameBridge.GetMember(bed, "PlayerUserObject") != null ||
                GameBridge.GetMember(bed, "CurrentColony") is not Component colony || colony == null ||
                GameBridge.GetMember(colony, "IsFullyGrown") is not false ||
                GameBridge.GetMember(bed, "NormalizedMoistureAmount") is not float moisture ||
                GameBridge.GetMember(bed, "MoistureCapacity") is not float capacity) return default;
            return new MushroomBedReading(bed.GetInstanceID(), colony.GetInstanceID(), moisture, capacity);
        }

        private static void Before(object __instance, out Mist? __state)
        {
            __state = null;
            try
            {
                if (!_ready || !GameBridge.IsHost || DispatchNative.Cast(__instance, _mist) is not Component mist ||
                    mist == null || GameBridge.GetMember(mist, "_growContainer") is not { } container ||
                    DispatchNative.Cast(container, _bed) is not Component bed || bed == null) return;
                var before = Read(bed);
                if (before.NeedsMisting) __state = new Mist(bed, before);
            }
            catch (Exception error) { Warn(error); }
        }

        private static void After(Mist? __state, bool __runOriginal)
        {
            try
            {
                if (__runOriginal && __state?.Unchanged() == true)
                    MelonCoroutines.Start(Confirm(__state));
            }
            catch (Exception error) { Warn(error); }
        }

        private static IEnumerator Confirm(Mist mist)
        {
            // Give the native update a full frame, including late updates.
            yield return null;
            yield return null;
            try
            {
                if (!mist.Unchanged()) yield break;
                float amount = mist.Before.BotanistAmount(UnityEngine.Random.value);
                _set.Invoke(mist.Bed, new object[] { amount });
                if (!mist.Before.WasWatered(Read(mist.Bed)))
                {
                    Warn(new InvalidOperationException("The mushroom bed did not register the moisture change."));
                    yield break;
                }
                _sync.Invoke(mist.Bed, null);
                if (!_reported)
                {
                    _reported = true;
                    Logger.Msg("Recovered a completed botanist misting that left mushroom bed moisture unchanged.");
                }
            }
            catch (Exception error) { Warn(error); }
        }

        private static void Warn(Exception error)
        {
            if (_warned) return;
            _warned = true;
            Logger.Warning($"Botanist misting recovery unavailable. {error.GetBaseException().Message}");
        }
    }
}
