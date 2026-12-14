using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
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
        // Keyed by immutable recipe hashes. A native listing can survive a scene change.
        private static readonly Dictionary<string, (float Price, float Previous)> Quotes = new(StringComparer.Ordinal);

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
            var substance = Substance(product, out int cuts);
            return substance == null ? null : BatchComposition.Single(substance, cuts);
        }

        // Every inventory slot can ask about the same item. The filter only needs
        // eligibility, never a new single-substance composition and its dictionary.
        internal static bool CanMix(string id) => ItemManager.GetDefinition(id) is ProductDefinition product &&
            (MarketSaveData.Compositions?.TryGetValue(id, out var saved) == true
                ? saved != null : Substance(product, out _) != null);

        internal static string? Primary(string id)
        {
            if (MarketSaveData.Compositions?.TryGetValue(id, out var saved) == true) return saved?.Primary;
            return ItemManager.GetDefinition(id) is ProductDefinition product ? Substance(product, out _) : null;
        }

        private static string? Substance(ProductDefinition product, out int cuts)
        {
            cuts = 0;
            if (product is CustomProductDefinition custom)
            {
                if (custom.ProductKind.Id == OpioidCatalog.ProductKindId &&
                    OpioidCatalog.TryGetProduct(custom.ID, custom.Name, out var opioid, out int depth))
                {
                    cuts = depth;
                    return opioid.ProductId;
                }
                return LabProducts.SubstanceId(custom);
            }
            return product.PrimaryDrugType switch
            {
                DrugType.Marijuana => "weed",
                DrugType.Methamphetamine => "meth",
                DrugType.Cocaine => "cocaine",
                DrugType.Shrooms => "shrooms",
                _ => null
            };
        }

        internal static string Name(string id) => BatchIdentity.Name(id);

        internal static double HabitStrength(string id) =>
            OpioidCatalog.TryGetBatch(id, out var spec, out _) ? spec.BaseAddictiveness : id switch
            {
                "weed" => .46, "meth" => .74, "cocaine" => .68, "shrooms" => .26,
                LabProducts.Lsd => .12, LabProducts.TwoCb => .18, LabProducts.Ecstasy or LabProducts.Mdma => .28, _ => .34
            };

        internal static Recipe? Preview(ItemDefinition input, string addonId, Quality quality)
        {
            var packet = PillBatches.Remixable(input.ID);
            var primary = packet?.Composition ?? Composition(input.ID);
            if (primary == null) return null;
            // Reuse the same native mixer map that Build would give a pressed
            // batch. Never create a sellable definition to preview a packet.
            var source = packet == null ? input as ProductDefinition :
                ItemManager.GetDefinition(BatchIdentity.Template(primary.Primary)) as ProductDefinition;
            if (source == null) return null;
            bool cut = addonId == OpioidCatalog.CuttingAgentId;
            var secondary = cut ? null : ItemManager.GetDefinition(addonId) as ProductDefinition;
            if (packet != null && secondary != null) return null;
            var secondaryComposition = secondary == null ? null : Composition(secondary.ID);
            // Product pairs always make a finished hybrid in either slot order.
            // Additives and plain cuts on tablets stay unpressed until finishing.
            string? unpressed = secondary == null && primary.Substances.Count == 1
                ? PillBatches.UnpressedName(primary.Primary) : null;

            if (packet != null) quality = packet.Quality;
            float value = packet == null ? FairInput(source, primary) :
                ProductEconomy.Restore(primary, packet.Price, packet.InputValue.HasValue);
            float? inputValue = primary.Cuts > 0 ? value : null;
            BatchComposition composition;
            string[] effects;
            string name;
            var blend = BlendRecipe.For(primary, addonId, secondaryComposition);
            if (blend == null && (cut || secondary != null)) return null;
            if (blend != null)
            {
                composition = blend.Composition;
                var existing = packet?.Effects ?? source.Properties.Concat(secondary?.Properties ?? Array.Empty<PropertyBase>())
                    .Select(effect => effect.ID);
                effects = blend.Properties(cut ? existing : existing.OrderBy(id => id, StringComparer.Ordinal));
                float second = secondary == null ? 0 : FairInput(secondary, secondaryComposition!);
                inputValue = value + (cut ? OpioidEconomyRules.FillerPrice : second);
                value = blend.Price(value, second);
                name = cut ? FormattableString.Invariant($"Cut {BlendRecipe.SpecialName(primary) ?? Name(primary.Primary)} ({composition.Substances.Values.Sum():0.##%})") :
                    blend.Name ?? string.Join(" & ", composition.Substances.Keys.Select(Name)) + " Blend";
            }
            else
            {
                if (unpressed == null && primary.Primary != LabProducts.Mdma ||
                    ItemManager.GetDefinition(addonId) is not { } ingredient ||
                    NativeMixerProperties(source, ingredient, packet) is not { } mixed) return null;
                composition = primary;
                effects = DispatchNative.Items(mixed).Select(effect => DispatchNative.ReadString(effect, "ID"))
                    .ToArray();
                if (packet != null && (effects.Length is 0 or > 8 || effects.Any(string.IsNullOrEmpty) ||
                    effects.SequenceEqual(packet.Effects, StringComparer.OrdinalIgnoreCase))) return null;
                if (packet == null) effects = effects.Where(id => id.Length != 0).ToArray();
                // Calculate the whole effect set against its original basis. Using
                // the last output price here charged for every property twice.
                var band = ProductEconomy.ForBatch(composition);
                var manager = GameBridge.GetGameType("ScheduleOne.Product.ProductManager");
                if (manager?.GetMethod("CalculateProductValue", new[] { typeof(float), mixed.GetType() })
                    ?.Invoke(null, new[] { (object)band.Base, mixed }) is float mixedValue)
                    value = band.WithEffects(mixedValue);
                name = $"{Name(primary.Primary)} · {ingredient.Name}";
            }
            string template = packet != null || source is CustomProductDefinition || secondary != null
                ? BatchIdentity.Template(composition.Primary) : source.ID;
            string? strain = null;
            if (cut && StrainLabels.IsPlainCut(composition))
            {
                if (WeedCuts.Labels.Hidden(source.ID)) strain = WeedCuts.Labels.Listing(source.ID);
                else if (source is not CustomProductDefinition && source.PrimaryDrugType == DrugType.Marijuana)
                    strain = source.ID;
                if (strain != null)
                {
                    template = strain;
                    name = FormattableString.Invariant($"Cut {ItemManager.GetDefinition(strain)?.Name ?? strain} ({composition.Share("weed"):0.##%})");
                }
            }
            var data = new BatchDescriptor
            {
                Composition = composition, Effects = effects, Template = template, Name = name, Strain = strain,
                InputValue = inputValue, Price = ProductEconomy.Bound(composition, value), Quality = cut
                    ? (Quality)StrainLabels.OutputGrade((int)quality, strain != null, composition.Cuts) : quality
            };
            return new Recipe(blend?.Yield ?? 1, data, unpressed);
        }

        private static float FairInput(ProductDefinition source, BatchComposition composition)
        {
            float price = source.MarketValue > 0 ? source.MarketValue : source.BasePrice;
            if (source is not CustomProductDefinition) return Math.Clamp(price, 1f, 999f);
            if (ProductEconomy.For(source.ID) is { } band && composition.Cuts == 0) return band.Base;
            return ProductEconomy.Bound(composition, price);
        }

        // A preview can run several times for the same pair. Cache only the
        // overload metadata, and always recalculate against the live inputs.
        private static readonly Dictionary<(Type Calculator, Type Effect), (MethodInfo Method, Type List)> MixMethods = new();

        private static object? NativeMixerProperties(ProductDefinition source, ItemDefinition ingredient, BatchDescriptor? packet)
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

            var key = (calculator, effect.GetType());
            if (!MixMethods.TryGetValue(key, out var mix))
            {
                foreach (var method in calculator.GetMethods())
                {
                    if (!method.IsStatic || method.Name != "MixProperties" ||
                        method.GetParameters() is not { Length: 3 } args ||
                        !args[1].ParameterType.IsInstanceOfType(effect)) continue;
                    mix = (method, args[0].ParameterType);
                    MixMethods.Add(key, mix);
                    break;
                }
                if (mix.Method == null) return null;
            }
            if (packet != null)
            {
                if (PacketProperties(packet, mix.List) is not { } saved) return null;
                properties = saved;
            }
            return mix.Method.Invoke(null, new[] { properties, effect, drugType });
        }

        // Use S1API's save resolver, including custom properties. It returns a
        // managed list even on IL2CPP, where MixProperties needs a native list.
        private static readonly ConditionalWeakTable<BatchDescriptor, object[]> PacketEffects = new();

        private static object? PacketProperties(BatchDescriptor packet, Type listType)
        {
            if (!PacketEffects.TryGetValue(packet, out var effects))
            {
                var resolver = typeof(ProductDefinition).Assembly.GetType("S1API.Internal.Properties.PropertyResolver")
                    ?.GetMethod("ResolveToGamePropertiesById", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (resolver?.Invoke(null, new object[] { packet.Effects }) is not { } resolved) return null;
                effects = DispatchNative.Items(resolved).ToArray();
                if (!effects.Select(e => DispatchNative.ReadString(e, "ID"))
                    .SequenceEqual(packet.Effects, StringComparer.OrdinalIgnoreCase)) return null;
                PacketEffects.Add(packet, effects);
            }
            // Give every preview its own list. Never mutate the donor product.
            if (Activator.CreateInstance(listType) is not { } properties ||
                DispatchNative.Method(properties, "Add", 1) is not { } add) return null;
            foreach (var effect in effects) add.Invoke(properties, new[] { effect });
            return properties;
        }

        internal static string Describe(BatchComposition composition) => BatchIdentity.Describe(composition);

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
                data.InputValue is float inputs && (!float.IsFinite(inputs) || inputs is < 1 or > 1998) ||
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
            // Never substitute a different donor depending on local load order.
            // The original template and strain remain in the hash-checked JSON.
            string donor = BatchIdentity.Template(data.Composition.Primary);
            if (_kind == null || ItemManager.GetDefinition(donor) is not ProductDefinition template ||
                template is CustomProductDefinition) return null;
            Remember(id, data);
            var builder = new CustomProductDefinitionBuilder(id, _kind).WithRepresentationsFrom(template);
            string description = Describe(data.Composition);
            if (EffectPlan.FromBatch(data.Composition) is { } effect)
            {
                builder.WithEffectDurations(effect.Seconds, effect.Seconds);
                description += $" {effect.Activity.Name} — {effect.Activity.Hint}";
            }
            return builder.WithName(data.Name).WithDescription(description)
                .WithProductPrice(Quotes[id].Price).WithDefaultQuality(data.Quality).WithLegalStatus(LegalStatus.Illegal)
                .WithProperties(data.Effects.Select(effect => new EffectId(effect)).ToArray())
                .WithBaseAddictiveness((float)Math.Clamp(data.Composition.Substances.Sum(part =>
                    part.Value * HabitStrength(part.Key)), 0d, 1d))
                .WithValidPackaging(ItemManager.GetAllItemDefinitions().OfType<PackagingDefinition>().ToArray())
                .WithNativeMixerMap(ProductMixingMap.Methamphetamine).WithSaveProvider(ProviderId, 1, json);
        }

        private static ProductMixingOutputDefinition ContinueMix(ProductMixingOutput output)
        {
            var composition = Composition(output.SourceProductId);
            if (composition == null) return new ProductMixingOutputDefinition(output.MixName,
                output.SourceKind, Math.Clamp(output.SourcePrice, 1f, 550f));
            Remember(output.OutputId, composition);
            var band = ProductEconomy.ForBatch(composition);
            return new ProductMixingOutputDefinition(output.MixName, output.SourceKind,
                band.WithEffects(output.CalculateNativeValue(band.Base)));
        }

        internal static void Remember(string id, BatchDescriptor data)
        {
            // Keep the original descriptor verbatim for save identity and S1API's
            // digest. Migrate pre-130 prices only on the resulting definition.
            Quotes[id] = (ProductEconomy.Restore(data.Composition, data.Price, data.InputValue.HasValue),
                (float)Math.Round(data.Price));
            MixingJournalApp.Remember(id, data.InputValue, data.FromPress);
            Remember(id, data.Composition);
            WeedCuts.Register(id, data);
            if (ItemManager.GetDefinition(id) is CustomProductDefinition existing)
                ApplyPrice(existing, data.Composition);
        }

        private static void ApplyPrice(CustomProductDefinition product, BatchComposition composition)
        {
            float max = ProductEconomy.ForBatch(composition).Maximum;
            if (Quotes.TryGetValue(product.ID, out var quote))
                NativeProductPrices.Apply(product, quote.Price, max, quote.Previous);
            else NativeProductPrices.Apply(product, ProductEconomy.Bound(composition, product.BasePrice), max);
        }

        internal static void Remember(string id, BatchComposition composition)
        {
            if (MarketSaveData.Compositions is { } entries) entries[id] = composition;
            if (BlendRecipe.SpecialName(composition) is { } signature && HybridArt.Register(id, signature)) return;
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
                if (ItemManager.GetDefinition(pair.Key) is not CustomProductDefinition product) continue;
                ApplyPrice(product, pair.Value);
                if (OpioidCatalog.TryGetBatch(pair.Value.Primary, out var opioid, out _))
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
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public float? InputValue { get; set; }
            [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool FromPress { get; set; }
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
