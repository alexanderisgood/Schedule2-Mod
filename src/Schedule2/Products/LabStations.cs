using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using S1API.Building;
using S1API.Interaction;
using S1API.Items;
using S1API.Items.Buildable;
using S1API.Logging;
using S1API.Products;
using S1API.Property;
using Schedule2.Assets;
using Schedule2.Clinic;
using Schedule2.Core.Clinic;
using Schedule2.Core.Lab;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        internal const string BlotterStation = LabRecipe.BlotterStation;
        internal const string PillPress = LabRecipe.PillPress;

        private static readonly Log Logger = new Log("Schedule2.Lab");
        private static readonly Dictionary<int, InstalledStation> Stations = new();
        private static readonly Dictionary<string, InstalledStation> StationsById = new();
        private static IEnumerator<object?>? _recovery;
        private static bool _retryRecovery;
        private static readonly Station[] Definitions =
        {
            new(BlotterStation, "Blotter Station", "blotter_station", 2400),
            new(PillPress, "Pill Press", "pill_press", 1800)
        };

        internal static void Initialize()
        {
            BuildEvents.OnBuildableItemInitialized += Attach;
            BuildEvents.OnGridItemCreated += Attach;
            InstallWorkers();
        }

        internal static void Register()
        {
            foreach (Station station in Definitions)
            {
                try
                {
                    if (ItemManager.GetDefinition(station.Id) is ItemDefinition existing)
                    {
                        ItemManager.PreserveRuntimeItem(existing);
                        continue;
                    }
                    var model = BundleLoader.LoadAuthoredPrefab(station.Asset);
                    var icon = SupplyPresentation.LoadIcon(station.Asset);
                    if (model == null || icon == null)
                        throw new InvalidOperationException("The authored model or icon is missing.");
                    string description = station.Id == PillPress
                        ? $"Select 1 MDMA for {LabRecipe.Ecstasy.Yield} Ecstasy, 1 Pulse Base for {LabRecipe.TwoCb.Yield} 2C-B ({LabProducts.RequiredRank(LabRecipe.TwoCb)}), " +
                          "or a pill mix to repress the stack. Hold left mouse and release in green for a 45 min run."
                        : $"Load one Blotter Cartridge to print {LabRecipe.Lsd.Yield} LSD blotters. " +
                          $"Runs for {ClinicMemory.FormatRemaining(LabRecipe.Lsd.Minutes)}.";
                    description += " Select a Chemist on the clipboard and open Lab jobs, or use Phone → Dispatch → Crew.";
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

        private static Station? DefinitionFor(string? id)
        {
            foreach (var station in Definitions)
                if (station.Id == id) return station;
            return null;
        }

        private static void Attach(BuildEventArgs args)
        {
            string? id = args.ItemId;
            var station = DefinitionFor(id);
            if (station == null && !string.IsNullOrEmpty(id) && (id != ClockId || GameBridge.IsHost)) return;
            GameObject target = args.GameObject;
            if (target == null ||
                GameBridge.GetNativeComponent(target, "ScheduleOne.EntityFramework.BuildableItem")
                    is not Component buildable || buildable == null) return;
            if (string.IsNullOrEmpty(id)) RestoreItem(buildable);
            else if (station == null) ObserveGuestItem(buildable, id);
            else Attach(target, buildable, station);
        }

        // Restored furniture and late-joining observers can miss the placement
        // event, or receive it before the prefab's colliders are enabled.
        internal static void Reattach()
        {
            ClearRecovery();
            try
            {
                foreach (var property in PropertyManager.GetOwnedProperties())
                foreach (var item in DispatchNative.Members(GameBridge.GetMember(property, "InnerProperty"),
                             "BuildableItems")) RestoreItem(item);
            }
            catch (Exception error) { Logger.Warning($"Restoring lab prompts: {error.GetBaseException().Message}"); }
            _rescanAt = Time.unscaledTime + 4;
        }

        private static void RestoreItem(object? value, bool missingOnly = false)
        {
            if (value is not Component item || item == null) return;
            string? id = ItemId(item);
            if (DefinitionFor(id) is { } station)
            {
                if (GameBridge.GetMember(item, "IsDestroyed") is true || GameBridge.GetMember(item, "isGhost") is true)
                    return;
                // Leave prompt retries to the sliced recovery pass. Opening
                // each page of the job editor only needs the registered item.
                if (missingOnly && Stations.TryGetValue(item.gameObject.GetInstanceID(), out var prior) &&
                    prior.Buildable == item && prior.Station == station) return;
                Attach(item.gameObject, item, station);
            }
            else if (!missingOnly) ObserveGuestItem(item, id);
        }

        // Keep load and placement synchronous. A guest can stream in more
        // furniture later, so spread recovery across frames. Never hold a
        // mutable native list enumerator while players can move furniture.
        private static IEnumerable<object?> RecoverySlices()
        {
            const int perFrame = 24;
            foreach (var property in PropertyManager.GetOwnedProperties().ToArray())
            {
                if (GameBridge.GetMember(property, "InnerProperty") is not { } inner ||
                    GameBridge.GetMember(inner, "BuildableItems") is not { } items) continue;
                var list = items as IList;
                var indexer = list == null ? items.GetType().GetProperty("Item", new[] { typeof(int) }) : null;
                if (list == null && (indexer == null || GameBridge.GetMember(items, "Count") is not int))
                    list = DispatchNative.Items(items).ToArray();
                var args = new object[1];
                object? At(int index)
                {
                    if (list != null) return list[index];
                    args[0] = index;
                    return indexer!.GetValue(items, args);
                }
                int first = 0, lastCount = 0;
                object? lastItem = null, lastVersion = null;
                bool restarted = false;
                while (true)
                {
                    int count = list?.Count ?? GameBridge.GetMember(items, "Count") as int? ?? 0;
                    var version = GameBridge.GetMember(items, "_version");
                    // A removal can move an unvisited station behind the cursor.
                    // Some interop collections expose no version, so also check
                    // the boundary. A busy property must not starve later ones.
                    if (first > 0 && (lastCount != count || !Equals(version, lastVersion) ||
                        !Equals(lastItem, At(first - 1))))
                    {
                        if (restarted) { _retryRecovery = true; break; }
                        restarted = true;
                        first = 0;
                    }
                    if (first >= count) break;
                    int end = Math.Min(first + perFrame, count);
                    for (; first < end; first++)
                    {
                        lastItem = At(first);
                        RestoreItem(lastItem);
                    }
                    lastVersion = version;
                    lastCount = count;
                    yield return null;
                }
            }
        }

        private static void RecoverStations(float now)
        {
            try
            {
                _recovery ??= RecoverySlices().GetEnumerator();
                if (_recovery.MoveNext()) return;
            }
            catch (Exception error) { Logger.Warning($"Restoring lab prompts: {error.GetBaseException().Message}"); }
            _rescanAt = _retryRecovery ? now + 4 :
                GameBridge.IsHost && LabSaveData.Orders is not { Count: > 0 } ? 0 : now + 15;
            ClearRecovery();
        }

        private static void ClearRecovery()
        {
            _recovery?.Dispose();
            _recovery = null;
            _retryRecovery = false;
        }

        private static void Attach(GameObject target, Component buildable, Station station, string? fallbackId = null)
        {
            try
            {
                bool guest = !GameBridge.IsHost;
                if (guest && !StationDirectory.IsCompatibleTargetItem(ItemId(buildable), station.Id)) return;
                int instanceId = target.GetInstanceID();
                if (Stations.TryGetValue(instanceId, out var prior) && prior.Target != null &&
                    prior.Prompt is { IsRemoved: false })
                {
                    if (guest && prior.Station == station && prior.Buildable == buildable)
                    {
                        // The local item ID may have arrived before the station GUID.
                        if (fallbackId != null) prior.FallbackId = fallbackId;
                        GuestVisual(target, buildable, station);
                    }
                    return;
                }
                SilenceClock(target);
                var installed = new InstalledStation(target, buildable, station) { FallbackId = fallbackId };
                // A host's placed equipment belongs to the property even when
                // the local interaction collider or prompt is not ready yet.
                void Register()
                {
                    Stations[instanceId] = installed;
                    StationsById.Clear();
                }
                if (!guest) Register();
                if (guest && installed.Id == null) RequestRosterSoon();
                var visual = guest ? GuestVisual(target, buildable, station) : null;
                // Never replace a native pickup prompt. Prefer an existing solid
                // child collider if the root already has an interaction.
                var collider = visual != null ? visual : GameBridge.ComponentsInHierarchy<Collider>(target.transform)
                    .Where(c => c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy)
                    .OrderByDescending(c => c.bounds.size.sqrMagnitude).FirstOrDefault();
                var hit = collider != null && GameBridge.GetNativeComponent(target,
                    "ScheduleOne.Interaction.InteractableObject") != null ? collider.gameObject : target;
                var builder = InteractionPrompt.CreateBuilder(hit)
                    .WithMessage($"Use {station.Name}").WithRange(2.75f).WithPriority(6).WithoutAngleLimit()
                    .OnHovered(() => Refresh(installed)).OnInteractionStarted(() => Interact(installed, execute: true));
                if (collider != null) builder.WithDisplayLocation(collider);
                installed.Prompt = builder.Build();
                if (guest) Register();
            }
            catch (Exception error) { Logger.Warning($"Attaching {station.Name}: {error.GetBaseException().Message}"); }
        }

        // The donor can keep its time subscription after its mesh is hidden.
        // Replace both serialized events on this placed object only. Disabling
        // a MonoBehaviour alone won't cancel an existing minute callback.
        private static void SilenceClock(GameObject target)
        {
            try
            {
                const string type = "ScheduleOne.GameTime.AnalogueClock";
                if (GameBridge.GetGameType(type) == null) return;
                foreach (var node in GameBridge.Hierarchy(target.transform))
                {
                    if (GameBridge.GetNativeComponent(node.gameObject, type) is not Behaviour clock || clock == null)
                        continue;
                    DispatchNative.SetMember(clock, "onNoon", new UnityEngine.Events.UnityEvent());
                    DispatchNative.SetMember(clock, "onMidnight", new UnityEngine.Events.UnityEvent());
                    clock.enabled = false;
                }
            }
            catch (Exception error) { Logger.Warning($"Silencing lab clock: {error.GetBaseException().Message}"); }
        }

        private static void Refresh(InstalledStation installed)
        {
            float now = Time.unscaledTime;
            if (now < installed.MessageUntil || now < installed.NextRefresh) return;
            installed.NextRefresh = now + .25f;
            Interact(installed, execute: false);
        }

        // Re-evaluate the hovered action at interaction time, before changing inventory.
        private static void Interact(InstalledStation installed, bool execute)
        {
            if (PressLever.Active) return;
            try
            {
                if (!ClinicModule.Ready || installed.Id is not { } id) installed.Show("Station loading…", blocked: true);
                else if (!GameBridge.IsHost) GuestInteract(installed, id, execute);
                else if (Reserved(id)) installed.Show("Another player is using the station.", status: true);
                else HostInteract(installed, id, execute);
            }
            catch (Exception error)
            {
                installed.Show("Station unavailable. Try again.", temporary: true);
                Logger.Warning($"Using {installed.Station.Name}: {error.GetBaseException().Message}");
            }
        }

        private static void HostInteract(InstalledStation installed, string id, bool execute)
        {
            if (LabSaveData.Batches is not { } batches)
            {
                installed.Show("Station loading…", blocked: true);
                return;
            }
            Station station = installed.Station;
            int rank = ClinicModule.Rank;
            if (station.Id == BlotterStation && Locked(installed, LabRecipe.Lsd, rank)) return;
            int now = ClinicModule.Now;
            string? batchKey = FindBatchKey(installed, batches);
            var input = batchKey == null ? FindInput(station, now) : null;
            if (batchKey == null && input == null)
            {
                installed.Show(station.Id == PillPress ? "Select loose MDMA, an MDMA mix, Pulse Base or a pill mix" :
                    "Bring a Blotter Cartridge from Oscar’s warehouse.", blocked: true);
                return;
            }

            var batch = batchKey != null ? batches[batchKey] : input!.Value.Batch;
            var recipe = batch.Recipe();
            var mix = MixFor(batch);
            if (batch.StationId != station.Id || (recipe == null && mix == null))
            {
                installed.Show("This batch is unavailable. Reload the save to try again.", blocked: true);
                return;
            }
            var required = mix == null ? recipe : LabRecipe.Restriction(mix.Composition);
            if (required != null && Locked(installed, required, rank)) return;

            int quantity = batch.OutputCount();
            string output = $"{quantity} × {mix?.Name ?? recipe!.Name}";
            if (input is { } load)
            {
                if (!execute)
                {
                    installed.Show(LoadLabel(batch, output));
                    return;
                }
                if (recipe != null && ItemManager.GetDefinition(recipe.Output) is not CustomProductDefinition)
                {
                    installed.Show($"{recipe.Name} is unavailable. Reload the save to try again.", temporary: true);
                    return;
                }
                Operate(installed, id, output, load.Slot, load.Id, batch.InputCount, precise =>
                {
                    if (Reserved(id) || FindBatchKey(installed, batches) != null)
                    {
                        installed.Show("Station in use.", temporary: true);
                        return;
                    }
                    if (!GameBridge.TryTakeLocal(load.Slot, load.Id, batch.InputCount))
                    {
                        installed.Show("Check the selected stack and try again.", temporary: true);
                        return;
                    }
                    batch.BeginPress(ClinicModule.Now, precise);
                    batches[id] = batch;
                    installed.Show(precise ? "Perfect press · 45 min" : "Batch started.", temporary: true);
                });
                return;
            }

            int remaining = batch.ReadyAt - now;
            if (remaining > 0)
            {
                installed.Show($"{output} · {ClinicMemory.FormatRemaining(remaining)} left", status: true);
                return;
            }
            if (!execute)
            {
                installed.Show($"Collect {output}");
                return;
            }
            ItemDefinition? product = mix == null ? ItemManager.GetDefinition(recipe!.Output) : BatchProducts.Create(mix);
            if (product == null)
            {
                installed.Show("This batch is unavailable. Reload the save to try again.", temporary: true);
                return;
            }
            if (mix != null) Announce(product.ID, mix);
            if (!GameBridge.TryGive(product, quantity))
            {
                installed.Show("Make room in your inventory.", temporary: true);
                return;
            }
            batches.Remove(batchKey ?? id);
            RecordPress(batch, product.ID);
            Discover(product);
            installed.Show($"Collected {output}", temporary: true);
        }

        private static bool Locked(InstalledStation installed, LabRecipe recipe, int rank)
        {
            if (recipe.Available(rank)) return false;
            installed.Show($"{recipe.Name} requires {LabProducts.RequiredRank(recipe)}", blocked: true);
            return true;
        }

        private static (object Slot, string Id, LabBatch Batch)? FindInput(Station station, int now)
        {
            var inventory = GameBridge.NativeSingleton("ScheduleOne.PlayerScripts.PlayerInventory");
            var equipped = inventory == null ? null : GameBridge.GetMember(inventory, "equippedSlot") is { } active
                ? GameBridge.GetMember(active, "ItemInstance") : GameBridge.GetMember(inventory, "EquippedItem");
            string? selected = equipped == null ? null : GameBridge.GetMember(equipped, "ID") as string;
            if (selected != null && MixingStations.Packaged(equipped!) &&
                ResolveInput(station.Id, selected, 1, now) != null) return null;

            // Keep the old fallback order (mix, then MDMA). An explicit choice
            // always wins, including a locked recipe, so we never debit a substitute.
            (object Slot, string Id, LabBatch Batch)? first = null;
            foreach (var (slot, id) in GameBridge.CarriedItems())
            {
                if (GameBridge.GetMember(slot, "ItemInstance") is not { } item ||
                    (GameBridge.GetMember(slot, "Quantity") ?? GameBridge.GetMember(item, "Quantity")) is not int count)
                    continue;
                var batch = ResolveInput(station.Id, id, count, now);
                if (batch == null) continue;
                if (MixingStations.Packaged(item))
                {
                    if (GameBridge.GetMember(slot, "IsSelected") is true) return null;
                    continue;
                }
                if (GameBridge.GetMember(slot, "IsSelected") is true || ReferenceEquals(item, equipped)) return (slot, id, batch);
                if (id == selected) { first = (slot, id, batch); continue; }
                // Never take a valuable custom blend from an unrelated slot.
                if (batch.MixedInputId != null) continue;
                if (first?.Id == selected && selected != null) continue;
                if (first == null || first.Value.Id == LabRecipe.PulseBase ||
                    first.Value.Id == LabProducts.Mdma && batch.UnpressedId != null)
                    first = (slot, id, batch);
            }
            return first;
        }

        private static string? FindBatchKey(InstalledStation installed, Dictionary<string, LabBatch> batches)
        {
            if (batches.Count == 0 || installed.Id is not { } id) return null;
            if (batches.ContainsKey(id)) return id;
            // Pickup and replacement can assign a new GUID. A paid-for batch remains
            // recoverable on a station of the same type after the original goes away.
            string? oldest = null;
            foreach (var entry in batches)
            {
                if (entry.Value.StationId != installed.Station.Id ||
                    oldest != null && entry.Value.ReadyAt >= batches[oldest].ReadyAt ||
                    Reserved(entry.Key) || Locate(entry.Key, includeInactive: true) != null) continue;
                oldest = entry.Key;
            }
            return oldest;
        }

        internal static void Reset()
        {
            ResetCoop();
            foreach (var station in Stations.Values) station.Prompt?.Dispose();
            Stations.Clear();
            StationsById.Clear();
        }

        private sealed class Station
        {
            internal Station(string id, string name, string asset, int price)
            {
                Id = id;
                Name = name;
                Asset = asset;
                Price = price;
            }

            internal string Id { get; }
            internal string Name { get; }
            internal string Asset { get; }
            internal int Price { get; }
        }

        private sealed class InstalledStation
        {
            private static readonly string EmptyGuid = Guid.Empty.ToString();
            private readonly object _buildable;
            private string? _message;

            internal InstalledStation(GameObject target, object buildable, Station station)
            {
                Target = target;
                _buildable = buildable;
                Station = station;
            }

            internal GameObject Target { get; }
            internal Component? Buildable => _buildable as Component;
            internal Station Station { get; }
            internal string? FallbackId { get; set; }
            internal bool HasStationItem => Buildable is { } item && item != null && ItemId(item) == Station.Id;
            internal InteractionPrompt? Prompt { get; set; }
            internal float MessageUntil { get; set; }
            internal float NextRefresh { get; set; }
            internal string? Id
            {
                get
                {
                    string? id = GameBridge.GetMember(_buildable, "GUID")?.ToString();
                    if (FallbackId == null) return string.IsNullOrEmpty(id) || id == EmptyGuid ? null : id;
                    if (_guestDirectory == null || Buildable is not { } item || item == null)
                        return null;
                    return _guestDirectory.Confirms(FallbackId, Station.Id, id, CoopLink.NetworkId(item), ItemId(item))
                        ? FallbackId : null;
                }
            }

            internal void Show(string message, bool temporary = false, bool blocked = false, bool status = false)
            {
                var state = blocked ? InteractionPromptState.Invalid :
                    status || temporary ? InteractionPromptState.Label : InteractionPromptState.Default;
                if (Prompt?.State != state) Prompt?.SetState(state);
                if (_message != message) Prompt?.SetMessage(message);
                _message = message;
                if (temporary) MessageUntil = Time.unscaledTime + 2.5f;
            }
        }
    }
}
