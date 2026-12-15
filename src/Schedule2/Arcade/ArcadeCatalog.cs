using System;
using S1API.Items;
using S1API.Leveling;
using S1API.Logging;
using S1API.Shops;
using Schedule2.Core.Arcade;
using Schedule2.Products;
using UnityEngine;
using Object = UnityEngine.Object;
using ItemCreator = S1API.Items.Storable.ItemCreator;
using Storable = S1API.Items.Storable.StorableItemDefinition;

namespace Schedule2.Arcade
{
    internal static class ArcadeCatalog
    {
        private const string Uzi = "schedule2_uzi", Rpg = "schedule2_rpg";
        private static readonly Log Logger = new Log("Schedule2.Arcade");

        internal static ArcadeItem Resolve(string? id) => id switch
        {
            Uzi => ArcadeItem.Uzi,
            Rpg => ArcadeItem.Rpg,
            _ => ArcadeItem.None
        };

        internal static void Register()
        {
            Register(Uzi, "Uzi", "Rattler. Hold for a burst. Its blue strip refills after a short break.",
                "arcade_uzi", Rank.Enforcer, 12500);
            Register(Rpg, "RPG", "Eviction Notice. A bright trail, a big fireball. Wait for the strip to refill.",
                "arcade_rpg", Rank.Kingpin, 85000);
        }

        private static void Register(string id, string name, string note, string asset, Rank rank, int price)
        {
            ArcadeArt? art = null;
            Sprite? icon = null;
            GameObject? shelf = null, prefab = null;
            bool built = false;
            try
            {
                // S1API rehydrates preserved definitions before save contents. Do not create a
                // second prefab, shop entry or icon when a player goes back to the main menu.
                if (ItemManager.GetDefinition(id) is Storable existing)
                {
                    ItemManager.PreserveRuntimeItem(existing);
                    return;
                }

                var assembly = typeof(ArcadeCatalog).Assembly;
                string prefix = "Schedule2.Resources.Arcade." + asset;
                icon = S1API.Utils.ImageUtils.LoadImageFromResource(assembly, prefix + ".png", 100f, FilterMode.Bilinear);
                if (icon == null) throw new InvalidOperationException($"Missing {asset} icon.");
                using var stream = assembly.GetManifestResourceStream(prefix + ".s2m") ??
                    throw new InvalidOperationException($"Missing {asset} mesh.");
                art = new ArcadeArt(stream, name);
                var kind = Resolve(id);
                var equip = ItemCreator.CreateEquippableBuilder().CreateViewmodelEquippable(id)
                    .WithInteraction(false, false)
                    .WithViewmodelTransform(ArcadeArt.Position(kind), ArcadeArt.Angles(kind), Vector3.one)
                    .Build();
                if (GameBridge.GetMember(equip, "S1Equippable") is not Component native || native == null)
                    throw new InvalidOperationException("S1API did not create the viewmodel.");
                prefab = native.gameObject;
                art.Attach(native.transform, kind, true);

                shelf = new GameObject(id + " stored");
                shelf.transform.SetParent(OpioidConsumption.PrefabStorage, false);
                art.Attach(shelf.transform, kind, false);
                var definition = ItemCreator.CreateBuilder()
                    .WithBasicInfo(id, name, note, ItemCategory.Equipment)
                    .WithStackLimit(1).WithPricing(price, .5f).WithLegalStatus(LegalStatus.Illegal)
                    .WithRequiredRank(new FullRank(rank, 1)).WithIcon(icon)
                    .WithEquippable(equip).WithStoredItem(shelf).Build();
                built = true;
                ItemManager.PreserveRuntimeItem(definition);
                Logger.Msg($"Registered {id} with a held model, storage model and icon.");
            }
            catch (Exception ex)
            {
                Logger.Warning($"Could not register {name}: {ex.GetBaseException().Message}");
                // Preserve any prefab already accepted by the native registry, even if
                // S1API reported an error while wrapping it.
                if (built || (icon == null && art == null) || ItemManager.GetDefinition(id) != null) return;
                if (prefab != null) Object.Destroy(prefab);
                if (shelf != null) Object.Destroy(shelf);
                art?.Dispose();
                if (icon != null)
                {
                    if (icon.texture != null) Object.Destroy(icon.texture);
                    Object.Destroy(icon);
                }
            }
        }

        internal static bool TryStock()
        {
            var shop = OpioidRegistry.FindOscarShop();
            if (shop == null)
            {
                // S1API caches even an empty AllShops during joins. Allow the next
                // bounded retry to see a store created after that first lookup.
                HarmonyLib.AccessTools.Method(typeof(ShopManager), "InvalidateCache")?.Invoke(null, null);
                return false;
            }
            bool complete = true;
            foreach (string id in new[] { Uzi, Rpg })
            {
                if (shop.HasItem(id)) continue;
                if (ItemManager.GetDefinition(id) is Storable item && shop.AddItem(item))
                    Logger.Msg($"Stocked {item.Name} at {shop.Name}.");
                else complete = false;
            }
            return complete;
        }
    }
}
