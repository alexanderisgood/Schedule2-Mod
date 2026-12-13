using System;
using System.Linq;
using HarmonyLib;
using S1API.Items;
using S1API.Logging;
using Schedule2.Core.Boards;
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
        internal const string Id = BoardMount.Afterburner;
        internal const string DonorId = BoardMount.Gold;
        internal const string HandMarker = "Schedule2.Afterburner.Mount";
        internal const string HandType = "ScheduleOne.Skating.Skateboard_Equippable";
        internal const string AlternateHandType = "ScheduleOne.Equipping.Skateboard_Equippable";
        private const string AvatarPath = "Schedule2/Afterburner/Held";
        private const string Name = "Afterburner", Seller = "ScheduleOne.Dialogue.DialogueController_SkateboardSeller";
        private const float Price = 10000;
        private static readonly Log Logger = new("Schedule2.Afterburner");

        internal static void Install()
        {
            var harmony = new HarmonyLib.Harmony("schedule2.afterburner");
            try
            {
                var hand = GameBridge.GetGameType(HandType) ?? GameBridge.GetGameType(AlternateHandType);
                if (hand != null && AccessTools.Method(hand, "OnMount") is { } mount)
                    harmony.Patch(mount, postfix: new HarmonyMethod(typeof(BoardCatalog), nameof(Mounted)));
                else Logger.Warning("Skateboard OnMount unavailable. Watching the local equipment instead.");
            }
            catch (Exception ex)
            {
                Logger.Warning($"Skateboard OnMount hook unavailable. {ex.GetBaseException().Message}");
            }

            // Jeff's boards use dialogue options, not the ordinary ShopInterface.
            if (GameBridge.GetGameType(Seller) is not { } seller ||
                AccessTools.Method(seller, "ModifyChoiceList") is not { } method)
            {
                Logger.Warning("Shred Shack dialogue was not found.");
                return;
            }
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BoardCatalog), nameof(Offer)));
        }

        private static void Mounted(object __instance)
        {
            try
            {
                if (BoostBoard.Loaded && __instance is Component hand && hand != null)
                    BoostBoard.Mounted(hand);
            }
            catch (Exception ex) { Logger.Warning($"Could not read the skateboard mount. {ex.GetBaseException().Message}"); }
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
            if (ItemManager.GetDefinition(DonorId) is not Storable source) return null;
            object template = Native(source);
            if (GameBridge.GetMember(template, "Equippable") is not Component original ||
                GameBridge.GetMember(template, "StoredItem") is not Component storage) return null;

            // Keep the native equip, storage footprint and network spawn path.
            // The hand model, avatar prop and shelf item are separate prefabs.
            GameObject? held = null, stored = null;
            BoardSkin? hand = null, shelf = null;
            Sprite? icon = null;
            try
            {
                held = Object.Instantiate(original.gameObject, OpioidConsumption.PrefabStorage);
                held.name = Id;
                held.SetActive(true);
                // A non-rendering child survives cloning and disabling the hand.
                // Never add it to the shared gold network prefab.
                new GameObject(HandMarker).transform.SetParent(held.transform, false);
                var equip = GameBridge.GetNativeComponent(held, HandType) ??
                    GameBridge.GetNativeComponent(held, AlternateHandType) ??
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
                    .WithBasicInfo(Id, Name, "Left Shift boosts on the ground or in mid-air. Hold to repeat after 1 second. Hold Space to rocket jump every 3 seconds.", source.Category)
                    .WithStackLimit(1).WithPricing(Price, .5f).WithRequiredRank(null)
                    .WithIcon(icon).WithStoredItem(stored).Build();
                Set(Native(item), "Equippable", equip);
                ItemManager.PreserveRuntimeItem(item);
                RegisterAvatar(equip);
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

        private static void RegisterAvatar(object equip)
        {
            // The game replicates AvatarEquippable.AssetPath to observers. Changing
            // ModelContainer alone only changes the rider's first-person view.
            GameObject? clone = null;
            BoardSkin? skin = null;
            try
            {
                if (GameBridge.GetMember(equip, "AvatarEquippable") is not Component template || template == null)
                    throw new InvalidOperationException("Missing skateboard avatar prop.");
                var prefab = AvatarEquippableRegistry.GetRegisteredPrefab(AvatarPath);
                if (prefab == null)
                {
                    prefab = clone = Object.Instantiate(template.gameObject, OpioidConsumption.PrefabStorage);
                    clone.name = Name + " avatar";
                    clone.SetActive(true);
                    skin = new BoardSkin(clone.transform, false);
                }
                var prop = GameBridge.GetNativeComponent(prefab, "ScheduleOne.AvatarFramework.Equipping.AvatarEquippable")
                    ?? throw new InvalidOperationException("Missing AvatarEquippable on the skateboard prop.");
                Set(prop, "AssetPath", AvatarPath);
                if (clone != null && !AvatarEquippableRegistry.RegisterAvatarEquippable(AvatarPath, clone))
                    throw new InvalidOperationException("Could not register the skateboard avatar prop.");
                Set(equip, "AvatarEquippable", prop);
            }
            catch (Exception error)
            {
                // Keep the native prop on older builds. Never change the original
                // path or destroy a registered prefab another instance can resolve.
                if (clone != null && AvatarEquippableRegistry.GetRegisteredPrefab(AvatarPath) != clone)
                {
                    skin?.Dispose();
                    Object.Destroy(clone);
                }
                Logger.Warning($"Afterburner avatar unavailable. {error.GetBaseException().Message}");
            }
        }
    }

    // Hide just the deck meshes on this instance. Keep the rider, colliders,
    // suspension, mounting animation and networked transform intact.
    internal sealed class BoardSkin : IDisposable
    {
        private readonly MeshRenderer[] _old;
        private readonly GameObject _anchor;
        private readonly bool _ride;
        internal readonly BoostArt Art;
        internal readonly Transform Root;

        internal BoardSkin(Transform root, bool ride)
        {
            Root = root;
            _ride = ride;
            var visuals = ride ? GameBridge.GetNativeComponent(root.gameObject, "ScheduleOne.Skating.SkateboardVisuals") : null;
            var pivot = visuals == null ? root : GameBridge.GetMember(visuals, "Board") as Transform ?? root;
            var animator = GameBridge.ComponentAbove<Animator>(root);
            _old = GameBridge.ComponentsInHierarchy<MeshRenderer>(root)
                .Where(mesh => (ride ? !mesh.forceRenderingOff : mesh.enabled) &&
                    (GameBridge.ComponentAbove<Animator>(mesh) == animator ||
                    pivot != root && mesh.transform.IsChildOf(pivot)))
                .ToArray();
            _anchor = new GameObject("Afterburner deck");
            _anchor.layer = _old.Length > 0 ? _old[0].gameObject.layer : pivot.gameObject.layer;
            _anchor.transform.SetParent(pivot, false);
            try
            {
                if (!ride) FitStoredOrHeldModel();
                Art = new BoostArt(_anchor.transform, ride);
                // Native visibility updates can re-enable individual deck parts
                // after spawn. Leave those flags under the game's control.
                foreach (var mesh in _old)
                {
                    if (ride) mesh.forceRenderingOff = true;
                    else mesh.enabled = false;
                }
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
            foreach (var mesh in _old)
            {
                if (mesh == null) continue;
                if (_ride) mesh.forceRenderingOff = false;
                else mesh.enabled = true;
            }
            if (_anchor != null)
            {
                // Unity defers Destroy. Don't include our own geometry in a
                // second skin if this instance is re-equipped in the same frame.
                _anchor.SetActive(false);
                _anchor.transform.SetParent(null, false);
            }
            Art.Dispose();
            if (_anchor != null) Object.Destroy(_anchor);
        }
    }
}
