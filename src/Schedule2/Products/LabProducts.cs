using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Items;
using S1API.Leveling;
using S1API.Logging;
using S1API.Products;
using S1API.GameTime;
using S1API.Stations;
using Schedule2.Assets;
using Schedule2.Clinic;
using Schedule2.Core.Effects;
using Schedule2.Core.Lab;
using Schedule2.Core.Market;
using Schedule2.Core.Performance;
using Schedule2.Logistics;
using UnityEngine;
using ItemCreator = S1API.Items.Storable.ItemCreator;
using StorableItemDefinition = S1API.Items.Storable.StorableItemDefinition;

namespace Schedule2.Products
{
    internal static class LabProducts
    {
        internal const string Lsd = ProductEffect.Lsd;
        internal const string TwoCb = ProductEffect.TwoCb;
        internal const string Ecstasy = ProductEffect.Ecstasy;
        internal const string Mdma = ProductEffect.Mdma;
        internal const string Cartridge = LabRecipe.Cartridge;
        private const string PulseBase = LabRecipe.PulseBase;
        private const string CoolingBlend = "schedule2:cooling_blend";
        internal const string KindId = "schedule2:psychedelics";
        private const string Provider = "schedule2:psychedelic_product";
        private static readonly Log Logger = new Log("Schedule2.Lab");
        private static readonly Dictionary<string, GameObject> Gestures = new();
        private static readonly HashSet<string> Presentations = new(StringComparer.OrdinalIgnoreCase);
        private static readonly FieldInfo? NativeItem = AccessTools.Field(typeof(ItemInstance), "S1ItemInstance");
        private static readonly Spec[] Products =
        {
            new Spec(Lsd, LabRecipe.Lsd.Name, "lsd_blotter", .04f, $"Print at the Blotter Station from {RequiredRank(LabRecipe.Lsd)}."),
            new Spec(TwoCb, LabRecipe.TwoCb.Name, "two_cb", .11f, $"Press Pulse Base at the Pill Press from {RequiredRank(LabRecipe.TwoCb)}."),
            new Spec(Ecstasy, "Ecstasy", "ecstasy", .24f, "An MDMA tablet from the Pill Press."),
            new Spec(Mdma, "Unpressed MDMA", MdmaRock.Asset, .24f, "Loose MDMA crystals. Package for sale or take to the Pill Press.")
        };
        private static ProductKind? _kind;
        private static ChemistryStationRecipe? _mdmaRecipe;
        private static bool _metadataRegistered;
        private static bool _readDiscoveries, _mdmaKnown, _twoCbKnown;

        internal static string? HeldProduct(string? itemId, string? visualName) =>
            Products.FirstOrDefault(spec => string.Equals(spec.Id, itemId, StringComparison.OrdinalIgnoreCase) ||
                visualName?.StartsWith(spec.Asset, StringComparison.OrdinalIgnoreCase) == true)?.Id;

        internal static void Initialize()
        {
            _kind ??= new ProductKindBuilder(KindId).WithCompatibilityDrugType(DrugType.MDMA).Build();
            new ProductMixingProfileBuilder(_kind)
                .WithMixerMap(ProductMixingMap.Methamphetamine)
                .WithOutputFactoryCompatibility("schedule2:psychedelic_mix", 1)
                .WithOutputFactory(BuildMix).Build();
            CustomProductSaveProviderRegistry.Register(new LabSaveProvider());
            TimeManager.OnTick += DiscoverCarriedProduct;
            PatchLegacyMdma();
            ProductPackaging.Install();
        }

        private static void PatchLegacyMdma()
        {
            var item = GameBridge.GetGameType("ScheduleOne.ItemFramework.ItemInstance");
            var slot = GameBridge.GetGameType("ScheduleOne.ItemFramework.ItemSlot");
            var nativeProduct = GameBridge.GetGameType("ScheduleOne.Product.ProductItemInstance");
            if (item == null || slot == null || nativeProduct == null ||
                AccessTools.Method(slot, "SetStoredItem", new[] { item, typeof(bool) }) is not { } store) return;
            try
            {
                var prefix = AccessTools.Method(typeof(LabProducts), nameof(UpgradeLegacyMdma)).MakeGenericMethod(item);
                new HarmonyLib.Harmony("schedule2.lab-save-upgrade").Patch(store, prefix: new HarmonyMethod(prefix));
            }
            catch (Exception error)
            {
                Logger.Warning($"Could not attach the MDMA save upgrade: {error.GetBaseException().Message}");
            }
        }

        private static void UpgradeLegacyMdma<T>(ref T __0) where T : class
        {
            if (__0 == null) return;
            try
            {
                if (GameBridge.GetMember(__0, "ID") is not string id || id != Mdma ||
                    GameBridge.GetMember(__0, "Quantity") is not int quantity || quantity < 1 ||
                    ItemManager.GetDefinition(Mdma) is not CustomProductDefinition mdma ||
                    GameBridge.GetGameType("ScheduleOne.Product.ProductItemInstance") is not { } productType) return;
                if (DispatchNative.Cast(__0, productType) != null) return;
                if (NativeItem?.GetValue(mdma.CreateInstance(quantity)) is T upgraded) __0 = upgraded;
            }
            catch (Exception error)
            {
                UI.ClinicUI.ReportFailure("Upgrading an older MDMA stack", error);
            }
        }

        private static ProductMixingOutputDefinition BuildMix(ProductMixingOutput output)
        {
            var spec = FindSpec(output.SourceProductId, ItemManager.GetDefinition(output.SourceProductId)?.Name);
            if (spec == null)
                return new ProductMixingOutputDefinition(output.MixName, output.SourceKind, Math.Clamp(output.SourcePrice, 1f, 300f));

            RegisterPresentation(spec, output.OutputId);
            return new ProductMixingOutputDefinition($"{spec.Name} · {output.MixName}", output.SourceKind,
                spec.Prices.WithEffects(output.CalculateNativeValue(spec.Price)));
        }

        private static Spec? FindSpec(string id, string? name) => Products.FirstOrDefault(spec => spec.Id == id ||
            name?.StartsWith(spec.Name + " · ", StringComparison.Ordinal) == true);

        internal static string? SubstanceId(ProductDefinition product) =>
            product is CustomProductDefinition custom && custom.ProductKind.Id == KindId
                ? FindSpec(product.ID, product.Name)?.Id : null;

        internal static void RefreshMarketValues()
        {
            foreach (var product in ItemManager.GetAllItemDefinitions().OfType<CustomProductDefinition>())
            {
                if (product.ProductKind.Id != KindId || FindSpec(product.ID, product.Name) is not { } spec) continue;
                var band = spec.Prices;
                bool original = product.ID == spec.Id;
                float price = original ? band.Base : Math.Clamp(product.BasePrice, 1f, band.Maximum);
                NativeProductPrices.Apply(product, price, band.Maximum, original ? band.Previous : null);
            }
        }

        internal static void CopyPresentation(string substance, string outputId)
        {
            if (FindSpec(substance, null) is { } spec) RegisterPresentation(spec, outputId, useBatchStrength: true);
        }

        internal static void RestoreMix(string id, string name)
        {
            if (FindSpec(id, name) is { } spec) RegisterPresentation(spec, id);
        }

        // Retain the original product's world model but give the new blend
        // the second ingredient's icon instead of another plain weed stack.
        internal static void CopyBlendIcon(string substance, string outputId)
        {
            if (Presentations.Contains(outputId) || FindSpec(substance, null) is not { } spec) return;
            var profile = new ProductPresentationProfileBuilder()
                .WithIcon(spec.Icon).Build();
            ProductPresentationProfileRegistry.RegisterForProduct("schedule2", outputId, profile);
            Presentations.Add(outputId);
        }

        // S1API wraps every entry in DiscoveredProducts on each read. Remember
        // only confirmed discoveries for this save, never a pending request.
        private static void ReadDiscoveries()
        {
            foreach (var definition in ProductManager.DiscoveredProducts)
            {
                string id = definition.ID;
                if (id == Mdma) _mdmaKnown = true;
                else if (id == TwoCb) _twoCbKnown = true;
                if (_mdmaKnown && _twoCbKnown) break;
            }
            _readDiscoveries = true;
        }

        private static void DiscoverCarriedProduct()
        {
            using var timing = FrameTiming.Measure(FrameArea.Discovery);
            if (_mdmaKnown && _twoCbKnown || LabSaveData.Batches == null || !GameBridge.IsHost) return;
            bool first = !_readDiscoveries;
            if (first) ReadDiscoveries();
            bool checkTwoCb = !_twoCbKnown && LabRecipe.TwoCb.Available(ClinicModule.Rank);
            if (_mdmaKnown && !checkTwoCb) return;
            bool hasMdma = false, hasTwoCb = false;
            foreach (var (_, id) in GameBridge.CarriedItems())
            {
                if (id == Mdma && !_mdmaKnown) hasMdma = true;
                if (id == TwoCb && checkTwoCb) hasTwoCb = true;
                if ((hasMdma || _mdmaKnown) && (hasTwoCb || !checkTwoCb)) break;
            }
            if (!hasMdma && !hasTwoCb) return;
            if (!first) ReadDiscoveries();
            if (hasMdma && !_mdmaKnown && ItemManager.GetDefinition(Mdma) is CustomProductDefinition mdma)
                mdma.Discover();
            if (hasTwoCb && !_twoCbKnown && ItemManager.GetDefinition(TwoCb) is CustomProductDefinition twoCb)
                twoCb.Discover();
        }

        internal static void Register()
        {
            _readDiscoveries = _mdmaKnown = _twoCbKnown = false;
            if (SupplyPresentation.LoadIcon("lsd_blotter") is not { } kindIcon) return;
            _kind ??= new ProductKindBuilder(KindId).WithCompatibilityDrugType(DrugType.MDMA).Build();
            if (!_metadataRegistered)
            {
                new ProductKindMetadataBuilder(_kind).WithDisplayName("Psychedelics")
                    .WithColor(new Color(.27f, .46f, .63f)).WithIcon(kindIcon).WithSortOrder(46)
                    .WithSearchAliases("lsd", "2c-b", "ecstasy", "mdma").WithProductManagerVisibility(true).Build();
                _metadataRegistered = true;
            }

            foreach (var spec in Products)
            {
                try
                {
                    // Joining can restore the definition before our local profiles.
                    RegisterPresentation(spec);
                    if (ItemManager.GetDefinition(spec.Id) is not CustomProductDefinition)
                        ItemManager.EnsureItemRegistered(BuilderFor(spec).Build());
                }
                catch (Exception error)
                {
                    Logger.Warning($"Could not register {spec.Name}: {error.GetBaseException().Message}");
                }
            }
            foreach (var mix in ItemManager.GetAllItemDefinitions().OfType<CustomProductDefinition>())
                if (mix.ProductKind.Id == KindId && FindSpec(mix.ID, mix.Name) is { } spec)
                    RegisterPresentation(spec, mix.ID);
            RegisterIngredient(Cartridge, "Blotter Cartridge", "blotter_cartridge", 145,
                "A sealed cartridge for the Blotter Station.");
            RegisterIngredient(PulseBase, "Pulse Base", "pulse_base", 78,
                $"Use at the Chemistry Station or select it at the Pill Press for {LabRecipe.TwoCb.Yield} × 2C-B ({RequiredRank(LabRecipe.TwoCb)}).", chemistry: true);
            RegisterIngredient(CoolingBlend, "Cooling Blend", "cooling_blend", 26, "A lab supply in a teal pouch.", chemistry: true);
            RegisterRecipe();
        }

        private static void RegisterRecipe()
        {
            if (ItemManager.GetDefinition(Mdma) is not CustomProductDefinition ||
                ItemManager.GetDefinition(PulseBase) is not StorableItemDefinition { HasStationItem: true } ||
                ItemManager.GetDefinition(CoolingBlend) is not StorableItemDefinition { HasStationItem: true }) return;
            try
            {
                _mdmaRecipe ??= ChemistryStationRecipes.CreateAndRegister(recipe => recipe
                    .WithRecipeId("schedule2:unpressed_mdma")
                    .WithTitle("Unpressed MDMA")
                    .WithInitialAvailability(true, true)
                    .WithIngredient(PulseBase, 1)
                    .WithIngredient(CoolingBlend, 1)
                    .WithProduct(Mdma, 2)
                    .WithFinalLiquidColor(new Color(.95f, .58f, .21f))
                    .WithCookTimeMinutes(75));
                _mdmaRecipe.SetAvailability(true, true);
            }
            catch (Exception error)
            {
                Logger.Warning($"Could not register the Unpressed MDMA recipe: {error.GetBaseException().Message}");
            }
        }

        private static CustomProductDefinitionBuilder BuilderFor(Spec spec)
        {
            // S1API owns the ID for the life of the process. The native registry
            // can still be empty when our pre-load callback runs on the next save.
            if (spec.Builder != null) return spec.Builder;
            var donor = ItemManager.GetDefinition("meth") as ProductDefinition;
            if (donor?.HasStationItem != true || _kind == null)
                throw new InvalidOperationException("The native product template has not loaded.");
            return spec.Builder = new CustomProductDefinitionBuilder(spec.Id, _kind)
                .WithRepresentationsFrom(donor)
                .WithName(spec.Name)
                .WithDescription($"{spec.Description} {spec.Effect.Description} Fair price: ${spec.Price} per unit.")
                .WithLegalStatus(LegalStatus.Illegal)
                .WithProductPrice(spec.Price)
                .WithBaseAddictiveness(spec.Addictiveness)
                .WithEffectDurations(spec.Seconds, spec.Seconds)
                .WithValidPackaging(ItemManager.GetAllItemDefinitions().OfType<PackagingDefinition>().ToArray())
                .WithNativeMixerMap(ProductMixingMap.Methamphetamine)
                .WithSaveProvider(Provider, 1, spec.Id);
        }

        private static void RegisterPresentation(Spec spec, string? productId = null, bool useBatchStrength = false)
        {
            string id = productId ?? spec.Id;
            if (Presentations.Contains(id)) return;
            // The profile outlives a scene. Resolve the live object at use time
            // so rejoining cannot retain a destroyed model or skip registration.
            bool rock = spec.Id == Mdma;
            var heldAngles = rock ? new Vector3(-26f, 24f, 8f) : new Vector3(-36f, 8f, 10f);
            var builder = new ProductPresentationProfileBuilder()
                .WithLooseVisual(spec.Model).WithStoredVisual(spec.Model)
                .WithHeldVisual(spec.Model, new ProductPresentationTransform(Vector3.zero, heldAngles, Vector3.one * (rock ? .94f : .66f)))
                .WithAvatarHeldVisual(spec.Model, new ProductPresentationTransform(Vector3.zero,
                    new Vector3(-20f, 0f, 10f), Vector3.one * (rock ? .8f : .55f)));
            // Use the same centred mesh for the Mk II hopper and Mk I drag
            // interaction. Leaving the donor collider enabled can jam the feed.
            var loose = spec.Id switch
            {
                Mdma => new ProductPresentationTransform(new Vector3(0, -.007f, 0), Vector3.zero,
                    Vector3.one * ProductPackaging.RockScale),
                TwoCb => ProductPackaging.PairedTablets,
                Ecstasy => ProductPackaging.Loose(PackagingModel.Ecstasy),
                Lsd => ProductPackaging.Loose(PackagingModel.Blotter),
                _ => throw new ArgumentOutOfRangeException(nameof(spec))
            };
            var profile = builder
                .WithStationVisual(spec.Model, loose).WithFunctionalProductVisual(spec.Model, loose)
                .WithFunctionalProductConvexMeshColliders()
                .WithIcon(spec.Icon).WithConsumptionPrefab(() =>
                    spec.Model() is { } model && model != null ? Gesture(spec, model) : null).Build();
            ProductPresentationProfileRegistry.RegisterForProduct("schedule2", id, profile);
            ProductPackaging.RegisterLab(id, spec.Id, spec.Model);

            var consumption = new ProductConsumptionProfileBuilder()
                .WithProviderCompatibility("schedule2:psychedelic_effect", 1)
                .OnPlayerApply(context =>
                {
                    if (!context.IsLocalPlayer) return;
                    if (useBatchStrength && BatchProducts.Composition(context.ProductId) is { } batch)
                        DrugScreenEffects.PlayBatch(context.ProductId, batch);
                    else if (!useBatchStrength || GameBridge.IsHost)
                        DrugScreenEffects.Play(context.ProductId, new EffectPlan(spec.Effect));
                })
                .OnPlayerClear(context =>
                {
                    if (context.IsLocalPlayer) DrugScreenEffects.Clear(context.ProductId);
                }).Build();
            ProductConsumptionProfileRegistry.RegisterForProduct(id, consumption);
            Presentations.Add(id);
        }

        private static GameObject Gesture(Spec spec, GameObject model)
        {
            if (Gestures.TryGetValue(spec.Id, out var cached) && cached != null) return cached;
            var source = ItemManager.GetAllItemDefinitions().OfType<ShroomDefinition>()
                .Select(GameBridge.GetConsumeAnimation).FirstOrDefault(animation => animation != null)
                ?? throw new InvalidOperationException("The native hand-to-mouth animation is unavailable.");
            var gesture = OpioidConsumption.BuildGesture(source, model, spec.Id is Lsd or Mdma ? .035f : .025f);
            Gestures[spec.Id] = gesture;
            return gesture;
        }

        internal static FullRank RequiredRank(LabRecipe recipe) => new((Rank)recipe.RankOrdinal, 1);

        internal static void ApplyRanks()
        {
            // S1API copies rank data from the donor. Reapply our requirements to
            // restored definitions too, before the native shop builds its listings.
            Require(TwoCb, LabRecipe.TwoCb);
            Require(Lsd, LabRecipe.Lsd);
            Require(Cartridge, LabRecipe.Lsd);
            Require(LabStations.BlotterStation, LabRecipe.Lsd);
            // Pulse Base is also used by the existing MDMA recipe. Keep any
            // earlier access while ensuring its donor cannot delay the new recipe.
            if (ItemManager.GetDefinition(PulseBase) is StorableItemDefinition { RequiresLevelToPurchase: true } pulse &&
                pulse.RequiredRank > RequiredRank(LabRecipe.TwoCb))
                pulse.RequiredRank = RequiredRank(LabRecipe.TwoCb);

            static void Require(string id, LabRecipe recipe)
            {
                if (ItemManager.GetDefinition(id) is not StorableItemDefinition item) return;
                item.RequiredRank = RequiredRank(recipe);
                item.RequiresLevelToPurchase = true;
            }
        }

        internal static void RegisterUnlocks()
        {
            foreach (var recipe in new[] { LabRecipe.TwoCb, LabRecipe.Lsd })
            {
                var rank = RequiredRank(recipe);
                if (ItemManager.GetDefinition(recipe.Output)?.Icon is { } icon &&
                    !LevelManager.GetUnlockables(rank).Any(entry => entry.Title == recipe.Name))
                    LevelManager.AddUnlockable(new Unlockable(rank, recipe.Name, icon));
            }
        }

        internal static void StockWarehouse()
        {
            var shop = OpioidRegistry.FindOscarShop();
            if (shop == null)
            {
                Logger.Warning("Oscar's warehouse shop was unavailable for lab equipment and supplies.");
                return;
            }

            shop.RemoveItem(Mdma);
            shop.RemoveItem(TwoCb);
            foreach (string id in new[] { LabStations.BlotterStation, LabStations.PillPress, Cartridge, PulseBase, CoolingBlend })
            {
                if (ItemManager.GetDefinition(id) is not { } item) continue;
                if (!shop.HasItem(id) && shop.AddItem(item))
                    Logger.Msg($"Stocked {item.Name} at {shop.Name}.");
            }
        }

        private static void RegisterIngredient(string id, string name, string asset, int price, string description,
            bool chemistry = false)
        {
            if (ItemManager.GetDefinition(id) is StorableItemDefinition existing)
            {
                ItemManager.PreserveRuntimeItem(existing);
                return;
            }
            var model = BundleLoader.LoadAuthoredPrefab(asset);
            var icon = SupplyPresentation.LoadIcon(asset);
            var template = SupplyPresentation.StoredItemTemplate();
            if (model == null || icon == null || template == null) return;
            var stored = SupplyPresentation.TryReplaceMesh(template, model);
            if (stored == null) return;
            var builder = ItemCreator.CreateBuilder();
            if (chemistry)
            {
                if (ItemManager.GetDefinition("acid") is not StorableItemDefinition { StationItemPrefab: { } station } source ||
                    SupplyPresentation.TryReplaceMesh(station, model) is not { } stationItem) return;
                builder = ItemCreator.CloneFrom(source).WithStationItem(stationItem);
            }
            var item = builder
                .WithBasicInfo(id, name, description, ItemCategory.Ingredient)
                .WithStackLimit(20).WithPricing(price, .5f).WithLegalStatus(LegalStatus.Illegal)
                .WithIcon(icon).WithStoredItem(stored).Build();
            ItemManager.PreserveRuntimeItem(item);
        }

        private sealed class LabSaveProvider : ICustomProductSaveProvider
        {
            public string ProviderId => Provider;
            public int MaximumDescriptorVersion => 1;

            public CustomProductDefinitionBuilder? Restore(CustomProductSaveDescriptor descriptor)
            {
                var spec = Products.FirstOrDefault(product =>
                    string.Equals(product.Id, descriptor.ProductId, StringComparison.OrdinalIgnoreCase));
                if (spec == null) return null;
                RegisterPresentation(spec);
                return BuilderFor(spec);
            }
        }

        private sealed class Spec
        {
            internal CustomProductDefinitionBuilder? Builder;
            private Sprite? _icon;

            internal Sprite? Icon()
            {
                if (_icon == null || _icon.texture == null)
                    _icon = Id == Mdma ? MdmaRock.LoadIcon() : SupplyPresentation.LoadIcon(Asset);
                return _icon;
            }

            internal GameObject? Model() => Id == Mdma ? MdmaRock.Model() : BundleLoader.LoadAuthoredPrefab(Asset);

            internal Spec(string id, string name, string asset, float addictiveness, string description)
            {
                Id = id;
                Name = name;
                Asset = asset;
                Prices = ProductEconomy.For(id) ?? throw new ArgumentException(id);
                Addictiveness = addictiveness;
                Description = description;
                Effect = ProductEffect.Find(id) ?? throw new ArgumentException(id);
            }

            internal string Id { get; }
            internal string Name { get; }
            internal string Asset { get; }
            internal PriceBand Prices { get; }
            internal float Price => Prices.Base;
            internal float Addictiveness { get; }
            internal int Seconds => Effect.Seconds;
            internal string Description { get; }
            internal ProductEffect Effect { get; }
        }
    }
}
