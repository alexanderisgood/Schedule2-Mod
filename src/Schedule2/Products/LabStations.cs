using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Building;
using S1API.Interaction;
using S1API.Items;
using S1API.Items.Buildable;
using S1API.Logging;
using S1API.Products;
using Schedule2.Assets;
using Schedule2.Clinic;
using Schedule2.Core.Clinic;
using UnityEngine;

namespace Schedule2.Products
{
    internal static class LabStations
    {
        internal const string BlotterStation = "schedule2:blotter_station";
        internal const string PillPress = "schedule2:pill_press";

        private static readonly Log Logger = new Log("Schedule2.Lab");
        private static readonly Dictionary<int, InstalledStation> Stations = new();
        private static readonly Station[] Definitions =
        {
            new(BlotterStation, "Blotter Station", "blotter_station", 2400,
                LabProducts.Cartridge, "Blotter Cartridge", LabProducts.Lsd, 3, 120, "Print"),
            new(PillPress, "Pill Press", "pill_press", 1800,
                LabProducts.Mdma, "Unpressed MDMA", LabProducts.Ecstasy, 3, 60, "Press")
        };

        internal static void Initialize()
        {
            BuildEvents.OnBuildableItemInitialized += Attach;
            BuildEvents.OnGridItemCreated += Attach;
        }

        internal static void Register()
        {
            foreach (Station station in Definitions)
            {
                if (ItemManager.GetDefinition(station.Id) is ItemDefinition existing)
                {
                    ItemManager.PreserveRuntimeItem(existing);
                    continue;
                }

                try
                {
                    var model = BundleLoader.LoadAuthoredPrefab(station.Asset);
                    var icon = SupplyPresentation.LoadIcon(station.Asset);
                    if (model == null || icon == null)
                        throw new InvalidOperationException("The authored model or icon is missing.");
                    string description = station.Id == PillPress
                        ? "Press Unpressed MDMA into Ecstasy or reform a stack of mixed pills. Runs for 1 hour."
                        : $"Load one {station.InputName} to make {station.Yield} units. Runs for {ClinicMemory.FormatRemaining(station.Minutes)}.";
                    var item = FurnitureCreator.CreateBuilder()
                        .WithBasicInfo(station.Id, station.Name, description)
                        .WithModel(model).WithFootprint(3, 2).WithBuildSound(S1API.Items.Buildable.BuildSoundType.Metal)
                        .WithPricing(station.Price, .5f).WithStackLimit(1).WithIcon(icon).Build();
                    ItemManager.PreserveRuntimeItem(item);
                    Logger.Msg($"Registered {station.Name} as placeable equipment.");
                }
                catch (Exception error)
                {
                    Logger.Warning($"Could not register {station.Name}: {error.GetBaseException().Message}");
                }
            }
        }

        private static void Attach(BuildEventArgs args)
        {
            Station? station = Definitions.FirstOrDefault(candidate => candidate.Id == args.ItemId);
            GameObject target = args.GameObject;
            if (station == null || target == null) return;
            int instanceId = target.GetInstanceID();
            if (Stations.TryGetValue(instanceId, out var prior) && prior.Target != null) return;

            var buildable = GameBridge.GetNativeComponent(target, "ScheduleOne.EntityFramework.BuildableItem");
            if (buildable == null) return;
            var installed = new InstalledStation(target, buildable, station);
            installed.Prompt = InteractionPrompt.CreateBuilder(target)
                .WithMessage($"Use {station.Name}").WithRange(2f).WithPriority(2)
                .OnHovered(() => Refresh(installed)).OnInteractionStarted(() => Operate(installed)).Build();
            Stations[instanceId] = installed;
        }

        private static void Refresh(InstalledStation installed)
        {
            float now = Time.unscaledTime;
            if (now < installed.MessageUntil || now < installed.NextRefresh) return;
            installed.NextRefresh = now + .25f;
            Station station = installed.Station;
            var batches = LabSaveData.Batches;
            string? key = batches == null ? null : FindBatchKey(installed, batches);
            string label;
            if (key == null)
            {
                label = station.Id != PillPress ? $"{station.Action} · Load {station.InputName}" :
                    FindPressInput() is { } input ? $"Repress {input.Quantity} × {input.ProductName}" : "Press · Load MDMA or a pill mix";
            }
            else
            {
                var batch = batches![key];
                int remaining = batch.ReadyAt - ClinicModule.Now;
                label = remaining > 0
                    ? $"{station.Name} · {ClinicMemory.FormatRemaining(remaining)} left"
                    : $"Collect {OutputCount(station, batch)} × {OutputName(station, batch)}";
            }
            installed.Show(label);
        }

        private static void Operate(InstalledStation installed)
        {
            if (!GameBridge.IsHost)
            {
                installed.Show("Ask the host to operate this station.", temporary: true);
                return;
            }

            var batches = LabSaveData.Batches;
            string? id = installed.Id;
            if (batches == null || id == null) return;
            Station station = installed.Station;
            string? batchKey = FindBatchKey(installed, batches);
            if (batchKey != null)
            {
                var batch = batches[batchKey];
                if (batch.ReadyAt > ClinicModule.Now) return;
                ItemDefinition? product = batch.UnpressedId == null ? ItemManager.GetDefinition(station.Output) :
                    LabSaveData.Unpressed?.TryGetValue(batch.UnpressedId, out var descriptor) == true
                        ? BatchProducts.Create(descriptor) : null;
                if (product == null)
                {
                    installed.Show("This batch is unavailable. Reload the save to try again.", temporary: true);
                    return;
                }
                int count = OutputCount(station, batch);
                if (!GameBridge.TryGive(product, count))
                {
                    installed.Show("Make room in your inventory.", temporary: true);
                    return;
                }
                batches.Remove(batchKey);
                if (product is CustomProductDefinition custom) custom.Discover();
                installed.Show($"Collected {count} × {product.Name}", temporary: true);
                return;
            }

            var ready = new LabSaveData.Batch { StationId = station.Id, ReadyAt = ClinicModule.Now + station.Minutes };
            if (station.Id == PillPress && FindPressInput() is { } input)
            {
                if (!GameBridge.TryTakeCarried(input.Slot, input.Id, input.Quantity)) return;
                ready.UnpressedId = input.Id;
                ready.Quantity = input.Quantity;
            }
            else if (!GameBridge.TryTakeOne(station.Input))
            {
                installed.Show(station.Id == PillPress ? "Bring cooked MDMA or an unpressed mix from a Mixing Station." :
                    $"Requires {station.InputName}. Oscar sells it at the warehouse.", temporary: true);
                return;
            }
            batches[id] = ready;
            installed.MessageUntil = 0;
            installed.NextRefresh = 0;
            Refresh(installed);
        }

        private static (object Slot, string Id, int Quantity, string ProductName)? FindPressInput()
        {
            if (LabSaveData.Unpressed is not { Count: > 0 } mixtures) return null;
            var inventory = GameBridge.NativeSingleton("ScheduleOne.PlayerScripts.PlayerInventory");
            var equipped = inventory == null ? null : GameBridge.GetMember(inventory, "EquippedItem");
            string? selected = equipped == null ? null : GameBridge.GetMember(equipped, "ID") as string;
            if (selected == LabProducts.Mdma) return null;

            (object Slot, string Id, int Quantity, string ProductName)? first = null;
            foreach (var (slot, id) in GameBridge.CarriedItems())
            {
                if (!mixtures.TryGetValue(id, out var data) || GameBridge.GetMember(slot, "Quantity") is not int count || count < 1)
                    continue;
                var input = (slot, id, count, data.Name);
                if (id == selected) return input;
                first ??= input;
            }
            return first;
        }

        private static int OutputCount(Station station, LabSaveData.Batch batch) =>
            batch.UnpressedId != null ? batch.Quantity : station.Yield;

        private static string OutputName(Station station, LabSaveData.Batch batch) =>
            batch.UnpressedId == null ? ItemManager.GetDefinition(station.Output)?.Name ?? station.Name :
                LabSaveData.Unpressed?.TryGetValue(batch.UnpressedId, out var data) == true ? data.Name : "Pressed pills";

        private static string? FindBatchKey(InstalledStation installed, Dictionary<string, LabSaveData.Batch> batches)
        {
            if (installed.Id is not { } id) return null;
            if (batches.ContainsKey(id)) return id;
            // Pickup and replacement can assign a new GUID. A paid-for batch remains
            // recoverable on a station of the same type after the original goes away.
            return batches.Where(entry => entry.Value.StationId == installed.Station.Id)
                .OrderBy(entry => entry.Value.ReadyAt)
                .Select(entry => entry.Key)
                .FirstOrDefault(key => !Stations.Values.Any(station => station.Target != null && station.Id == key));
        }

        internal static void Reset()
        {
            foreach (var station in Stations.Values) station.Prompt?.Dispose();
            Stations.Clear();
        }

        private sealed class Station
        {
            internal Station(string id, string name, string asset, int price, string input, string inputName,
                string output, int yield, int minutes, string action)
            {
                Id = id;
                Name = name;
                Asset = asset;
                Price = price;
                Input = input;
                InputName = inputName;
                Output = output;
                Yield = yield;
                Minutes = minutes;
                Action = action;
            }

            internal string Id { get; }
            internal string Name { get; }
            internal string Asset { get; }
            internal int Price { get; }
            internal string Input { get; }
            internal string InputName { get; }
            internal string Output { get; }
            internal int Yield { get; }
            internal int Minutes { get; }
            internal string Action { get; }
        }

        private sealed class InstalledStation
        {
            private readonly object _buildable;
            private string? _message;

            internal InstalledStation(GameObject target, object buildable, Station station)
            {
                Target = target;
                _buildable = buildable;
                Station = station;
            }

            internal GameObject Target { get; }
            internal Station Station { get; }
            internal InteractionPrompt? Prompt { get; set; }
            internal float MessageUntil { get; set; }
            internal float NextRefresh { get; set; }
            internal string? Id
            {
                get
                {
                    string? id = GameBridge.GetMember(_buildable, "GUID")?.ToString();
                    return string.IsNullOrEmpty(id) || id == Guid.Empty.ToString() ? null : id;
                }
            }

            internal void Show(string message, bool temporary = false)
            {
                if (_message != message) Prompt?.SetMessage(message);
                _message = message;
                if (temporary) MessageUntil = Time.unscaledTime + 2.5f;
            }
        }
    }
}
