using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using S1API.Items;
using S1API.Logging;
using Schedule2.Assets;
using Schedule2.Core.Lab;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using UnityEngine;
using ItemCreator = S1API.Items.Storable.ItemCreator;
using StorableItemDefinition = S1API.Items.Storable.StorableItemDefinition;

namespace Schedule2.Products
{
    internal static class PillBatches
    {
        internal const int StackLimit = PowderBrick.StackLimit;
        private const string PowderBag = "baggie", TwoCbMix = "two_cb_mix";
        internal const string Prefix = BatchTransfer.UnpressedPrefix;
        private static readonly Log Logger = new Log("Schedule2.PillPress");
        private static GameObject? _mdmaPouch;
        private static Sprite? _mdmaIcon;
        private static GameObject? _mixModel, _mixPouch;
        private static Sprite? _mixIcon;

        internal static Sprite? PowderIcon(string primary)
        {
            if (primary == LabProducts.TwoCb)
            {
                if (_mixIcon == null) _mixIcon = LabArt.Icon(TwoCbMix);
                return _mixIcon != null ? _mixIcon : ItemManager.GetDefinition(primary)?.Icon;
            }
            if (primary == LabProducts.Ecstasy)
            {
                if (_mdmaIcon == null) _mdmaIcon = SupplyPresentation.LoadIcon("mdma");
                if (_mdmaIcon != null) return _mdmaIcon;
            }
            return ItemManager.GetDefinition(PowderBag)?.Icon;
        }

        internal static string? UnpressedName(string substance) => substance switch
        {
            LabProducts.Ecstasy => "Unpressed MDMA",
            LabProducts.TwoCb => "Unpressed 2C-B",
            _ => substance == OpioidCatalog.Percs.ProductId ? "Unpressed Hyland Percs" : null
        };

        // Only the saved packet is a valid source. An empty bag, an unknown
        // packet or a different tablet's powder must never become a product.
        internal static BatchProducts.BatchDescriptor? Packet(string id) =>
            BatchTransfer.PressedId(id) != null &&
            LabSaveData.Unpressed?.TryGetValue(id, out var data) == true &&
            data?.Composition is { Substances.Count: 1, Cuts: >= 0 } mix && UnpressedName(mix.Primary) != null &&
            mix.Share(mix.Primary) > 0 && data.Effects is { Length: <= 8 } ? data : null;

        internal static BatchProducts.BatchDescriptor? Remixable(string id) =>
            Packet(id) is { Composition.Primary: LabProducts.TwoCb } data ? data : null;

        internal static ItemDefinition? CreateUnpressed(BatchProducts.Recipe recipe)
        {
            if (LabSaveData.Unpressed is not { } entries) return null;
            var data = recipe.Descriptor;
            string id = BatchTransfer.DescriptorId(Prefix, JsonConvert.SerializeObject(data, Formatting.None));
            var packet = Register(id, data);
            if (packet != null) entries[id] = data;
            return packet;
        }

        internal static bool RestoreFromHost(string id, BatchProducts.BatchDescriptor data)
        {
            if (UnpressedName(data.Composition.Primary) == null || Register(id, data) is not { } packet) return false;
            ItemManager.EnsureItemRegistered(packet);
            if (LabSaveData.Unpressed is { } entries) entries[id] = data;
            return true;
        }

        internal static void Restore(IReadOnlyDictionary<string, BatchProducts.BatchDescriptor> entries)
        {
            foreach (var pair in entries)
            {
                try { Register(pair.Key, pair.Value); }
                catch (Exception error)
                {
                    Logger.Warning($"Couldn't restore {pair.Key}: {error.GetBaseException().Message}");
                }
            }
        }

        private static ItemDefinition? Register(string id, BatchProducts.BatchDescriptor data)
        {
            if (ItemManager.GetDefinition(id) is StorableItemDefinition existing && existing is not S1API.Products.ProductDefinition)
                return existing;
            if (UnpressedName(data.Composition.Primary) is not { } label) return null;

            string primary = data.Composition.Primary;
            var bag = ItemManager.GetDefinition(PowderBag);
            var native = bag == null ? null : GameBridge.GetMember(bag, "S1ItemDefinition");
            var stored = native == null ? null : (GameBridge.GetMember(native, "StoredItem") as Component)?.gameObject;
            Sprite? icon = PowderIcon(primary);
            if (primary == LabProducts.TwoCb)
            {
                try
                {
                    if (_mixPouch == null && (SupplyPresentation.StoredItemTemplate() ?? stored) is { } template)
                    {
                        // Keep the packet distinct from the "two_cb" equipped tablet.
                        if (_mixModel == null) _mixModel = LabArt.Model(TwoCbMix, "powder_2cb", .25f);
                        _mixPouch = SupplyPresentation.TryReplaceMesh(template, _mixModel);
                    }
                    if (_mixPouch != null) stored = _mixPouch;
                }
                catch (Exception error) { Logger.Warning($"2C-B pouch: {error.GetBaseException().Message}"); }
            }
            else if (primary == LabProducts.Ecstasy)
            {
                if (_mdmaPouch == null && SupplyPresentation.StoredItemTemplate() is { } template)
                    _mdmaPouch = SupplyPresentation.TryReplaceMesh(template, BundleLoader.LoadAuthoredPrefab("mdma"));
                stored = _mdmaPouch != null ? _mdmaPouch : stored;
            }

            string action = data.Composition.Primary == LabProducts.TwoCb
                ? "Mix again in the first slot or press into" : "Press into";
            var builder = ItemCreator.CreateBuilder()
                .WithBasicInfo(id, $"{label} Mix", $"{action} {data.Name}. {BatchProducts.Describe(data.Composition)}. A full batch can go straight into the Brick Press.",
                    ItemCategory.Ingredient)
                .WithStackLimit(StackLimit).WithPricing(0f, 0f).WithLegalStatus(LegalStatus.Illegal);
            if (icon != null) builder.WithIcon(icon);
            if (stored != null) builder.WithStoredItem(stored);
            return builder.Build();
        }
    }
}
