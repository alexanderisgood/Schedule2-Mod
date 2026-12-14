using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Items;
using S1API.Logging;
using S1API.Products;
using Schedule2.Clinic;
using Schedule2.Core.Lab;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Schedule2.Logistics;
using Schedule2.Market;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Products
{
    internal static partial class MixingStations
    {
        private const string Interface = "ScheduleOne.UI.Stations.MixingStationInterface";
        private const string Station = "ScheduleOne.ObjectScripts.MixingStation";
        private static readonly Log Logger = new Log("Schedule2.Mixing");
        private static bool _transferring;
        internal static bool Ready { get; private set; }

        internal static void Install()
        {
            var ui = GameBridge.GetGameType(Interface);
            var station = GameBridge.GetGameType(Station);
            var slot = GameBridge.GetGameType("ScheduleOne.ItemFramework.ItemSlot");
            if (ui == null || station == null || slot == null) return;

            var harmony = new HarmonyLib.Harmony("schedule2.mixing-station");
            try
            {
                BatchProducts.Register();
                Prefix(ui, "UpdatePreview", nameof(ShowPreview));
                harmony.Patch(Find(ui, "UpdateInstruction"),
                    prefix: new HarmonyMethod(typeof(MixingStations), nameof(PowderInstruction)),
                    postfix: new HarmonyMethod(typeof(MixingStations), nameof(RefreshInstruction)));
                Prefix(ui, "UpdateBeginButton", nameof(UpdateBeginButton));
                Prefix(ui, "BeginButtonPressed", nameof(Begin));
                Prefix(station, "CanStartMix", nameof(CanStartNativeMix));
                Prefix(station, "CanBeDestroyed", nameof(CanRemove));
                Prefix(slot, "DoesItemMatchHardFilters", nameof(MixerInput));
                harmony.Patch(Find(station, "OnMinPass"), postfix: new HarmonyMethod(typeof(MixingStations), nameof(Finish)));
                Ready = true;
                InstallBrickPress(harmony);
                // Sleep and time skips can go straight to OnTimePass. A duplicate
                // callback at the same game minute cannot advance a batch twice.
                if (AccessTools.Method(station, "OnTimePass", new[] { typeof(int) }) is { } skip)
                    harmony.Patch(skip, postfix: new HarmonyMethod(typeof(MixingStations), nameof(Finish)));
                Logger.Msg("Cuts and blends attached to the game's Mixing Station.");
            }
            catch (Exception error)
            {
                ClinicUI.ReportFailure("Mixing Station integration", error);
            }

            void Prefix(Type type, string original, string replacement) => harmony.Patch(Find(type, original),
                prefix: new HarmonyMethod(typeof(MixingStations), replacement));
        }

        private static MethodInfo Find(Type type, string name) => AccessTools.Method(type, name) ??
            throw new MissingMethodException(type.FullName, name);

        private static bool MixerInput(object __instance, object __0, ref bool __result)
        {
            if (!Ready || __0 == null || GameBridge.GetMember(__0, "ID") is not string id) return true;
            if (id.StartsWith(PillBatches.Prefix, StringComparison.Ordinal))
            {
                if (_brickReady && BrickInput(__instance))
                {
                    __result = PillBatches.Packet(id) != null && !Packaged(__0);
                    return false;
                }
                // A guest can be at the station while the host has no UI open.
                // Keep storage, output slots and all unrelated item filters intact.
                var owner = GameBridge.GetMember(__instance, "SlotOwner");
                if (owner != null && GameBridge.GetGameType(Station) is { } type)
                    owner = DispatchNative.Cast(owner, type);
                else owner = null;
                if (owner == null && GameBridge.NativeSingleton(Interface) is { } screen)
                    owner = GameBridge.GetMember(screen, "Station");
                if (owner == null) return true;
                if (GameBridge.GetMember(owner, "ProductSlot") is { } first && SameSlot(first, __instance))
                    __result = PillBatches.Remixable(id) != null && !Packaged(__0);
                else if (GameBridge.GetMember(owner, "MixerSlot") is { } second && SameSlot(second, __instance))
                    __result = false;
                else return true;
                return false;
            }
            // This prefix runs for every inventory slot. Only the viewed mixer
            // can accept a non-packet override, so skip registry and packaging
            // lookups for ordinary storage and transfer probes.
            var ui = GameBridge.NativeSingleton(Interface);
            if (ui == null || GameBridge.GetMember(ui, "Station") is not { } station ||
                GameBridge.GetMember(station, "MixerSlot") is not { } mixer || !SameSlot(mixer, __instance)) return true;
            if (!IsSpecial(id) || Packaged(__0)) return true;
            __result = true;
            return false;
        }

        internal static bool SameSlot(object a, object b) => ReferenceEquals(a, b) || a.Equals(b) ||
            GameBridge.GetMember(a, "Pointer") is IntPtr address && address != IntPtr.Zero &&
            GameBridge.GetMember(b, "Pointer") is IntPtr other && other == address;

        private static bool IsSpecial(string id) => id == OpioidCatalog.CuttingAgentId || BatchProducts.CanMix(id);

        // A slot returns the base ItemInstance wrapper even for packaged products.
        private static object ProductItem(object item) =>
            GameBridge.GetGameType("ScheduleOne.Product.ProductItemInstance") is { } type
                ? DispatchNative.Cast(item, type) ?? item : item;

        internal static bool Packaged(object item) => GameBridge.GetMember(ProductItem(item), "AppliedPackaging")
            is UnityEngine.Object wrapping && wrapping != null;

        private static bool CanStartNativeMix(object __instance, ref bool __result)
        {
            if (!Ready || !SpecialInput(__instance) && CurrentJob(__instance) == null) return true;
            // The special recipe uses the same inventory but has its own yield and output ID.
            __result = false;
            return false;
        }

        private static bool CanRemove(object __instance, ref bool __result)
        {
            if (!Ready || CurrentJob(__instance) == null) return true;
            __result = false;
            return false;
        }

        private static string? SlotId(object station, string name) =>
            GameBridge.GetMember(station, name) is { } slot && GameBridge.GetMember(slot, "ItemInstance") is { } item
                ? GameBridge.GetMember(item, "ID") as string : null;

        private static bool SpecialInput(object station)
        {
            var source = SlotId(station, "ProductSlot");
            // A packet isn't a native ProductItemInstance, even with the other slot empty.
            if (source?.StartsWith(PillBatches.Prefix, StringComparison.Ordinal) == true) return true;
            return SlotId(station, "MixerSlot") is { } id && (IsSpecial(id) ||
                source != null && BatchProducts.Primary(source) is { } primary &&
                (primary == LabProducts.Mdma || PillBatches.UnpressedName(primary) != null));
        }

        private static string PressHint(BatchProducts.Recipe recipe) =>
            recipe.Descriptor.Composition.Primary == LabProducts.TwoCb
                ? "Mix again, press tablets or make a brick" : "Use the Pill Press or Brick Press";

        private static bool PowderInstruction(object __instance)
        {
            if (!Ready || GameBridge.GetMember(__instance, "Station") is not { } station ||
                SlotId(station, "ProductSlot")?.StartsWith(PillBatches.Prefix, StringComparison.Ordinal) != true)
                return true;
            // The game's instruction checks assume that slot one holds a product.
            SetText(__instance, "InstructionLabel", SlotId(station, "OutputSlot") != null
                ? "Clear the output slot" : "Add a mixing ingredient or take the batch to a press");
            return false;
        }

        private static bool ShowPreview(object __instance)
        {
            if (!Ready || GameBridge.GetMember(__instance, "Station") is not { } station) return true;
            try
            {
                WatchStation(station);
                if (CurrentJob(station) is { } active)
                {
                    var output = ItemManager.GetDefinition(active.ProductId);
                    SetText(__instance, "PreviewLabel", $"{active.Quantity} × {output?.Name ?? "Mixed batch"}");
                    if (output?.Icon != null && GameBridge.GetMember(__instance, "PreviewIcon") is Image current)
                    {
                        current.sprite = output.Icon;
                        current.enabled = true;
                    }
                    SetText(__instance, "PreviewPropertiesLabel", active.MinutesLeft is > 0
                        ? $"Mixing · {active.MinutesLeft} min left" : "Clear the output slot to collect");
                    return false;
                }
                if (!SpecialInput(station)) return true;
                if (ReadPlan(station) is not { } plan)
                {
                    SetText(__instance, "PreviewLabel", InvalidPair(station) ?? "Add an unpackaged product");
                    SetText(__instance, "PreviewPropertiesLabel", "");
                    if (GameBridge.GetMember(__instance, "PreviewIcon") is Image empty) empty.enabled = false;
                    return false;
                }

                string? unpressed = plan.Recipe.UnpressedName;
                string label = unpressed == null ? plan.Recipe.Descriptor.Name : $"{unpressed} Mix";
                var batch = plan.Recipe.Descriptor.Composition;
                string composition = BatchProducts.Describe(batch);
                if (batch.Substances.Count > 1 && batch.Cuts == 0)
                    composition += $"\n{BlendRecipe.CompatibilityFor(batch)} compatibility";
                SetText(__instance, "PreviewLabel", $"{plan.OutputUnits} × {label}");
                // The instruction above the slots already says how to finish a
                // powder. Repeating it here draws the last line over Begin.
                SetText(__instance, "PreviewPropertiesLabel", composition);
                if (GameBridge.GetMember(__instance, "PreviewIcon") is Image icon)
                {
                    var powder = unpressed == null ? null : PillBatches.PowderIcon(batch.Primary);
                    var hybrid = BlendRecipe.SpecialName(batch) is { } name ? HybridArt.Icon(name) : null;
                    var accent = Core.Effects.EffectPlan.FromBatch(plan.Recipe.Descriptor.Composition);
                    icon.sprite = powder ?? hybrid ?? (accent == null ? null : ItemManager.GetDefinition(accent.Value.Main.Id)?.Icon)
                        ?? plan.Source.Icon;
                    icon.enabled = icon.sprite != null;
                }
                return false;
            }
            catch (Exception error)
            {
                ClinicUI.ReportFailure("Mixing Station preview", error);
                return false;
            }
        }

        private static void RefreshInstruction(object __instance)
        {
            if (!Ready || GameBridge.GetMember(__instance, "Station") is not { } station) return;
            try
            {
                if (CurrentJob(station) is { } active)
                {
                    int remaining = active.MinutesLeft ?? 0;
                    SetText(__instance, "InstructionLabel", remaining > 0
                        ? $"Mixing {active.Quantity} {(active.Quantity == 1 ? "unit" : "units")} · {remaining} min left"
                        : "Clear the output slot to collect the batch");
                    return;
                }
                if (!SpecialInput(station) ||
                    GameBridge.GetMember(station, "OutputSlot") is { } output && Quantity(output) > 0 ||
                    ReadPlan(station) is not { } plan) return;

                string kind = GameBridge.GetMember(plan.Ingredient, "ID") as string == OpioidCatalog.CuttingAgentId
                    ? "Cut" : plan.Recipe.Yield == BlendRecipe.OutputPerPair ? "Hybrid" : "Mix";
                string detail = plan.Recipe.UnpressedName == null
                    ? $"Package for sale · ${plan.Recipe.Descriptor.Price:0} each" : PressHint(plan.Recipe);
                SetText(__instance, "InstructionLabel",
                    $"{kind} · {plan.InputUnits} + {plan.InputUnits} → {plan.OutputUnits} · {detail}");
            }
            catch (Exception error) { ClinicUI.ReportFailure("Mixing Station status", error); }
        }

        private static string? InvalidPair(object station)
        {
            if (SlotId(station, "ProductSlot") is { } packet && packet.StartsWith(PillBatches.Prefix, StringComparison.Ordinal))
            {
                if (PillBatches.Remixable(packet) == null) return "Check the unpressed batch";
                if (SlotId(station, "MixerSlot") is not { } otherId) return "Add a mixing ingredient";
                return ItemManager.GetDefinition(otherId) is ProductDefinition
                    ? "Press first for product blends" : "Try a different mixing ingredient";
            }
            if (GameBridge.GetMember(station, "ProductSlot") is not { } first ||
                GameBridge.GetMember(station, "MixerSlot") is not { } other ||
                GameBridge.GetMember(first, "ItemInstance") is not { } a ||
                GameBridge.GetMember(other, "ItemInstance") is not { } b ||
                GameBridge.GetMember(a, "ID") is not string id || GameBridge.GetMember(b, "ID") is not string addon ||
                BatchProducts.Composition(id) is not { } source || BatchProducts.Composition(addon) is not { } mix) return null;
            if (source.Substances.Keys.Union(mix.Substances.Keys).Count() > 3) return "Up to three product types";
            if (source.Matches(mix) || source.Substances.Keys.Union(mix.Substances.Keys).Count() == 1)
                return "Choose two different products";
            return null;
        }

        private static bool UpdateBeginButton(object __instance)
        {
            if (!Ready || GameBridge.GetMember(__instance, "Station") is not { } station ||
                !SpecialInput(station) && CurrentJob(station) == null) return true;

            bool waiting = Pending(station);
            if (GameBridge.GetMember(__instance, "BeginButton") is Button button)
                button.interactable = !_transferring && !waiting && ClinicModule.Ready && CurrentJob(station) == null &&
                    GameBridge.GetMember(station, "CurrentMixOperation") == null && ReadPlan(station) != null;
            SetText(__instance, "IngredientProblemLabel", waiting ? "Waiting for the host…" : StationError(station));
            return false;
        }

        private static bool Begin(object __instance)
        {
            if (!Ready || GameBridge.GetMember(__instance, "Station") is not { } station ||
                !SpecialInput(station) && CurrentJob(station) == null) return true;
            if (!ClinicModule.Ready || _transferring || Pending(station) || CurrentJob(station) != null ||
                GameBridge.GetMember(station, "CurrentMixOperation") != null) return false;

            try
            {
                if (StationId(station) is not { } key || ReadPlan(station) is not { } plan) return false;
                if (!GameBridge.IsHost)
                {
                    RequestStart(key, Inputs(plan));
                    UpdateBeginButton(__instance);
                    return false;
                }
                string error = StartJob(station, key, plan);
                SetText(__instance, "IngredientProblemLabel", error);
                ShowPreview(__instance);
                RefreshInstruction(__instance);
            }
            catch (Exception error)
            {
                ClinicUI.ReportFailure("Starting a cut or blend", error);
            }
            return false;
        }

        // Players and Chemists share one transaction. Only the host reads
        // the live slots, computes yield, debits ingredients and creates output.
        private static string StartJob(object station, string key, Plan plan)
        {
            if (!GameBridge.IsHost || !Ready || !ClinicModule.Ready || _transferring ||
                MarketSaveData.MixerJobs is not { } jobs || jobs.ContainsKey(key) ||
                GameBridge.GetMember(station, "CurrentMixOperation") != null)
                return "The station is busy.";
            if (GameBridge.GetMember(plan.ProductSlot, "IsRemovalLocked") is true ||
                GameBridge.GetMember(plan.MixerSlot, "IsRemovalLocked") is true)
                return "Wait for the station to release the ingredients.";
            ItemDefinition? output = plan.Recipe.UnpressedName == null
                ? BatchProducts.Create(plan.Recipe.Descriptor) : PillBatches.CreateUnpressed(plan.Recipe);
            if (output == null || output.ID == plan.Source.ID || output.ID == GameBridge.GetMember(plan.Ingredient, "ID") as string)
                return "This recipe needs a distinct output. Check the ingredients.";
            if (GameBridge.GetMember(station, "OutputSlot") is not { } slot || !Fits(slot, output, plan.OutputUnits))
                return "Clear the output slot first.";

            int sourceLeft = Quantity(plan.ProductSlot) - plan.InputUnits;
            string ingredientId = (string)GameBridge.GetMember(plan.Ingredient, "ID")!;
            int mixerLeft = Quantity(plan.MixerSlot) - plan.InputUnits;
            var leftoverSource = Copy(plan.Product, sourceLeft);
            var leftoverMixer = Copy(plan.Ingredient, mixerLeft);
            int minutes = MixDuration(station, plan.InputUnits);
            var job = new Job { ProductId = output.ID, Quantity = plan.OutputUnits,
                ReadyAt = MixerClock.Deadline(ClinicModule.Now, minutes), MinutesLeft = minutes,
                Descriptor = Newtonsoft.Json.JsonConvert.SerializeObject(plan.Recipe.Descriptor, Newtonsoft.Json.Formatting.None) };
            jobs.Add(key, job);
            _transferring = true;
            try
            {
                SetItem(plan.ProductSlot, leftoverSource);
                SetItem(plan.MixerSlot, leftoverMixer);
                if (!Matches(plan.ProductSlot, plan.Source.ID, sourceLeft) ||
                    !Matches(plan.MixerSlot, ingredientId, mixerLeft))
                    throw new InvalidOperationException("The mixing station refused an input change.");
            }
            catch
            {
                jobs.Remove(key);
                try { SetItem(plan.ProductSlot, plan.Product); }
                finally { SetItem(plan.MixerSlot, plan.Ingredient); }
                throw;
            }
            finally { _transferring = false; }
            bool press = plan.Recipe.UnpressedName != null;
            string finalId = press ? BatchTransfer.DescriptorId(BatchTransfer.Prefix, job.Descriptor!) : output.ID;
            ProductRecipes.Record(finalId, plan.Source.ID, ingredientId, plan.Recipe.Yield, press);
            NotifyGuests(key, job);
            if (press) Replicate(plan.ProductSlot, plan.MixerSlot);
            return "";
        }

        private static void Finish(object __instance)
        {
            // Every placed mixer gets OnMinPass, including idle stations.
            if (!Ready || !ClinicModule.Ready || _transferring || MarketSaveData.MixerJobs is not { Count: > 0 } ||
                !GameBridge.IsHost || CurrentJob(__instance) is not { } job) return;
            object? ui = GameBridge.NativeSingleton(Interface);
            if (ui == null || GameBridge.GetMember(ui, "Station") is not { } viewed || !SameSlot(viewed, __instance))
                ui = null;
            if (ui != null)
            {
                RefreshInstruction(ui);
                ShowPreview(ui);
            }
            if (job.MinutesLeft != 0 ||
                StationId(__instance) is not { } key || MarketSaveData.MixerJobs is not { } jobs ||
                GameBridge.GetMember(__instance, "OutputSlot") is not { } slot) return;
            try
            {
                // An in-flight packet can load before its saved item definition.
                // Rebuild only from the matching hash-checked recipe, with no
                // second input transaction.
                var output = ItemManager.GetDefinition(job.ProductId);
                bool powder = job.ProductId.StartsWith(PillBatches.Prefix, StringComparison.Ordinal);
                if (powder && (output == null || PillBatches.Packet(job.ProductId) == null) &&
                    job.Descriptor != null && BatchProducts.RestoreFromHost(job.ProductId, job.Descriptor))
                    output = ItemManager.GetDefinition(job.ProductId);
                if (output == null || powder && PillBatches.Packet(job.ProductId) == null ||
                    !Fits(slot, output, job.Quantity)) return;
                _transferring = true;
                int total = Quantity(slot) + job.Quantity;
                var product = Native(output.CreateInstance(total));
                if (GameBridge.GetMember(product, "ID") as string != job.ProductId) return;
                var before = GameBridge.GetMember(slot, "ItemInstance");
                SetItem(slot, product);
                if (!Matches(slot, job.ProductId, total))
                {
                    SetItem(slot, before);
                    return;
                }
                jobs.Remove(key);
                NotifyGuests(key, null);
                if (powder) Replicate(slot);
                if (output is CustomProductDefinition custom && !WeedCuts.Labels.Hidden(output.ID) &&
                    !ProductManager.DiscoveredProducts.Any(item => item.ID == output.ID))
                    custom.Discover();
                if (ui != null)
                    AccessTools.Method(ui.GetType(), "StationContentsChanged")?.Invoke(ui, null);
            }
            catch (Exception error) { ClinicUI.ReportFailure("Collecting a cut or blend", error); }
            finally { _transferring = false; }
        }

        private static int Quantity(object slot) => GameBridge.GetMember(slot, "Quantity") is int quantity ? quantity : 0;

        private static object? Copy(object item, int quantity) => quantity <= 0 ? null :
            Find(item.GetType(), "GetCopy").Invoke(item, new object[] { quantity }) ??
            throw new InvalidOperationException("The station could not copy the input stack.");

        private static object Native(ItemInstance item) => AccessTools.Field(typeof(ItemInstance), "S1ItemInstance")?.GetValue(item) ??
            throw new InvalidOperationException("The station could not create its output stack.");

        private static void SetItem(object slot, object? item) => Find(slot.GetType(), "SetStoredItem").Invoke(slot, new[] { item, (object)true });

        private static bool Matches(object slot, string id, int count) =>
            Quantity(slot) == count && (count == 0 || GameBridge.GetMember(slot, "ItemInstance") is { } item &&
                GameBridge.GetMember(item, "ID") as string == id);

        private static bool Fits(object slot, ItemDefinition output, int count)
        {
            // Similar properties or borrowed visuals do not make two products stackable.
            if (count < 1 || !Matches(slot, output.ID, Quantity(slot))) return false;
            var sample = Native(output.CreateInstance(count));
            return GameBridge.GetMember(sample, "ID") as string == output.ID &&
                Find(slot.GetType(), "GetCapacityForItem").Invoke(slot, new[] { sample, (object)true }) is int space && space >= count;
        }

        private static string? StationId(object station)
        {
            var value = GameBridge.GetMember(station, "GUID");
            if (value is Guid guid) return guid != Guid.Empty ? guid.ToString() : null;
            return Guid.TryParse(value?.ToString(), out var id) && id != Guid.Empty ? id.ToString() : null;
        }

        private static int MixDuration(object station, int pairs) =>
            MixerClock.Duration(pairs, GameBridge.GetMember(station, "MixTimePerItem") is int time ? time : 5);

        private static Job? CurrentJob(object station)
        {
            var jobs = GameBridge.IsHost ? MarketSaveData.MixerJobs : GuestJobs;
            if (jobs is not { Count: > 0 } || StationId(station) is not { } key ||
                !jobs.TryGetValue(key, out var job)) return null;
            if (ClinicModule.Ready)
            {
                // Old saves only have a deadline and output quantity. Output
                // count bounds the input pairs even for a double-yield cut.
                int now = ClinicModule.Now;
                int limit = job.MinutesLeft == null ? MixDuration(station, job.Quantity) : MixerClock.Duration(job.Quantity, 5);
                int left = MixerClock.Remaining(now, job.ReadyAt, limit, job.MinutesLeft);
                if ((long)job.ReadyAt - now > left)
                    job.ReadyAt = MixerClock.Deadline(now, left);
                job.MinutesLeft = left;
            }
            return job;
        }

        private static Plan? ReadPlan(object station)
        {
            if (GameBridge.GetMember(station, "ProductSlot") is not { } productSlot ||
                GameBridge.GetMember(station, "MixerSlot") is not { } mixerSlot ||
                GameBridge.GetMember(productSlot, "ItemInstance") is not { } product || Packaged(product) ||
                GameBridge.GetMember(mixerSlot, "ItemInstance") is not { } ingredient || Packaged(ingredient) ||
                GameBridge.GetMember(product, "ID") is not string sourceId ||
                GameBridge.GetMember(ingredient, "ID") is not string ingredientId ||
                ItemManager.GetDefinition(sourceId) is not { } source ||
                source is not ProductDefinition && PillBatches.Remixable(sourceId) == null) return null;
            int units = Math.Min(Quantity(productSlot), Quantity(mixerSlot));
            if (GameBridge.GetMember(station, "MaxMixQuantity") is int maximum && maximum > 0) units = Math.Min(units, maximum);
            if (SameSlot(productSlot, mixerSlot)) return null;
            product = ProductItem(product);
            ingredient = ProductItem(ingredient);
            var quality = (Quality)Convert.ToInt32(GameBridge.GetMember(product, "Quality") ?? (int)Quality.Standard);
            if (ItemManager.GetDefinition(ingredientId) is ProductDefinition &&
                GameBridge.GetMember(ingredient, "Quality") is { } otherGrade)
                quality = (Quality)Math.Min((int)quality, Convert.ToInt32(otherGrade));
            var recipe = units > 0 ? BatchProducts.Preview(source, ingredientId, quality) : null;
            if (recipe == null) return null;
            int limit = recipe.UnpressedName == null ? source.StackLimit : PillBatches.StackLimit;
            units = Math.Min(units, Math.Min(PillBatches.StackLimit, limit) / recipe.Yield);
            if (units < 1) return null;
            return new Plan(source, productSlot, mixerSlot, product, ingredient, units, recipe);
        }

        private static void SetText(object ui, string member, string text)
        {
            if (GameBridge.GetMember(ui, member) is Component label && label != null)
            {
                AccessTools.Property(label.GetType(), "text")?.SetValue(label, text);
                label.gameObject.SetActive(text.Length != 0);
            }
        }

        internal sealed class Job
        {
            public string ProductId { get; set; } = "";
            public int Quantity { get; set; }
            public int ReadyAt { get; set; }
            public int? MinutesLeft { get; set; }
            public string? Descriptor { get; set; }
        }

        private sealed class Plan
        {
            internal Plan(ItemDefinition source, object productSlot, object mixerSlot, object product,
                object ingredient, int inputUnits, BatchProducts.Recipe recipe)
            {
                Source = source;
                ProductSlot = productSlot;
                MixerSlot = mixerSlot;
                Product = product;
                Ingredient = ingredient;
                InputUnits = inputUnits;
                Recipe = recipe;
            }

            internal ItemDefinition Source { get; }
            internal object ProductSlot { get; }
            internal object MixerSlot { get; }
            internal object Product { get; }
            internal object Ingredient { get; }
            internal int InputUnits { get; }
            internal BatchProducts.Recipe Recipe { get; }
            internal int OutputUnits => InputUnits * Recipe.Yield;
        }
    }
}
