using System;
using System.Linq;
using HarmonyLib;
using S1API.Items;
using S1API.Logging;
using Schedule2.Logistics;
using Schedule2.Products;
using UnityEngine;
using ItemCreator = S1API.Items.Storable.ItemCreator;
using Storable = S1API.Items.Storable.StorableItemDefinition;
using Object = UnityEngine.Object;

namespace Schedule2.Boards
{
    internal static class BoardCatalog
    {
        internal const string Id = "schedule2_afterburner";
        private const string Name = "Afterburner", Seller = "ScheduleOne.Dialogue.DialogueController_SkateboardSeller";
        private const float Price = 10000;
        private static readonly Log Logger = new("Schedule2.Afterburner");

        internal static void Install()
        {
            // Jeff's boards use dialogue options, not the ordinary ShopInterface.
            if (GameBridge.GetGameType(Seller) is not { } seller ||
                AccessTools.Method(seller, "ModifyChoiceList") is not { } method)
            {
                Logger.Warning("Shred Shack dialogue was not found.");
                return;
            }
            new HarmonyLib.Harmony("schedule2.afterburner").Patch(method,
                prefix: new HarmonyMethod(typeof(BoardCatalog), nameof(Offer)));
        }

        private static void Offer(object __instance)
        {
            try
            {
                if (!BoostBoard.Loaded || GameBridge.GetMember(__instance, "Options") is not { } options ||
                    DispatchNative.Method(options, "Add", 1) is not { } add) return;
                foreach (object entry in DispatchNative.Items(options))
                    if (GameBridge.GetMember(entry, "Item") is { } existing &&
                        GameBridge.GetMember(existing, "ID") as string == Id) return;
                if (Register() is not { } item) return;
                var option = Activator.CreateInstance(add.GetParameters()[0].ParameterType)!;
                Set(option, "Item", Native(item));
                Set(option, "Name", Name);
                Set(option, "Price", Price);
                Set(option, "IsAvailable", true);
                Set(option, "NotAvailableReason", string.Empty);
                add.Invoke(options, new[] { option });
                Logger.Msg("Added Afterburner to the Shred Shack for $10,000.");
            }
            catch (Exception ex) { Logger.Warning($"Could not offer the Afterburner at Shred Shack. {ex.GetBaseException().Message}"); }
        }

        private static void Set(object target, string name, object value)
        {
            if (!DispatchNative.SetMember(target, name, value))
                throw new MissingMemberException(target.GetType().Name, name);
        }

        private static object Native(Storable item) => GameBridge.GetMember(item, "S1StorableItemDefinition") ??
            throw new MissingMemberException("S1StorableItemDefinition");

        internal static Storable? Register()
        {
            if (ItemManager.GetDefinition(Id) is Storable existing)
            {
                ItemManager.PreserveRuntimeItem(existing);
                return existing;
            }
            if (ItemManager.GetDefinition("goldenskateboard") is not Storable source) return null;
            object template = Native(source);
            if (GameBridge.GetMember(template, "Equippable") is not Component original ||
                GameBridge.GetMember(template, "StoredItem") is not Component storage) return null;

            // Keep the native equip and network spawn path. Only our own private
            // held and storage prefabs have replacement meshes. The stored clone
            // retains its footprint and shelf-placement data.
            GameObject? held = null, stored = null;
            BoardSkin? hand = null, shelf = null;
            Sprite? icon = null;
            try
            {
                held = Object.Instantiate(original.gameObject, OpioidConsumption.PrefabStorage);
                held.name = Id;
                held.SetActive(true);
                var equip = GameBridge.GetNativeComponent(held, "ScheduleOne.Skating.Skateboard_Equippable") ??
                    GameBridge.GetNativeComponent(held, "ScheduleOne.Equipping.Skateboard_Equippable") ??
                    // The IL2CPP runtime lacks Unity's string exception constructor.
                    // A reference to it prevents the entire method from compiling.
                    throw new InvalidOperationException("The held board has no Skateboard_Equippable component.");
                var container = GameBridge.GetMember(equip, "ModelContainer") as Transform ?? held.transform;
                hand = new BoardSkin(container, false);
                stored = Object.Instantiate(storage.gameObject, OpioidConsumption.PrefabStorage);
                stored.name = Name + " stored";
                stored.SetActive(true);
                shelf = new BoardSkin(stored.transform, false);
                icon = BoostArt.CreateIcon();
                var item = ItemCreator.CloneFrom(source)
                    .WithBasicInfo(Id, Name, "Left Shift fires the booster. Hold Space for a rocket jump. Recharges in 3 seconds.", source.Category)
                    .WithStackLimit(1).WithPricing(Price, .5f).WithRequiredRank(null)
                    .WithIcon(icon).WithStoredItem(stored).Build();
                Set(Native(item), "Equippable", equip);
                ItemManager.PreserveRuntimeItem(item);
                Logger.Msg("Registered Afterburner skateboard.");
                return item;
            }
            catch
            {
                if (ItemManager.GetDefinition(Id) != null) ItemManager.UnregisterItem(Id);
                hand?.Dispose();
                shelf?.Dispose();
                if (held != null) Object.Destroy(held);
                if (stored != null) Object.Destroy(stored);
                if (icon != null)
                {
                    if (icon.texture != null) Object.Destroy(icon.texture);
                    Object.Destroy(icon);
                }
                throw;
            }
        }
    }

    // Hide just the deck meshes on this instance. Keep the rider, colliders,
    // suspension, mounting animation and networked transform intact.
    internal sealed class BoardSkin : IDisposable
    {
        private readonly MeshRenderer[] _old;
        private readonly GameObject _anchor;
        internal readonly BoostArt Art;
        internal readonly Transform Root;

        internal BoardSkin(Transform root, bool ride)
        {
            Root = root;
            var visuals = ride ? GameBridge.GetNativeComponent(root.gameObject, "ScheduleOne.Skating.SkateboardVisuals") : null;
            var pivot = visuals == null ? root : GameBridge.GetMember(visuals, "Board") as Transform ?? root;
            _old = GameBridge.ComponentsInHierarchy<MeshRenderer>(root)
                .Where(mesh => mesh.enabled && mesh.GetComponentInParent<Animator>() == root.GetComponentInParent<Animator>())
                .ToArray();
            _anchor = new GameObject("Afterburner deck");
            _anchor.layer = _old.Length > 0 ? _old[0].gameObject.layer : pivot.gameObject.layer;
            _anchor.transform.SetParent(pivot, false);
            try
            {
                if (!ride) FitStoredOrHeldModel();
                Art = new BoostArt(_anchor.transform, ride);
                foreach (var mesh in _old) mesh.enabled = false;
            }
            catch
            {
                Object.Destroy(_anchor);
                throw;
            }
        }

        private void FitStoredOrHeldModel()
        {
            // Choose the longest visible part as the alignment reference. Mesh
            // bounds work even while the prefab is under an inactive parent.
            float longest = 0;
            foreach (var renderer in _old)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                Bounds bounds = filter.sharedMesh.bounds;
                var size = bounds.size;
                float length = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                if (length <= longest) continue;
                longest = length;
                Transform t = _anchor.transform;
                t.SetParent(renderer.transform, false);
                t.localPosition = bounds.center;
                t.localRotation = Quaternion.LookRotation(length == size.x ? Vector3.right :
                    length == size.y ? Vector3.up : Vector3.forward,
                    size.y < size.x && size.y < size.z ? Vector3.up : size.x < size.z ? Vector3.right : Vector3.forward);
                t.localScale = Vector3.one * (length / .9f);
            }
        }

        public void Dispose()
        {
            foreach (var mesh in _old) if (mesh != null) mesh.enabled = true;
            Art.Dispose();
            if (_anchor != null) Object.Destroy(_anchor);
        }
    }
}
