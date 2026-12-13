using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using S1API.Items;
using S1API.Products;
using S1API.Properties.Interfaces;
using Schedule2.Core.Market;
using Schedule2.Core.Effects;
using Schedule2.Core.Opioids;
using Schedule2.Logistics;
using Schedule2.Market;
using UnityEngine;

namespace Schedule2.Products
{
    internal static class BatchProducts
    {
        internal const string ProviderId = "schedule2:batch_recipe";
        private static ProductKind? _kind;

        internal static void Register()
        {
            _kind = new ProductKindBuilder("schedule2:batch")
                .WithCompatibilityDrugType(DrugType.Methamphetamine).Build();
            if (SupplyPresentation.LoadIcon("pharmaceutical_cut") is { } icon)
            {
                new ProductKindMetadataBuilder(_kind).WithDisplayName("Blends & Cuts")
                    .WithColor(new Color(.25f, .48f, .49f)).WithIcon(icon)
                    .WithSortOrder(47).WithSearchAliases("blend", "cut").WithProductManagerVisibility(true).Build();
            }
            new ProductMixingProfileBuilder(_kind)
                .WithMixerMap(ProductMixingMap.Methamphetamine)
                .WithOutputFactoryCompatibility("schedule2:batch_mix", 1)
                .WithOutputFactory(ContinueMix).Build();
            CustomProductSaveProviderRegistry.Register(new SaveProvider());
            var effects = new ProductConsumptionProfileBuilder()
                .WithProviderCompatibility("schedule2:batch_effect", 1)
                .OnPlayerApply(context =>
                {
                    if (!context.IsLocalPlayer || Composition(context.ProductId) is not { } batch) return;
                    DrugScreenEffects.PlayBatch(context.ProductId, batch);
                })
                .OnPlayerClear(context =>
                {
                    if (context.IsLocalPlayer) DrugScreenEffects.Clear(context.ProductId);
                }).Build();
            ProductConsumptionProfileRegistry.RegisterForProductKind(_kind, effects);
        }

        internal static BatchComposition? Composition(string id)
        {
            if (MarketSaveData.Compositions?.TryGetValue(id, out var composition) == true) return composition;
            if (ItemManager.GetDefinition(id) is not ProductDefinition product) return null;
            if (product is CustomProductDefinition custom)
            {
                if (custom.ProductKind.Id == OpioidCatalog.ProductKindId &&
                    OpioidCatalog.TryGetProduct(custom.ID, custom.Name, out var opioid, out int cuts))
                    return BatchComposition.Single(opioid.ProductId, cuts);
                return LabProducts.SubstanceId(custom) is { } lab ? BatchComposition.Single(lab) : null;
            }
            string? substance = product.PrimaryDrugType switch
            {
                DrugType.Marijuana => "weed",
                DrugType.Methamphetamine => "meth",
                DrugType.Cocaine => "cocaine",
                DrugType.Shrooms => "shrooms",
                _ => null
            };
            return substance == null ? null : BatchComposition.Single(substance);
        }

        internal static string Name(string id) => id switch
        {
            "weed" => "Weed", "meth" => "Meth", "cocaine" => "Cocaine", "shrooms" => "Shrooms",
            _ => ItemManager.GetDefinition(id)?.Name ?? id
        };

        internal static double HabitStrength(string id) =>
            OpioidCatalog.TryGetBatch(id, out var spec, out _) ? spec.BaseAddictiveness : id switch
            {
                "weed" => .46, "meth" => .74, "cocaine" => .68, "shrooms" => .26,
                LabProducts.Lsd => .12, LabProducts.TwoCb => .18, LabProducts.Ecstasy or LabProducts.Mdma => .28, _ => .34
            };

        internal static Recipe? Preview(ProductDefinition source, string addonId, Quality quality)
        {
            BatchComposition? primary = Composition(source.ID);
            if (primary == null) return null;
            bool cut = addonId == OpioidCatalog.CuttingAgentId;
            var secondary = cut ? null : ItemManager.GetDefinition(addonId) as ProductDefinition;
            var secondaryComposition = secondary == null ? null : Composition(secondary.ID);
            string? unpressed = PillBatches.UnpressedName(primary.Primary);

            float value = source.MarketValue > 0 ? source.MarketValue : source.BasePrice;
            BatchComposition composition;
            string[] effects;
            string name;
            var blend = BlendRecipe.For(primary, addonId, secondaryComposition);
            if (blend != null)
            {
                composition = blend.Composition;
                effects = blend.Properties(source.Properties.Concat(secondary?.Properties ?? Array.Empty<PropertyBase>())
                    .Select(effect => effect.ID));
                if (secondary != null) value = blend.Price(value, Math.Max(secondary.BasePrice, secondary.MarketValue));
                if (cut && OpioidCatalog.TryGetBatch(primary.Primary, out var spec, out _)) value = spec.BasePrice;
                name = cut ? $"Cut {Name(primary.Primary)} ({composition.Substances.Values.Sum():0.##%})" :
                    blend.Name ?? $"{Name(primary.Primary)} & {Name(secondaryComposition!.Primary)} Blend";
            }
            else
            {
                if (unpressed == null && primary.Primary != LabProducts.Mdma ||
                    ItemManager.GetDefinition(addonId) is not { } ingredient ||
                    NativeMixerProperties(source, ingredient) is not { } mixed) return null;
                composition = primary;
                effects = DispatchNative.Items(mixed).Select(effect => DispatchNative.ReadString(effect, "ID"))
                    .Where(id => id.Length != 0).ToArray();
                var manager = GameBridge.GetGameType("ScheduleOne.Product.ProductManager");
                if (manager?.GetMethod("CalculateProductValue", new[] { typeof(float), mixed.GetType() })
                    ?.Invoke(null, new[] { (object)source.BasePrice, mixed }) is float mixedValue)
                    value = mixedValue;
                name = $"{Name(primary.Primary)} · {ingredient.Name}";
            }
            string template = source is CustomProductDefinition
                ? primary.Primary switch { "weed" => "ogkush", "cocaine" => "cocaine", _ => "meth" }
                : source.ID;
            string? strain = null;
            if (cut && StrainLabels.IsPlainCut(composition))
            {
                if (WeedCuts.Labels.Hidden(source.ID)) strain = WeedCuts.Labels.Listing(source.ID);
                else if (source is not CustomProductDefinition && source.PrimaryDrugType == DrugType.Marijuana)
                    strain = source.ID;
                if (strain != null)
                {
                    template = strain;
                    name = $"Cut {ItemManager.GetDefinition(strain)?.Name ?? strain} ({composition.Share("weed"):0.##%})";
                }
            }
            var data = new BatchDescriptor
            {
                Composition = composition, Effects = effects, Template = template, Name = name, Strain = strain,
                Price = Math.Clamp(value, 1f, 999f), Quality = cut
                    ? (Quality)StrainLabels.OutputGrade((int)quality, strain != null, composition.Cuts) : quality
            };
            return new Recipe(blend?.Yield ?? 1, data, unpressed);
        }

        private static object? NativeMixerProperties(ProductDefinition source, ItemDefinition ingredient)
        {
            if (GameBridge.NativeProduct(source) is not { } product ||
                GameBridge.GetMember(ingredient, "S1ItemDefinition") is not { } item ||
                GameBridge.GetGameType("ScheduleOne.Product.PropertyItemDefinition") is not { } propertyType ||
                DispatchNative.Cast(item, propertyType) is not { } propertyItem ||
                DispatchNative.Members(propertyItem, "Properties").FirstOrDefault() is not { } effect ||
                GameBridge.GetMember(product, "Properties") is not { } properties ||
                GameBridge.GetMember(product, "DrugType") is not { } drugType ||
                GameBridge.GetGameType("ScheduleOne.Effects.EffectMixCalculator") is not { } calculator)
                return null;

            return calculator.GetMethods().FirstOrDefault(method => method.IsStatic && method.Name == "MixProperties" &&
                method.GetParameters().Length == 3 && method.GetParameters()[1].ParameterType.IsInstanceOfType(effect))
                ?.Invoke(null, new[] { properties, effect, drugType });
        }

        internal static string Describe(BatchComposition composition) => string.Join("  ·  ",
            composition.Substances.OrderByDescending(part => part.Value).ThenBy(part => part.Key)
                .Select(part => FormattableString.Invariant($"{Name(part.Key)} {part.Value:0.##%}")));

        internal static CustomProductDefinition? Create(BatchDescriptor data)
        {
            string json = JsonConvert.SerializeObject(data, Formatting.None);
            string id = BatchTransfer.DescriptorId(BatchTransfer.Prefix, json);
            var product = ItemManager.GetDefinition(id) as CustomProductDefinition;
            if (product == null) product = Build(id, data, json)?.Build();
            // S1API can restore the definition before this save has the same recipe.
            else Remember(id, data);
            if (product == null || product.ID != id) return null;
            ItemManager.EnsureItemRegistered(product);
            if (OpioidCatalog.TryGetBatch(data.Composition.Primary, out var opioid, out _))
                OpioidEquipPresentation.ConfigurePrefab(product, opioid.Tier);
            return product;
        }

        internal static bool RestoreFromHost(string id, string json)
        {
            // Validate both pre-spawn recipes and live station announcements.
            bool unpressed = id.StartsWith(PillBatches.Prefix, StringComparison.Ordinal);
            if (id != BatchTransfer.DescriptorId(unpressed ? PillBatches.Prefix : BatchTransfer.Prefix, json))
                return false;
            var data = CoopLink.Read<BatchDescriptor>(json);
            if (data == null || data.Template is not { Length: > 0 and <= 128 } ||
                data.Name is not { Length: > 0 and <= 512 } || !float.IsFinite(data.Price) ||
                data.Price is < 1 or > 999 || !Enum.IsDefined(typeof(Quality), data.Quality) ||
                data.Effects == null || data.Effects.Length > 32 ||
                data.Effects.Any(effect => effect is not { Length: > 0 and <= 128 }) ||
                data.Composition?.Substances is not { Count: > 0 and <= 32 } parts ||
                data.Composition.Primary is not { Length: > 0 and <= 128 } primary || !parts.ContainsKey(primary) ||
                data.Composition.Cuts < 0 || parts.Any(part => part.Key.Length is 0 or > 128 ||
                    !double.IsFinite(part.Value) || part.Value is < 0 or > 1) || parts.Values.Sum() > 1.000001)
                return false;
            if (unpressed) return PillBatches.RestoreFromHost(id, data);
            if (ItemManager.GetDefinition(id) is CustomProductDefinition)
            {
                Remember(id, data);
                return true;
            }
            var product = Build(id, data, json)?.Build();
            if (product == null) return false;
            ItemManager.EnsureItemRegistered(product);
            return true;
        }

        private static CustomProductDefinitionBuilder? Build(string id, BatchDescriptor data, string json)
        {
            if (_kind == null || (ItemManager.GetDefinition(data.Template) as ProductDefinition ??
                                  ItemManager.GetDefinition("meth") as ProductDefinition) is not { } template) return null;
            Remember(id, data);
            var builder = new CustomProductDefinitionBuilder(id, _kind).WithRepresentationsFrom(template);
            string description = Describe(data.Composition);
            if (EffectPlan.FromBatch(data.Composition) is { } effect)
            {
                builder.WithEffectDurations(effect.Seconds, effect.Seconds);
                description += $" {effect.Main.Name} — {effect.Main.Hint}";
            }
            return builder.WithName(data.Name).WithDescription(description)
                .WithProductPrice(data.Price).WithDefaultQuality(data.Quality).WithLegalStatus(LegalStatus.Illegal)
                .WithProperties(data.Effects.Select(effect => new EffectId(effect)).ToArray())
                .WithBaseAddictiveness((float)Math.Clamp(data.Composition.Substances.Sum(part =>
                    part.Value * HabitStrength(part.Key)), 0d, 1d))
                .WithValidPackaging(ItemManager.GetAllItemDefinitions().OfType<PackagingDefinition>().ToArray())
                .WithNativeMixerMap(ProductMixingMap.Methamphetamine).WithSaveProvider(ProviderId, 1, json);
        }

        private static ProductMixingOutputDefinition ContinueMix(ProductMixingOutput output)
        {
            var composition = Composition(output.SourceProductId);
            if (composition != null) Remember(output.OutputId, composition);
            return new ProductMixingOutputDefinition(output.MixName, output.SourceKind,
                Math.Clamp(output.CalculateNativeValue(output.SourcePrice), 1f, 999f));
        }

        private static void Remember(string id, BatchDescriptor data)
        {
            Remember(id, data.Composition);
            WeedCuts.Register(id, data);
        }

        private static void Remember(string id, BatchComposition composition)
        {
            if (MarketSaveData.Compositions is { } entries) entries[id] = composition;
            if (OpioidCatalog.TryGetBatch(composition.Primary, out var spec, out _))
                OpioidRegistry.RegisterPresentation(id, spec);
            else if (ProductEffect.Find(composition.Primary) == null && EffectPlan.FromBatch(composition) is { } plan)
                LabProducts.CopyBlendIcon(plan.Main.Id, id);
            else LabProducts.CopyPresentation(composition.Primary, id);
        }

        internal static void RestorePresentations()
        {
            if (MarketSaveData.Compositions is not { } entries) return;
            foreach (var pair in entries.ToArray())
            {
                Remember(pair.Key, pair.Value);
                if (StrainLabels.IsPlainCut(pair.Value) && !WeedCuts.Labels.Hidden(pair.Key) &&
                    BatchJoin.Descriptor(pair.Key) is { } json && CoopLink.Read<BatchDescriptor>(json) is { } data)
                    WeedCuts.Register(pair.Key, data);
                if (ItemManager.GetDefinition(pair.Key) is CustomProductDefinition product &&
                    OpioidCatalog.TryGetBatch(pair.Value.Primary, out var opioid, out _))
                    OpioidEquipPresentation.ConfigurePrefab(product, opioid.Tier);
            }
        }

        internal sealed class Recipe
        {
            internal Recipe(int yield, BatchDescriptor descriptor, string? unpressedName)
            {
                Yield = yield;
                Descriptor = descriptor;
                UnpressedName = unpressedName;
            }

            internal int Yield { get; }
            internal BatchDescriptor Descriptor { get; }
            internal string? UnpressedName { get; }
        }

        internal sealed class BatchDescriptor
        {
            public BatchComposition Composition { get; set; } = new();
            public string[] Effects { get; set; } = Array.Empty<string>();
            public string Template { get; set; } = "";
            public string Name { get; set; } = "";
            public float Price { get; set; }
            public Quality Quality { get; set; }
            // Older saved recipes hash their complete JSON, including field order.
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public string? Strain { get; set; }
        }

        private sealed class SaveProvider : ICustomProductSaveProvider
        {
            public string ProviderId => BatchProducts.ProviderId;
            public int MaximumDescriptorVersion => 1;
            public CustomProductDefinitionBuilder? Restore(CustomProductSaveDescriptor descriptor) =>
                JsonConvert.DeserializeObject<BatchDescriptor>(descriptor.ProviderData) is { } data
                    ? Build(descriptor.ProductId, data, descriptor.ProviderData) : null;
        }

        private sealed class EffectId : PropertyBase
        {
            internal EffectId(string id) => ID = id;
            public override string ID { get; }
            public override string Name => ID;
            public override string name => ID;
            public override string Description => "";
            public override int Tier => 0;
            public override float Addictiveness => 0;
        }
    }
}
