using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Growing;
using S1API.Items;
using S1API.Logging;
using Schedule2.Assets;
using Schedule2.Core.Clinic;
using Schedule2.Core.Opioids;
using UnityEngine;
using Object = UnityEngine.Object;
using StorableItemDefinition = S1API.Items.Storable.StorableItemDefinition;

namespace Schedule2.Products
{
    internal static class PoppySeeds
    {
        private static readonly Log Logger = new Log("Schedule2.Poppies");
        private static readonly MethodInfo GetComponent = typeof(GameObject).GetMethods()
            .Single(method => method.Name == "GetComponent" && method.IsGenericMethodDefinition &&
                method.GetParameters().Length == 0);
        private static bool _harvestPatched;

        internal static void Register(IDictionary<string, StorableItemDefinition> items, StorableItemDefinition flower)
        {
            object? template = null;
            foreach (var variety in PoppyGarden.SeedVarieties)
            {
                var info = PoppyGarden.SeedInfo(variety);
                try
                {
                    if (ItemManager.IsItemRegistered(info.Id) &&
                        ItemManager.GetDefinition(info.Id) is StorableItemDefinition existing && NativeSeed(existing) != null)
                    {
                        items[info.Id] = existing;
                        ItemManager.PreserveRuntimeItem(existing);
                        continue;
                    }
                    template ??= Template() ?? throw new InvalidOperationException("Waiting for native seed prefabs.");
                    if (ItemManager.IsItemRegistered(info.Id) && !ItemManager.UnregisterItem(info.Id))
                        throw new InvalidOperationException("Could not upgrade legacy seed packet.");
                    var item = Build(variety, flower, template);
                    ItemManager.PreserveRuntimeItem(item);
                    items[info.Id] = item;
                    Logger.Msg($"Registered {info.Name} for native pots ({info.Minutes} minutes, {info.Yield} flowers).");
                }
                catch (Exception ex)
                {
                    Logger.Warning($"Could not register {info.Name} for pots: {ex.GetBaseException().Message}");
                }
            }
        }

        // ItemManager wraps native seeds as storable items. Recover the seed subtype
        // on both Mono and IL2CPP, where the wrapper can expose only its base type.
        private static object? NativeSeed(ItemDefinition definition)
        {
            var native = GameBridge.GetMember(definition, "S1ItemDefinition");
            var type = GameBridge.GetGameType("ScheduleOne.Growing.SeedDefinition");
            if (native == null || type == null) return null;
            if (type.IsInstanceOfType(native)) return native;
            var cast = native.GetType().GetMethods().FirstOrDefault(method => method.Name == "TryCast" &&
                method.IsGenericMethodDefinition && method.GetParameters().Length == 0);
            return cast?.MakeGenericMethod(type).Invoke(native, null);
        }

        private static object? Template()
        {
            var plantType = GameBridge.GetGameType("ScheduleOne.Growing.CocaPlant");
            if (plantType == null) return null;
            var getPlant = GetComponent.MakeGenericMethod(plantType);
            foreach (var item in ItemManager.GetAllItemDefinitions()
                         .Where(item => item.Category == ItemCategory.Growing &&
                             !item.ID.StartsWith("schedule2:", StringComparison.OrdinalIgnoreCase))
                         .OrderByDescending(item => item.ID.StartsWith("coca", StringComparison.OrdinalIgnoreCase)))
            {
                if (NativeSeed(item) is { } seed &&
                    GameBridge.GetMember(seed, "FunctionSeedPrefab") is Component &&
                    GameBridge.GetMember(seed, "PlantPrefab") is Component plant &&
                    getPlant.Invoke(plant.gameObject, null) is Component)
                    return seed;
            }
            return null;
        }

        private static StorableItemDefinition Build(PoppySeed variety, StorableItemDefinition flower, object template)
        {
            var info = PoppyGarden.SeedInfo(variety);
            string asset = info.Id.Substring("schedule2:".Length);
            string description = $"Plant in a pot at your property or in the clinic tray. " +
                $"Base growth {ClinicMemory.FormatRemaining(info.Minutes)}, yield {info.Yield} Poppy Flowers.";
            var seedSource = (Component)GameBridge.GetMember(template, "FunctionSeedPrefab")!;
            var plantSource = (Component)GameBridge.GetMember(template, "PlantPrefab")!;
            var plant = Object.Instantiate(plantSource.gameObject, OpioidConsumption.PrefabStorage);
            plant.name = info.Name + " Plant";
            plant.SetActive(true);
            SeedDefinition? definition = null;
            try
            {
                definition = SeedCreator.CreateSeed(info.Id, info.Name, description, 20, seedSource.gameObject, plant);
                var seed = GameBridge.GetMember(definition, "S1SeedDefinition") ??
                    throw new InvalidOperationException("Native seed definition unavailable.");
                var growth = GameBridge.GetMember(seed, "PlantPrefab") as Component ??
                    throw new InvalidOperationException("Native plant prefab unavailable.");
                if (definition.FunctionalSeedPrefab == null) throw new InvalidOperationException("No functional seed.");
                definition.LegalStatus = LegalStatus.Legal;
                definition.Icon = SupplyPresentation.LoadIcon(asset) ?? (Sprite)GameBridge.GetMember(template, "Icon")!;
                foreach (string field in new[] { "CustomItemUI", "StationItem", "UsableInFilters" })
                    if (GameBridge.GetMember(template, field) is { } value) Set(seed, field, value);
                SetEquippable(seed, template, info.Name);
                SetPacket(seed, template, asset);
                Set(growth, "SeedDefinition", seed);
                ConfigurePlant(growth, flower, variety);
                var item = ItemManager.GetDefinition(info.Id) as StorableItemDefinition ??
                    throw new InvalidOperationException("Native seed is not storable.");
                item.BasePurchasePrice = info.Price;
                item.ResellMultiplier = .5f;
                return item;
            }
            catch
            {
                if (definition != null) ItemManager.UnregisterItem(info.Id);
                Object.Destroy(plant);
                throw;
            }
        }

        private static void SetEquippable(object seed, object template, string name)
        {
            var source = GameBridge.GetMember(template, "Equippable") as Component ??
                throw new InvalidOperationException("The seed has no native equippable.");
            var equipType = GameBridge.GetGameType("ScheduleOne.Equipping.Equippable_Seed") ??
                GameBridge.GetGameType("ScheduleOne.Growing.Equippable_Seed") ??
                throw new TypeLoadException("Equippable_Seed");
            var view = Object.Instantiate(source.gameObject, OpioidConsumption.PrefabStorage);
            view.name = name + " Equippable";
            view.SetActive(true);
            var equip = GetComponent.MakeGenericMethod(equipType).Invoke(view, null) ??
                throw new InvalidOperationException("The seed has no sowing component.");
            // SowSeedTask receives the Seed property directly from the equipped prefab.
            Set(equip, "Seed", seed);
            Set(seed, "Equippable", equip);
        }

        private static void Set(object target, string name, object value)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            var type = target.GetType();
            if (type.GetProperty(name, flags) is { CanWrite: true } property)
                property.SetValue(target, value);
            else if (type.GetField(name, flags) is { } field)
                field.SetValue(target, value);
            else throw new MissingMemberException(type.FullName, name);
        }

        private static void ConfigurePlant(Component plant, StorableItemDefinition flower, PoppySeed variety)
        {
            var info = PoppyGarden.SeedInfo(variety);
            object output = GameBridge.GetMember(flower, "S1StorableItemDefinition") ??
                throw new InvalidOperationException("The Poppy Flower definition is unavailable.");
            Set(plant, "GrowthTime", info.Minutes);
            Set(plant, "BaseYieldQuantity", info.Yield);
            Set(plant, "HarvestTarget", "Poppy Flowers");
            // IL2CPP returns PlantPrefab through its base type. CocaPlant's harvestable
            // accepts any storable item and also supports native employee harvesting.
            var plantType = GameBridge.GetGameType("ScheduleOne.Growing.CocaPlant")!;
            var crop = GetComponent.MakeGenericMethod(plantType).Invoke(plant.gameObject, null) ??
                throw new InvalidOperationException("Native crop component unavailable.");
            var original = GameBridge.GetMember(crop, "Harvestable") as Component ??
                throw new InvalidOperationException("Native harvestable unavailable.");
            var target = Object.Instantiate(original.gameObject, OpioidConsumption.PrefabStorage);
            target.name = "Poppy Flower harvest target";
            target.SetActive(true);
            var harvestable = GetComponent.MakeGenericMethod(original.GetType()).Invoke(target, null)!;
            Set(harvestable, "Product", output);
            Set(harvestable, "ProductQuantity", 1);
            Set(crop, "Harvestable", harvestable);
            PatchHarvest(plantType);
            ApplyAppearance(plant, target, variety);
        }

        private static void PatchHarvest(Type plantType)
        {
            if (_harvestPatched) return;
            var original = AccessTools.DeclaredMethod(plantType, "GetHarvestedProduct", new[] { typeof(int) }) ??
                throw new MissingMethodException(plantType.FullName, "GetHarvestedProduct");
            var prefix = AccessTools.Method(typeof(PoppySeeds), nameof(HarvestFlowers)).MakeGenericMethod(original.ReturnType);
            new HarmonyLib.Harmony("schedule2.poppy-harvest").Patch(original, prefix: new HarmonyMethod(prefix));
            _harvestPatched = true;
        }

        // Bulk harvests ask the plant for an ItemInstance rather than using individual
        // click targets. Leave native crops alone and honor the game's calculated yield.
        private static bool HarvestFlowers<T>(object __instance, int __0, ref T __result) where T : class
        {
            if (GameBridge.GetMember(__instance, "SeedDefinition") is not { } seed ||
                GameBridge.GetMember(seed, "ID") is not string id ||
                !PoppyGarden.SeedVarieties.Any(variety => PoppyGarden.SeedInfo(variety).Id == id)) return true;
            var flower = OpioidRegistry.GetPrecursorDefinition(OpioidCatalog.PoppyFlowerId);
            if (flower == null || __0 <= 0 ||
                GameBridge.GetMember(flower.CreateInstance(__0), "S1ItemInstance") is not T result) return true;
            __result = result;
            return false;
        }

        private static void ApplyAppearance(Component plant, GameObject target, PoppySeed variety)
        {
            try
            {
                if (GameBridge.GetMember(plant, "GrowthStages") is not { } collection) return;
                var stages = Stages(collection).OfType<Component>().ToArray();
                if (stages.Length == 0 || stages.Any(stage => !stage.transform.IsChildOf(plant.transform)))
                    throw new InvalidOperationException("Growth stages are not part of the cloned plant.");
                // Attach meshes to the prefab stages, so native switching, saving and
                // harvesting own their lifetime. Never modify the donor's renderers.
                var old = stages.SelectMany(stage => GameBridge.ComponentsInHierarchy<Renderer>(stage.transform))
                    .Concat(GameBridge.ComponentsInHierarchy<Renderer>(target.transform)).ToArray();
                for (int i = 0; i < stages.Length; i++)
                {
                    var model = PoppyModel.Create(stages[i].transform, (int)variety);
                    model.SetGrowth(stages.Length == 1 ? 1 : (float)i / (stages.Length - 1));
                    if (i == stages.Length - 1) model.AttachHarvestFlower(target.transform);
                }
                foreach (var renderer in old) renderer.enabled = false;
            }
            catch (Exception ex)
            {
                Logger.Warning($"Using native growth visuals for {variety}: {ex.GetBaseException().Message}");
            }
        }

        private static void SetPacket(object seed, object template, string asset)
        {
            if (GameBridge.GetMember(template, "StoredItem") is not Component stored) return;
            var packet = SupplyPresentation.TryReplaceMesh(stored.gameObject, BundleLoader.LoadPrefab(asset));
            var model = packet == null ? null : GetComponent.MakeGenericMethod(stored.GetType()).Invoke(packet, null);
            Set(seed, "StoredItem", model ?? stored);
        }

        // The Mono build returns a CLR array. IL2CPP exposes a native array with
        // Length and an indexer, so it cannot be enumerated as a managed Array.
        private static IEnumerable<object> Stages(object collection)
        {
            if (collection is Array array)
            {
                foreach (var stage in array)
                    if (stage != null) yield return stage;
                yield break;
            }
            var indexer = collection.GetType().GetProperty("Item", new[] { typeof(int) });
            if (indexer == null || GameBridge.GetMember(collection, "Length") is not int length) yield break;
            for (int i = 0; i < length; i++)
                if (indexer.GetValue(collection, new object[] { i }) is { } stage) yield return stage;
        }
    }
}
