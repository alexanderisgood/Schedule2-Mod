using System.Collections.Generic;
using Schedule2.Core.Lab;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        // Read the regular clipboard list on every worker tick. A mixer never
        // needs a second assignment or a saved LabOrder.
        private static IEnumerable<Component> AssignedMixers(Component worker)
        {
            if (!MixingStations.Ready || WorkerConfig(worker) is not { } config ||
                GameBridge.GetGameType("ScheduleOne.ObjectScripts.MixingStation") is not { } type) yield break;
            string site = SiteCode(worker, "AssignedProperty");
            if (site.Length == 0) yield break;
            var objects = GameBridge.GetMember(config, "MixStations") is { } mixers
                ? DispatchNative.Items(mixers)
                : DispatchNative.Members(GameBridge.GetMember(config, "Stations"), "SelectedObjects");
            foreach (var item in objects)
            {
                if (DispatchNative.Cast(item, type) is not Component station || station == null ||
                    !MixingStations.HasChemistInput(station) ||
                    !Placed(station, DispatchNative.ReadString(station, "GUID"), site)) continue;
                yield return station;
            }
        }

        private sealed class MixerTrip : Trip
        {
            internal readonly Component Machine;
            private readonly ChemistMix _offer;

            private MixerTrip(Component worker, Component machine, ChemistMix offer) : base(worker, offer.Station)
            {
                Machine = machine;
                _offer = offer;
            }

            internal static MixerTrip? TryCreate(Component worker, Component machine)
            {
                string key = DispatchNative.ReadString(machine, "GUID");
                if (MixerRetry.TryGetValue(key, out float retry) && Time.time < retry) return null;
                MixerRetry.Remove(key);
                return MixingStations.OfferMix(worker, machine) is { } offer
                    ? new MixerTrip(worker, machine, offer) : null;
            }

            internal override bool Advance()
            {
                if (MixingStations.MixerOccupied(Machine)) return true;
                var visit = Approach(Machine, 2f);
                if (visit == Visit.Walking) return false;
                if (visit == Visit.Blocked || !MixingStations.StartChemistMix(Worker, Machine, _offer))
                    MixerRetry[Key] = Time.time + 8f;
                // The machine owns its timer and output now. The Chemist can
                // immediately return to native tasks, including output routes.
                return true;
            }
        }
    }
}
