using System;
using System.Linq;
using HarmonyLib;
using S1API.GameTime;
using Schedule2.Clinic;
using Schedule2.Logistics;
using Schedule2.UI;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        private static void InstallMixerSelection(Type chemist)
        {
            try
            {
                var mixer = GameBridge.GetGameType("ScheduleOne.ObjectScripts.MixingStation");
                if (mixer == null ||
                    AccessTools.DeclaredMethod(chemist, "StartMixingStation", new[] { mixer }) is not { } start ||
                    AccessTools.DeclaredMethod(chemist, "GetMixingStationsReadyToStart", Type.EmptyTypes) is not { } ready)
                    throw new MissingMethodException("Chemist mixing methods unavailable.");

                // Install the handoff first. Never advertise a packet recipe
                // to a worker that might consume it as a vanilla discovery.
                var harmony = new HarmonyLib.Harmony("Schedule2.ChemistMix");
                harmony.Patch(start, prefix: new HarmonyMethod(typeof(LabStations), nameof(ClaimMixer)));
                harmony.Patch(ready, postfix: new HarmonyMethod(typeof(LabStations), nameof(IncludeMixers)));
                Logger.Msg("Chemist mixing connected to clipboard task selection.");
            }
            catch (Exception e)
            {
                Logger.Warning($"Chemist mixing using the worker scan only. {e.GetBaseException().Message}");
            }
        }

        private static bool CanSelectMixer(Component worker, out string id)
        {
            id = DispatchNative.ReadString(worker, "ID");
            return _workersEnabled && id.Length != 0 && !Trips.ContainsKey(id) && worker.gameObject.activeInHierarchy &&
                GameBridge.GetMember(worker, "Fired") is not true && Time.timeScale > 0 &&
                LabSaveData.Orders != null && LabSaveData.Batches != null;
        }

        // Both time checks cross into native singletons. Only query them for
        // an eligible mixer, then check again when the worker claims it.
        private static bool CanVisitMixer(Component worker) =>
            !TimeManager.SleepInProgress && !TimeManager.IsEndOfDay && WaitReason(worker).Note == null;

        // CanStartMix must stay false for a special recipe. Extend only the
        // Chemist's ready list, keeping all vanilla choices in their own order.
        private static void IncludeMixers(object __instance, object __result)
        {
            if (!GameBridge.IsHost || !ClinicModule.Ready || !MixingStations.Ready || __result == null) return;
            try
            {
                if (AsChemist(__instance) is not { } worker || !CanSelectMixer(worker, out _)) return;
                // Vanilla selections need no locker, wage or work checks from us.
                bool checkedWork = false;
                foreach (var machine in AssignedMixers(worker))
                {
                    if (Retrying(machine) || DispatchNative.Items(__result).Any(m => MixingStations.SameSlot(m, machine)))
                        continue;
                    if (!checkedWork && !CanVisitMixer(worker)) return;
                    checkedWork = true;
                    if (MixingStations.OfferMix(worker, machine, out _) == null) continue;
                    DispatchNative.Method(__result, "Add", 1)?.Invoke(__result, new object[] { machine });
                }
            }
            catch (Exception e) { ClinicUI.ReportFailure("Selecting a Chemist mixer", e); }
        }

        private static bool ClaimMixer(object __instance, object __0)
        {
            if (!GameBridge.IsHost || !MixingStations.Ready || __0 == null) return true;
            string id = "";
            try
            {
                if (!MixingStations.HasChemistInput(__0)) return true;
                if (!ClinicModule.Ready || AsChemist(__instance) is not { } worker ||
                    !CanSelectMixer(worker, out id) || !CanVisitMixer(worker)) return false;

                // Re-read the clipboard. A selector call never reserves stock
                // or a worker, and the player may have reassigned the machine.
                var station = AssignedMixers(worker).FirstOrDefault(m => MixingStations.SameSlot(m, __0));
                if (station == null) return false;
                string? reason = null;
                if (MixerTrip.TryCreate(worker, station, id, ref reason) is { } trip) StartTrip(id, trip);
                else if (reason != null) ReportMixer(id, reason, true);
            }
            catch (Exception e)
            {
                if (id.Length != 0) EndTrip(id);
                ClinicUI.ReportFailure("Starting a Chemist mixer", e);
            }
            return false;
        }
    }
}
