using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Entities;
using S1API.Items;
using ItemCreator = S1API.Items.Storable.ItemCreator;
using StorableItemDefinitionBuilder = S1API.Items.Storable.StorableItemDefinitionBuilder;
using StorableItemDefinition = S1API.Items.Storable.StorableItemDefinition;
using S1API.Leveling;
using S1API.Logging;
using S1API.Products;
using S1API.Properties;
using S1API.Properties.Interfaces;
using S1API.Shops;
using Schedule2.Assets;
using Schedule2.Core.Clinic;
using Schedule2.Core.Lab;
using Schedule2.Core.Opioids;
using Schedule2.Core.Market;
using Schedule2.Core.Effects;
using UnityEngine;

namespace Schedule2.Products
{
    /// <summary>
    /// Registers the five Schedule 2 opioid custom products, their presentation profiles,
    /// their save provider, and the precursor items required for Chemistry Station synthesis.
    /// </summary>
    public static class OpioidRegistry
    {
        private static readonly Log Logger = new Log("Schedule2.Opioids");
        private static readonly Dictionary<OpioidTier, CustomProductDefinition> RegisteredProducts =
            new Dictionary<OpioidTier, CustomProductDefinition>();
        private static readonly Dictionary<string, StorableItemDefinition> RegisteredPrecursors =
            new Dictionary<string, StorableItemDefinition>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<OpioidTier, ProductPresentationProfile> PresentationProfiles = new();
        // The scene registry can be recreated before S1API reapplies process-owned definitions.
        private static readonly Dictionary<string, CustomProductDefinitionBuilder> ProductBuilders =
            new(StringComparer.OrdinalIgnoreCase);

        private static bool _initialized;
        private static bool _productsRegistered;
        private static bool _kindPresentationRegistered;
        private static GameObject? _codeineAvatarVisual;

        public static void Initialize()
        {
            if (_initialized)
            {
                return;
            }

            OpioidProductKind.EnsureRegistered();
            CustomProductSaveProviderRegistry.Register(new OpioidProductSaveProvider());
            _initialized = true;
        }

        public static void OnPreLoad()
        {
            Initialize();
            RegisterOpioidProducts();
            RegisterPrecursors();
        }

        internal static void StockCuttingAgent()
        {
            if (GetPrecursorDefinition(OpioidCatalog.CuttingAgentId) is not { } filler) return;
            var shop = FindOscarShop();
            if (shop == null)
            {
                Logger.Warning("Oscar's warehouse shop was unavailable. Pharmaceutical Cut was not added to other stores.");
                return;
            }
            // The native warehouse door and Oscar's dialogue enforce access and opening hours.
            if (!shop.HasItem(filler.ID) && shop.AddItem(filler))
                Logger.Msg($"Stocked {filler.Name} at {shop.Name} for ${filler.BasePurchasePrice:0}.");
        }

        internal static Shop? FindOscarShop() =>
            ShopManager.GetShopByName("Oscar's Store") ?? ShopManager.GetAllShops().FirstOrDefault(candidate =>
                candidate.Name.Contains("Oscar", StringComparison.OrdinalIgnoreCase) && candidate.HasItem("acid"));

        public static CustomProductDefinition? GetProductDefinition(OpioidTier tier)
        {
            return RegisteredProducts.TryGetValue(tier, out CustomProductDefinition? def) ? def : null;
        }

        internal static bool TryGivePrescription(OpioidTier tier, int count)
        {
            if (GetProductDefinition(tier) is not { } definition) return false;
            if (!PrescriptionPackaging.TryGive(tier, count,
                definition.ValidPackaging.Select(pack => (pack, pack.ID, pack.Quantity)),
                (quantity, package) => GameBridge.TryGiveLocal(definition, quantity, package))) return false;

            DiscoverPrescription(tier);
            return true;
        }

        // Also called by the host after a remote grant is acknowledged. Discovery
        // must never turn a successful inventory grant into a second claim.
        internal static void DiscoverPrescription(OpioidTier tier)
        {
            try
            {
                if (!GameBridge.IsHost || GetProductDefinition(tier) is not { } definition) return;
                if (!ProductManager.DiscoveredProducts.Any(product => product.ID == definition.ID))
                    definition.Discover();
            }
            catch (Exception exception)
            {
                Logger.Warning($"Issued {tier} but could not discover it: {exception.GetBaseException().Message}");
            }
        }

        public static StorableItemDefinition? GetPrecursorDefinition(string itemId)
        {
            return RegisteredPrecursors.TryGetValue(itemId, out StorableItemDefinition? def) ? def : null;
        }

        public static int GetCurrentPlayerRankIndex()
        {
            try
            {
                return LevelManager.Exists ? LevelManager.CurrentRank.GetRankIndex() : 0;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Computes dealer network trust (0..100) from recruited S1API dealers and their relationships.
        /// </summary>
        public static int ComputeDealerTrustScore()
        {
            try
            {
                var people = NPC.All;
                if (people == null || people.Count == 0)
                {
                    return 0;
                }

                float total = 0f;
                int recruitedCount = 0;
                foreach (NPC npc in people)
                {
                    if (npc == null || !npc.IsDealer)
                    {
                        continue;
                    }

                    var dealer = npc.Dealer;
                    if (dealer == null || !dealer.IsRecruited())
                    {
                        continue;
                    }

                    recruitedCount++;
                    var relationship = npc.Relationship;
                    float relNormalized = relationship != null ? Mathf.Clamp01(relationship.Normalized) : 0.5f;
                    total += 12f + (18f * relNormalized);
                }

                if (recruitedCount == 0)
                {
                    return 0;
                }

                return Mathf.Clamp(Mathf.RoundToInt(total), 0, 100);
            }
            catch
            {
                return 0;
            }
        }

        private static CustomProductDefinitionBuilder CreateProductBuilder(OpioidDefinitionSpec spec, int cuts = 0)
        {
            string id = OpioidCatalog.BatchId(spec.Tier, cuts);
            if (ProductBuilders.TryGetValue(id, out var builder)) return builder;
            ProductKind kind = OpioidProductKind.EnsureRegistered();
            float value = OpioidEconomyRules.CutMarketValue(spec.Tier, cuts);
            string description = cuts > 0
                ? $"Purity {OpioidEconomyRules.PurityLabel(cuts)}. Buyers spot the cut {OpioidEconomyRules.CutDetectionChance(cuts):0.#%} of the time. " +
                    $"{OpioidEconomyRules.CutSideEffectChance(cuts):0.#%} chance of a side effect when used."
                : spec.Tier == OpioidTier.Codeine
                    ? "Vance issues packed bottles. Repack loose bottles in baggies or jars at either Packaging Station."
                    : spec.Description;
            var effect = ProductEffect.For(spec.Tier);
            int duration = OpioidConsumption.Duration(spec.Tier, cuts);
            return ProductBuilders[id] = new CustomProductDefinitionBuilder(id, kind)
                .WithRepresentationsFrom(GetRepresentationTemplate())
                .WithName(cuts > 0 ? $"Cut {spec.DisplayName} ({OpioidEconomyRules.PurityLabel(cuts)})" : spec.DisplayName)
                .WithDescription($"{description} {effect.Description} Fair price: ${value:0} per unit.")
                .WithProductPrice(value)
                .WithProperties(GetPropertiesForTier(spec.Tier, cuts > 0))
                .WithLegalStatus(LegalStatus.Illegal)
                .WithBaseAddictiveness(spec.BaseAddictiveness * (float)(cuts > 0 ?
                    .65 * OpioidEconomyRules.Purity(cuts - 1) : 1))
                .WithEffectDurations(duration, duration)
                .WithDefaultQuality((Quality)OpioidEconomyRules.CutQuality(cuts))
                .WithValidPackaging(GetPackaging())
                .WithNativeMixerMap(ProductMixingMap.Methamphetamine)
                .WithSaveProvider(OpioidProductKind.SaveProviderId, 1, spec.Tier.ToString());
        }

        private static PackagingDefinition[] GetPackaging() =>
            ItemManager.GetAllItemDefinitions().OfType<PackagingDefinition>().ToArray();

        private static ProductDefinition GetRepresentationTemplate()
        {
            var meth = ItemManager.GetDefinition("meth") as ProductDefinition;
            if (meth?.HasStationItem != true)
            {
                var withStation = ItemManager.GetAllItemDefinitions().OfType<ProductDefinition>()
                    .FirstOrDefault(product => product.HasStationItem && product is not CustomProductDefinition);
                if (withStation != null) return withStation;
            }
            return meth ?? ItemManager.GetDefinition("ogkush") as ProductDefinition
                ?? throw new InvalidOperationException("Vanilla product representations are unavailable.");
        }

        private static void RegisterOpioidProducts()
        {
            ProductKind kind = OpioidProductKind.EnsureRegistered();

            if (!_kindPresentationRegistered)
            {
                ProductPresentationProfile kindFallback = new ProductPresentationProfileBuilder()
                    .WithLooseVisual(() => LoadVisualOrFallback("opioid_percs_bottle"))
                    .WithStoredVisual(() => LoadVisualOrFallback("opioid_percs_bottle"))
                    .WithHeldVisual(() => LoadVisualOrFallback("opioid_percs_bottle"))
                    .WithAvatarHeldVisual(() => LoadVisualOrFallback("opioid_percs_bottle"))
                    .WithFunctionalProductVisual(() => LoadVisualOrFallback("opioid_percs_bottle"))
                    .WithConsumptionPrefab(() => OpioidConsumption.Prefab(OpioidTier.Percs))
                    .WithGeneratedIconFromLooseVisual(128)
                    .Build();

                ProductPresentationProfileRegistry.RegisterForProductKind(
                    OpioidProductKind.ModOwnerId,
                    kind,
                    kindFallback);
                _kindPresentationRegistered = true;
            }

            if (_productsRegistered && OpioidCatalog.All.All(spec =>
                ItemManager.IsItemRegistered(spec.ProductId) && ItemManager.IsItemRegistered(OpioidCatalog.CutId(spec.Tier))))
            {
                return;
            }

            foreach (OpioidDefinitionSpec spec in OpioidCatalog.All)
            {
                if (RegisterBatch(spec, 0) is { } definition) RegisteredProducts[spec.Tier] = definition;
                RegisterBatch(spec, 1);
            }

            _productsRegistered = RegisteredProducts.Count == OpioidCatalog.All.Count;
            Logger.Msg($"Registered {RegisteredProducts.Count} Schedule 2 opioid tier products.");
        }

        internal static CustomProductDefinition? RegisterBatch(OpioidDefinitionSpec spec, int cuts)
        {
            string id = OpioidCatalog.BatchId(spec.Tier, cuts);
            try
            {
                RegisterPresentation(id, spec);
                if (ItemManager.GetDefinition(id) is CustomProductDefinition registered) return registered;
                var definition = CreateProductBuilder(spec, cuts).Build();
                ItemManager.EnsureItemRegistered(definition);
                OpioidEquipPresentation.ConfigurePrefab(definition, spec.Tier);
                return definition;
            }
            catch (Exception ex)
            {
                Logger.Warning($"Could not register '{id}': {ex.GetBaseException().Message}");
                return null;
            }
        }

        internal static void RegisterPresentation(string id, OpioidDefinitionSpec spec)
        {
            var (shape, colour) = spec.Tier switch
            {
                OpioidTier.Codeine => (PackagingModel.Codeine, new Color32(148, 85, 179, 255)),
                OpioidTier.Percs => (PackagingModel.Percs, new Color32(231, 147, 72, 255)),
                OpioidTier.Morphine => (PackagingModel.Morphine, new Color32(173, 202, 207, 255)),
                OpioidTier.Heroin => (PackagingModel.Heroin, new Color32(219, 200, 162, 255)),
                OpioidTier.Fentanyl => (PackagingModel.Fentanyl, new Color32(241, 194, 56, 255)),
                _ => throw new ArgumentOutOfRangeException(nameof(spec))
            };
            if (!PresentationProfiles.TryGetValue(spec.Tier, out var profile))
            {
                profile = BuildPresentationProfile(spec, shape);
                PresentationProfiles.Add(spec.Tier, profile);
            }
            ProductPresentationProfileRegistry.RegisterForProduct(OpioidProductKind.ModOwnerId, id, profile);
            ProductPackaging.RegisterModel(id, shape, () => LoadVisualOrFallback(spec.VisualAssetName), colour);
        }

        internal static void RefreshMarketValues()
        {
            foreach (var mix in ItemManager.GetAllItemDefinitions().OfType<CustomProductDefinition>())
            {
                if (mix.ProductKind.Id != OpioidCatalog.ProductKindId) continue;
                if (OpioidCatalog.TryGetBatch(mix.ID, out var spec, out int cuts))
                {
                    var band = ProductEconomy.For(spec.ProductId)!.Value;
                    NativeProductPrices.Apply(mix, OpioidEconomyRules.CutMarketValue(spec.Tier, cuts),
                        ProductEconomy.CutValue(spec.MaxPrice, cuts), band.Previous);
                    OpioidEquipPresentation.ConfigurePrefab(mix, spec.Tier);
                    continue;
                }
                if (!OpioidCatalog.TryGetProduct(mix.ID, mix.Name, out spec, out cuts)) continue;
                RegisterPresentation(mix.ID, spec);
                OpioidEquipPresentation.ConfigurePrefab(mix, spec.Tier);
                NativeProductPrices.Apply(mix, cuts > 0 ? OpioidEconomyRules.CutMarketValue(spec.Tier, cuts) :
                    Math.Clamp(mix.BasePrice, 1f, spec.MaxPrice), ProductEconomy.CutValue(spec.MaxPrice, cuts));
            }
        }

        private static ProductPresentationProfile BuildPresentationProfile(OpioidDefinitionSpec spec, PackagingModel shape)
        {
            var loose = ProductPackaging.Loose(shape);
            ProductPresentationProfileBuilder builder = new ProductPresentationProfileBuilder()
                .WithLooseVisual(() => LoadVisualOrFallback(spec.VisualAssetName))
                .WithStoredVisual(() => LoadVisualOrFallback(spec.VisualAssetName))
                .WithHeldVisual(() => LoadVisualOrFallback(spec.VisualAssetName))
                .WithAvatarHeldVisual(() => LoadVisualOrFallback(spec.VisualAssetName))
                .WithFunctionalProductVisual(() => LoadVisualOrFallback(spec.VisualAssetName), loose)
                .WithStationVisual(() => LoadVisualOrFallback(spec.VisualAssetName), loose)
                .WithFunctionalProductConvexMeshColliders()
                .WithConsumptionPrefab(() => OpioidConsumption.Prefab(spec.Tier))
                .WithGeneratedIconFromLooseVisual(128);

            if (spec.Tier == OpioidTier.Codeine)
            {
                // The imported label faces +Z. Turn it back toward the first-person camera.
                builder.WithHeldVisual(() => LoadVisualOrFallback(spec.VisualAssetName),
                    new ProductPresentationTransform(Vector3.zero,
                        new Vector3(0f, 206f, 8f), Vector3.one * .82f));
                builder.WithAvatarHeldVisual(() => CodeineAvatarVisual(spec.VisualAssetName),
                    new ProductPresentationTransform(new Vector3(0f, -.045f, .02f),
                        new Vector3(0f, 0f, -55f), Vector3.one * .68f));
            }

            return builder.Build();
        }

        private static GameObject CodeineAvatarVisual(string assetName)
        {
            if (_codeineAvatarVisual != null) return _codeineAvatarVisual;
            GameObject source = LoadVisualOrFallback(assetName);
            object? template = GameBridge.NativeProduct(GetRepresentationTemplate());
            object? held = template == null ? null : GameBridge.GetMember(template, "Equippable");
            var avatar = held == null ? null : GameBridge.GetMember(held, "AvatarEquippable") as Component;
            var stockMesh = avatar == null ? null : avatar.GetComponentInChildren<Renderer>(true);
            if (stockMesh == null) return source;

            // Use the same culling layer as the stock third-person prop.
            _codeineAvatarVisual = UnityEngine.Object.Instantiate(source, OpioidConsumption.PrefabStorage);
            foreach (var part in GameBridge.Hierarchy(_codeineAvatarVisual.transform))
                part.gameObject.layer = stockMesh.gameObject.layer;
            return _codeineAvatarVisual;
        }

        private static void RegisterPrecursors()
        {
            RegisterPrecursor(
                itemId: OpioidCatalog.AceticPrecursorId,
                name: "Docks Supply",
                description: "From Vance's Docks drop. Bring one Poppy Flower to the Chemistry Station to make a Docks Seal for either route.",
                basePrice: 110f,
                legalStatus: LegalStatus.Illegal,
                primaryColor: new Color(0.76f, 0.24f, 0.20f, 1f),
                useStationItem: true);

            RegisterPrecursor(
                itemId: OpioidCatalog.SyntheticPrecursorId,
                name: "Elite Supply",
                description: "From Vance's Elite drop. Pair with two Poppy Flowers at the Chemistry Station to make an Elite Crest.",
                basePrice: 185f,
                legalStatus: LegalStatus.Illegal,
                primaryColor: new Color(0.22f, 0.44f, 0.80f, 1f),
                useStationItem: true);

            RegisterPrecursor(OpioidCatalog.DocksSealId, "Docks Seal",
                "Use with Morphine Ampoules for Stamp Heroin, or save it for the Elite finale with an Elite Crest and Pharmaceutical Cut.",
                0f, LegalStatus.Illegal, new Color(.94f, .61f, .16f), useStationItem: true);

            RegisterPrecursor(OpioidCatalog.EliteCrestId, "Elite Crest",
                "Elite stage 2 of 3. Take this crest, a Docks Seal and Pharmaceutical Cut to the Chemistry Station for the final stage.",
                0f, LegalStatus.Illegal, new Color(.57f, .32f, .84f), useStationItem: true);

            RegisterPrecursor(
                itemId: OpioidCatalog.CuttingAgentId,
                name: "Pharmaceutical Cut",
                description: "Use at a Mixing Station to double the batch and lower its purity. Also used in the Elite finale. Oscar sells it after 6 PM.",
                basePrice: OpioidEconomyRules.FillerPrice,
                legalStatus: LegalStatus.Legal,
                primaryColor: new Color(0.88f, 0.86f, 0.78f, 1f),
                useStationItem: true,
                visualAssetName: BundleLoader.CutJarAssetName);

            RegisterPrecursor(
                itemId: OpioidCatalog.PoppyFlowerId,
                name: "Poppy Flower",
                description: "Harvest from poppies in your own pots or the clinic tray. Required for Docks and Elite batches.",
                basePrice: 0f,
                legalStatus: LegalStatus.Legal,
                primaryColor: new Color(0.82f, 0.25f, 0.31f, 1f),
                useStationItem: true);

            if (GetPrecursorDefinition(OpioidCatalog.PoppyFlowerId) is { } flower)
                PoppySeeds.Register(RegisteredPrecursors, flower);
            // Preserve existing packet stacks and the clinic tray if a game update
            // temporarily breaks native growing. The next load retries pot registration.
            foreach (var seed in PoppyGarden.SeedVarieties)
            {
                var info = PoppyGarden.SeedInfo(seed);
                if (ItemManager.IsItemRegistered(info.Id)) continue;
                RegisterPrecursor(info.Id, info.Name, "Plant in the tray at Vance Walk-In.",
                    info.Price, LegalStatus.Legal, new Color(.82f, .25f, .31f), false,
                    info.Id.Substring("schedule2:".Length));
            }
        }

        private static void RegisterPrecursor(
            string itemId,
            string name,
            string description,
            float basePrice,
            LegalStatus legalStatus,
            Color primaryColor,
            bool useStationItem,
            string? visualAssetName = null)
        {
            try
            {
                if (ItemManager.IsItemRegistered(itemId))
                {
                    if (ItemManager.GetDefinition(itemId) is StorableItemDefinition existing)
                    {
                        RegisteredPrecursors[itemId] = existing;
                        ItemManager.PreserveRuntimeItem(existing);
                    }

                    return;
                }

                var builder = ItemCreator.CreateBuilder();
                GameObject? visual = itemId == OpioidCatalog.PoppyFlowerId ? PoppyModel.FlowerPrefab() :
                    visualAssetName != null && BundleLoader.IsBundleLoaded ? BundleLoader.LoadPrefab(visualAssetName) : null;
                if (useStationItem)
                {
                    var stationSource = ItemManager.GetDefinition("acid") as StorableItemDefinition;
                    if (stationSource?.HasStationItem != true)
                        stationSource = ItemManager.GetAllItemDefinitions().OfType<StorableItemDefinition>()
                            .FirstOrDefault(definition => definition.Category == ItemCategory.Ingredient && definition.HasStationItem);
                    if (stationSource?.StationItemPrefab == null)
                        throw new InvalidOperationException("A native chemistry ingredient template is unavailable.");
                    GameObject station = stationSource.StationItemPrefab;
                    builder = ItemCreator.CloneFrom(stationSource);
                    builder.WithStationItem(SupplyPresentation.TryReplaceMesh(station, visual) ?? station);
                }

                if (visual != null && SupplyPresentation.StoredItemTemplate() is { } stored &&
                    SupplyPresentation.TryReplaceMesh(stored, visual) is { } supply)
                    builder.WithStoredItem(supply);

                Sprite? icon = visualAssetName == null ? null : SupplyPresentation.LoadIcon(visualAssetName);
                builder
                    .WithBasicInfo(itemId, name, description, ItemCategory.Ingredient)
                    .WithStackLimit(20)
                    .WithPricing(basePrice, 0.5f)
                    .WithLegalStatus(legalStatus)
                    .WithIcon(icon ?? CreateBadgeSprite(primaryColor, itemId));

                StorableItemDefinition built = builder.Build();
                ItemManager.PreserveRuntimeItem(built);
                RegisteredPrecursors[itemId] = built;
            }
            catch (Exception ex)
            {
                Logger.Warning($"Failed to register precursor '{itemId}': {ex.Message}");
            }
        }

        private static GameObject LoadVisualOrFallback(string assetName)
        {
            GameObject? loaded = BundleLoader.LoadPrefab(assetName);
            if (loaded != null)
            {
                return loaded;
            }

            return BundleLoader.CreateFallbackPrefab(assetName);
        }

        private static PropertyBase[] GetPropertiesForTier(OpioidTier tier, bool cut = false)
        {
            if (cut) return new[] { Property.Calming, Property.Sedating };
            return tier switch
            {
                OpioidTier.Codeine => new[]
                {
                    Property.Calming,
                    Property.Sedating
                },
                OpioidTier.Percs => new[]
                {
                    Property.Calming,
                    Property.Euphoric,
                    Property.Sedating
                },
                OpioidTier.Morphine => new[]
                {
                    Property.Sedating,
                    Property.Euphoric,
                    Property.Disorienting
                },
                OpioidTier.Heroin => new[]
                {
                    Property.Euphoric,
                    Property.Sedating,
                    Property.Toxic,
                    Property.Calming
                },
                OpioidTier.Fentanyl => new[]
                {
                    Property.Toxic,
                    Property.Sedating,
                    Property.Disorienting
                },
                _ => new[] { Property.Calming }
            };
        }

        private static Sprite CreateBadgeSprite(Color fillColor, string? itemId = null)
        {
            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            Color darkBorder = new Color(0.14f, 0.14f, 0.16f, 1f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dx = Math.Abs(2 * x - (size - 1)), dy = Math.Abs(2 * y - (size - 1));
                    if (itemId == OpioidCatalog.PoppyFlowerId)
                    {
                        // Match the harvested four-lobed flower, with a dark centre and a ring of pollen.
                        int radius = dx * dx + dy * dy;
                        int petal = (dx - 12) * (dx - 12) + (dy - 12) * (dy - 12);
                        Color shade = radius < 50 ? darkBorder : radius < 102 ? new Color(.96f, .72f, .32f) :
                            radius < 180 ? new Color(.57f, .12f, .15f) :
                            petal < 186 ? (y > 18 && x < 19 ? new Color(.94f, .40f, .36f) : fillColor) :
                            petal < 244 ? darkBorder : Color.clear;
                        tex.SetPixel(x, y, shade);
                        continue;
                    }
                    bool isBorder = x < 3 || x >= size - 3 || y < 3 || y >= size - 3;
                    bool mark = itemId switch
                    {
                        OpioidCatalog.AceticPrecursorId => dx < 4 && y is >= 8 and <= 23 ||
                            dy < 4 && dx <= 15 || y is 8 or 9 && dx <= 11,
                        OpioidCatalog.SyntheticPrecursorId => dx + dy < 19 && (dx < 4 || dy < 4 || dx + dy > 14),
                        OpioidCatalog.DocksSealId => dx + dy <= 18 && dx + dy >= 10,
                        OpioidCatalog.EliteCrestId => dx <= 17 && (Math.Abs(2 * y - 34 - dx) <= 4 ||
                            Math.Abs(2 * y - 16 - dx) <= 4),
                        _ => false
                    };
                    tex.SetPixel(x, y, isBorder ? darkBorder : mark ? Color.white : fillColor);
                }
            }

            tex.Apply(false, false);
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private sealed class OpioidProductSaveProvider : ICustomProductSaveProvider
        {
            public string ProviderId => OpioidProductKind.SaveProviderId;
            public int MaximumDescriptorVersion => 1;

            public CustomProductDefinitionBuilder Restore(CustomProductSaveDescriptor descriptor)
            {
                if (OpioidCatalog.TryGetBatch(descriptor.ProductId, out OpioidDefinitionSpec spec, out int cuts))
                {
                    RegisterPresentation(descriptor.ProductId, spec);
                    return CreateProductBuilder(spec, cuts);
                }

                OpioidTier fallbackTier;
                if (OpioidCatalog.TryGetProduct(descriptor.ProductId, descriptor.ProductName, out spec, out cuts))
                    fallbackTier = spec.Tier;
                else if (!Enum.TryParse(descriptor.ProviderData, true, out fallbackTier) ||
                         !Enum.IsDefined(typeof(OpioidTier), fallbackTier))
                    fallbackTier = OpioidTier.Codeine;

                OpioidDefinitionSpec fallbackSpec = OpioidCatalog.GetSpec(fallbackTier);
                int duration = OpioidConsumption.Duration(fallbackTier, cuts);
                ProductKind kind = OpioidProductKind.EnsureRegistered();
                return new CustomProductDefinitionBuilder(descriptor.ProductId, kind)
                    .WithRepresentationsFrom(GetRepresentationTemplate())
                    .WithName(string.IsNullOrWhiteSpace(descriptor.ProductName) ? fallbackSpec.DisplayName : descriptor.ProductName)
                    .WithDescription(string.IsNullOrWhiteSpace(descriptor.Description) ? fallbackSpec.Description : descriptor.Description)
                    .WithProductPrice(cuts == 0 && descriptor.InitialPrice > 0f
                        ? Math.Min(descriptor.InitialPrice, fallbackSpec.MaxPrice)
                        : OpioidEconomyRules.CutMarketValue(fallbackTier, cuts))
                    .WithProperties(GetPropertiesForTier(fallbackTier, cuts > 0))
                    .WithLegalStatus(LegalStatus.Illegal)
                    .WithBaseAddictiveness(fallbackSpec.BaseAddictiveness)
                    .WithEffectDurations(duration, duration)
                    .WithDefaultQuality((Quality)OpioidEconomyRules.CutQuality(cuts))
                    .WithValidPackaging(GetPackaging())
                    .WithNativeMixerMap(ProductMixingMap.Methamphetamine)
                    .WithSaveProvider(ProviderId, 1, fallbackTier.ToString());
            }
        }
    }
}
