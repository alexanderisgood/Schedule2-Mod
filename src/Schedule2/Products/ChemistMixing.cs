using System;
using Newtonsoft.Json;
using S1API.Items;
using Schedule2.Clinic;
using Schedule2.Core.Lab;
using Schedule2.Core.Market;
using Schedule2.Logistics;
using Schedule2.Market;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class MixingStations
    {
        // Keep CanStartMix false for these inputs. The native task would spend
        // them on a discovered product instead of the unpressed packet.
        internal static bool HasChemistInput(object station) =>
            Ready && SlotId(station, "ProductSlot") is { } id &&
            (id == LabProducts.TwoCb || PillBatches.Remixable(id) != null ||
             id.StartsWith("schedule2:", StringComparison.Ordinal) &&
             BatchProducts.Composition(id) is { Primary: LabProducts.TwoCb, Substances.Count: 1 }) &&
            SlotId(station, "MixerSlot") != null;

        private static bool InUse(object station, string member) =>
            GameBridge.GetMember(station, member) is UnityEngine.Object user && user != null;

        private static bool InputLocked(object slot) =>
            GameBridge.GetMember(slot, "IsLocked") is true || GameBridge.GetMember(slot, "IsRemovalLocked") is true;

        internal static bool MixerOccupied(object station) => CurrentJob(station) != null ||
            GameBridge.GetMember(station, "CurrentMixOperation") != null || GameBridge.GetMember(station, "IsOpen") is true ||
            InUse(station, "NPCUserObject") || InUse(station, "PlayerUserObject") || InUse(station, "CurrentPlayerConfigurer");

        internal static ChemistMix? OfferMix(Component worker, Component station) =>
            ReadChemistMix(worker, station, out _);

        private static ChemistMix? ReadChemistMix(Component worker, Component station, out Plan? plan)
        {
            plan = null;
            if (!GameBridge.IsHost || !ClinicModule.Ready || _transferring || !HasChemistInput(station) ||
                StationId(station) is not { } key || MarketSaveData.MixerJobs == null || MixerOccupied(station) ||
                GameBridge.GetMember(station, "OutputSlot") is not { } output ||
                GameBridge.GetMember(output, "IsLocked") is true || GameBridge.GetMember(output, "IsAddLocked") is true)
                return null;

            var config = GameBridge.GetMember(station, "stationConfiguration") ?? GameBridge.GetMember(station, "Configuration");
            if (config == null) return null;
            if (GameBridge.GetGameType("ScheduleOne.Management.MixingStationConfiguration") is { } type)
                config = DispatchNative.Cast(config, type) ?? config;
            // The worker's clipboard list is checked on every tick. A station
            // may lack the reverse link, but must never name a different owner.
            if (GameBridge.GetMember(config, "AssignedChemist") is { } field &&
                GameBridge.GetMember(field, "SelectedNPC") is { } selected && !SameSlot(selected, worker)) return null;
            // The game spells this field StartThrehold in the station configuration.
            var minimum = GameBridge.GetMember(config, "StartThrehold") ?? GameBridge.GetMember(config, "StartThreshold");
            if (minimum == null || GameBridge.GetMember(minimum, "Value") is not { } value) return null;
            float threshold = Convert.ToSingle(value);
            // Avoid calculating effects every half second while a handler
            // is still filling the machine.
            if (GameBridge.GetMember(station, "ProductSlot") is not { } product || Quantity(product) < threshold ||
                GameBridge.GetMember(station, "MixerSlot") is not { } mixer || Quantity(mixer) < threshold) return null;
            plan = ReadPlan(station);
            if (plan == null || plan.Recipe.UnpressedName == null ||
                plan.Recipe.Descriptor.Composition.Primary != LabProducts.TwoCb ||
                InputLocked(plan.ProductSlot) || InputLocked(plan.MixerSlot) ||
                SameSlot(plan.ProductSlot, output) || SameSlot(plan.MixerSlot, output)) return null;

            string packet = BatchTransfer.DescriptorId(PillBatches.Prefix,
                JsonConvert.SerializeObject(plan.Recipe.Descriptor, Formatting.None));
            var offer = ChemistMix.Offer(key, Inputs(plan), threshold, plan.InputUnits, packet, plan.OutputUnits,
                SlotId(station, "OutputSlot"), Quantity(output));
            if (offer == null || packet == plan.Source.ID) return null;
            // Do not register a new batch on a scan. StartJob checks the actual
            // slot capacity again after creating the definition at the station.
            return ItemManager.GetDefinition(packet) is { } known && !Fits(output, known, plan.OutputUnits)
                ? null : offer;
        }

        internal static bool StartChemistMix(Component worker, Component station, ChemistMix expected)
        {
            var current = ReadChemistMix(worker, station, out var plan);
            return plan != null && expected.Matches(current) && StartJob(station, expected.Station, plan).Length == 0;
        }
    }
}
