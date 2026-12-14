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
        internal const string MixerInUse = "Station in use.";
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

        internal static ChemistMix? OfferMix(Component worker, Component station, out string reason) =>
            ReadChemistMix(worker, station, out _, out reason);

        private static ChemistMix? ReadChemistMix(Component worker, Component station, out Plan? plan, out string reason)
        {
            plan = null;
            reason = "Waiting for the loaded station.";
            if (!GameBridge.IsHost || !ClinicModule.Ready || _transferring || !HasChemistInput(station) ||
                StationId(station) is not { } key || MarketSaveData.MixerJobs == null) return null;
            reason = MixerInUse;
            if (MixerOccupied(station)) return null;
            reason = "Output slot reserved.";
            if (GameBridge.GetMember(station, "OutputSlot") is not { } output ||
                !ChemistMix.OutputAvailable(GameBridge.GetMember(output, "IsLocked") is true,
                    GameBridge.GetMember(output, "IsAddLocked") is true,
                    GameBridge.GetMember(output, "SlotOwner") is { } owner && SameSlot(owner, station))) return null;

            reason = "Check the station configuration.";
            var config = GameBridge.GetMember(station, "stationConfiguration") ?? GameBridge.GetMember(station, "Configuration");
            if (config == null) return null;
            if (GameBridge.GetGameType("ScheduleOne.Management.MixingStationConfiguration") is { } type)
                config = DispatchNative.Cast(config, type) ?? config;
            // A missing reverse link is fine. A different owner is not.
            reason = "Assigned to another Chemist.";
            if (GameBridge.GetMember(config, "AssignedChemist") is { } field &&
                GameBridge.GetMember(field, "SelectedNPC") is { } selected && !SameSlot(selected, worker)) return null;

            reason = "Check the start threshold.";
            var minimum = GameBridge.GetMember(config, "StartThrehold") ?? GameBridge.GetMember(config, "StartThreshold");
            if (minimum == null || GameBridge.GetMember(minimum, "Value") is not { } value) return null;
            float threshold = Convert.ToSingle(value);
            if (GameBridge.GetMember(station, "ProductSlot") is not { } product || Quantity(product) < threshold ||
                GameBridge.GetMember(station, "MixerSlot") is not { } mixer || Quantity(mixer) < threshold)
            {
                reason = $"Needs {threshold:0.##} in each input.";
                return null;
            }
            reason = "Input slot reserved.";
            if (InputLocked(product) || InputLocked(mixer) || SameSlot(product, output) || SameSlot(mixer, output))
                return null;
            reason = "Check loose 2C-B and the additive.";
            plan = ReadPlan(station);
            if (plan == null || plan.Recipe.UnpressedName == null ||
                plan.Recipe.Descriptor.Composition.Primary != LabProducts.TwoCb) return null;
            if (plan.InputUnits < threshold)
            {
                reason = $"Batch limit {plan.InputUnits} below threshold {threshold:0.##}.";
                return null;
            }

            string packet = BatchTransfer.DescriptorId(PillBatches.Prefix,
                JsonConvert.SerializeObject(plan.Recipe.Descriptor, Formatting.None));
            if (packet == plan.Source.ID) return null;
            reason = "Clear the output slot.";
            var offer = ChemistMix.Offer(key, Inputs(plan), threshold, plan.InputUnits, packet, plan.OutputUnits,
                SlotId(station, "OutputSlot"), Quantity(output));
            // Only StartJob can register a new packet. It also checks real capacity
            // before spending either stack, including on a first-time recipe.
            if (offer == null || ItemManager.GetDefinition(packet) is { } known && !Fits(output, known, plan.OutputUnits))
                return null;
            reason = "";
            return offer;
        }

        internal static string StartChemistMix(Component worker, Component station, ChemistMix expected)
        {
            var current = ReadChemistMix(worker, station, out var plan, out string reason);
            if (current == null || plan == null) return reason;
            return expected.Matches(current) ? StartJob(station, expected.Station, plan) : "Inputs changed. Checking again.";
        }
    }
}
