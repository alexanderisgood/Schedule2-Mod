using System.Collections.Generic;
using HarmonyLib;
using Schedule2.Core.Lab;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        private static readonly Dictionary<string, (string Note, bool Issue)> MixerNotes = new();

        private static void ReportMixer(string id, string reason, bool issue = false)
        {
            var status = (Note: "Mixing Station · " + reason, Issue: issue && reason != MixingStations.MixerInUse);
            if (MixerNotes.TryGetValue(id, out var previous) && previous == status) return;
            MixerNotes[id] = status;
            Logger.Msg("Chemist · " + status.Note);
        }

        // The clipboard is authoritative even if the derived typed list has
        // not refreshed. In particular, respect an explicitly empty clipboard.
        private static IEnumerable<Component> AssignedMixers(Component worker)
        {
            if (!MixingStations.Ready || WorkerConfig(worker) is not { } config ||
                GameBridge.GetGameType("ScheduleOne.ObjectScripts.MixingStation") is not { } type) yield break;
            var selected = GameBridge.GetMember(config, "Stations") is { } field
                ? GameBridge.GetMember(field, "SelectedObjects") : null;
            if ((selected ?? GameBridge.GetMember(config, "MixStations")) is not { } list) yield break;
            string? site = null;
            foreach (var item in DispatchNative.Items(list))
            {
                if (DispatchNative.Cast(item, type) is not Component station || station == null ||
                    !MixingStations.HasChemistInput(station)) continue;
                site ??= SiteCode(worker, "AssignedProperty");
                if (site.Length == 0) yield break;
                if (Placed(station, DispatchNative.ReadString(station, "GUID"), site)) yield return station;
            }
        }

        private static bool Retrying(Component machine)
        {
            if (MixerRetry.Count == 0) return false;
            string key = DispatchNative.ReadString(machine, "GUID");
            if (!MixerRetry.TryGetValue(key, out float retry)) return false;
            if (Time.time < retry) return true;
            MixerRetry.Remove(key);
            return false;
        }

        private sealed class MixerTrip : Trip
        {
            internal readonly Component Machine;
            private readonly ChemistMix _offer;
            private readonly string _workerId;

            private MixerTrip(Component worker, Component machine, ChemistMix offer, string id) : base(worker, offer.Station)
            {
                Machine = machine;
                _offer = offer;
                _workerId = id;
                // Native idle workers can be parked outside the property. Release
                // that order only once a real job has passed the readiness checks.
                if (GameBridge.GetMember(worker, "IsWaitingOutside") is true)
                    AccessTools.Method(worker.GetType(), "SetWaitOutside", new[] { typeof(bool) })
                        ?.Invoke(worker, new object[] { false });
                ReportMixer(id, "Starting 2C-B mix.");
            }

            internal static MixerTrip? TryCreate(Component worker, Component machine, string id, ref string? blocked)
            {
                if (Retrying(machine)) return null;
                if (MixingStations.OfferMix(worker, machine, out string reason) is { } offer)
                    return new MixerTrip(worker, machine, offer, id);
                blocked ??= reason;
                return null;
            }

            internal override bool Advance()
            {
                if (MixingStations.MixerOccupied(Machine))
                {
                    ReportMixer(_workerId, MixingStations.MixerInUse);
                    return true;
                }
                var visit = Approach(Machine, 2f);
                if (visit == Visit.Walking) return false;
                string reason = visit == Visit.Blocked ? WalkIssue :
                    MixingStations.StartChemistMix(Worker, Machine, _offer);
                if (reason.Length != 0)
                {
                    MixerRetry[Key] = Time.time + 8f;
                    ReportMixer(_workerId, reason, true);
                }
                else ReportMixer(_workerId, "Started 2C-B mix.");
                return true;
            }
        }
    }
}
