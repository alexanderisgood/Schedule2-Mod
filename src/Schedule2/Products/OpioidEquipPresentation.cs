using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using MelonLoader;
using S1API.Entities;
using S1API.Logging;
using S1API.Products;
using Schedule2.Core.Opioids;
using Schedule2.Core.Performance;
using UnityEngine;

namespace Schedule2.Products
{
    internal static class OpioidEquipPresentation
    {
        private const string PromptManagerType = "ScheduleOne.UI.Input.InputPromptsManager";
        private static readonly Log Logger = new Log("Schedule2.OpioidEquip");
        private static readonly Vector3 BottlePosition = new(.205f, -.175f, .415f);
        private static readonly Vector3 TabletPosition = new(.19f, -.17f, .43f);
        private static object? _watcher;
        private static string? _promptId;
        private static string? _previousPromptOverride;

        internal static void Start()
        {
            Stop();
            _watcher = MelonCoroutines.Start(WatchEquipment());
        }

        internal static void Stop()
        {
            if (_watcher != null) MelonCoroutines.Stop(_watcher);
            _watcher = null;
            RestoreConsumeHint();
        }

        // IL2CPP exposes PlayerInventory.Equippable through the base-class wrapper.
        private static Component? ProductComponent(Component root) =>
            GameBridge.GetNativeComponent(root.gameObject, "ScheduleOne.Product.Product_Equippable") as Component;

        internal static void ConfigurePrefab(ProductDefinition definition, OpioidTier tier)
        {
            if (tier != OpioidTier.Codeine) return;
            try
            {
                object? native = GameBridge.NativeProduct(definition);
                if (native == null || GameBridge.GetMember(native, "Equippable") is not Component prefab ||
                    ProductComponent(prefab) is not { } equip ||
                    GameBridge.GetMember(equip, "ModelContainer") is not Transform model ||
                    !model.name.StartsWith("opioid_", StringComparison.Ordinal)) return;

                // S1API replaces the visual child. The original viewmodel still carries
                // the native product's pose, which rotates a bottle onto its side.
                SetMember(equip, "localPosition", BottlePosition);
                SetMember(equip, "localEulerAngles", Vector3.zero);
                SetMember(equip, "localScale", Vector3.one);
            }
            catch (Exception exception)
            {
                Logger.Warning($"Could not configure '{definition.ID}': {exception.GetBaseException().Message}");
            }
        }

        private static IEnumerator WatchEquipment()
        {
            Component? inventory = null;
            Component? previous = null;
            Component? product = null;
            Transform? model = null;
            GameObject? drink = null;
            Component? scannedRig = null;
            Component? lastAvatarProp = null;
            bool reportedError = false;
            float nextCheck = 0, retryRigAt = 0;
            var idle = new WaitForSecondsRealtime(.1f);
            WaitForSecondsRealtime? wait = null;
            while (true)
            {
                yield return wait;
                using var timing = FrameTiming.Measure(FrameArea.Equipment);
                float now = Time.unscaledTime;
                if (now < nextCheck) continue;
                wait = idle;
                try
                {
                    if (inventory == null)
                    {
                        inventory = GameBridge.NativeSingleton("ScheduleOne.PlayerScripts.PlayerInventory") as Component;
                        if (inventory == null) continue;
                        Logger.Msg("Watching the local inventory for equipped products.");
                    }

                    var current = GameBridge.GetMember(inventory, "Equippable") as Component;
                    if (current != previous)
                    {
                        RestoreConsumeHint();
                        previous = current;
                        model = null;
                        drink = null;
                        scannedRig = null;
                        product = current == null ? null : ProductComponent(current);
                        if (product == null) continue;
                        var item = GameBridge.GetMember(inventory, "EquippedItem");
                        var id = item == null ? null : GameBridge.GetMember(item, "ID") as string;
                        var visual = GameBridge.GetMember(product, "ModelContainer") as Transform;
                        string? visualName = visual != null ? visual.name : null;
                        var tier = OpioidCatalog.ResolveTier(id);
                        if (tier == null && visualName != null)
                        {
                            foreach (var spec in OpioidCatalog.All)
                            {
                                if (!visualName.StartsWith(spec.VisualAssetName, StringComparison.Ordinal)) continue;
                                tier = spec.Tier;
                                break;
                            }
                        }
                        string? labProduct = LabProducts.HeldProduct(id, visualName);
                        if (tier == null && labProduct == null)
                        {
                            product = null;
                            continue;
                        }

                        if (labProduct != null && visual != null) PositionHeldProduct(product, visual, TabletPosition);
                        if (tier == OpioidTier.Codeine && visual != null)
                        {
                            model = visual;
                            PositionHeldProduct(product, model, BottlePosition);
                        }
                        string verb = tier switch
                        {
                            OpioidTier.Codeine => "Drink",
                            OpioidTier.Percs => "Take",
                            _ when labProduct != null => "Take",
                            _ => "Use"
                        };
                        SetConsumeHint(product, verb);
                    }

                    if (product == null || current == null) continue;
                    if (lastAvatarProp == null) HideLocalAvatarProp(ref lastAvatarProp);
                    if (model == null) continue;

                    // Only the bottle needs frame-aligned checks for the native gesture.
                    wait = null;
                    nextCheck = now + .033f;
                    bool consuming = GameBridge.GetMember(product, "consumingInProgress") as bool?
                        ?? !model.gameObject.activeSelf;
                    // Some rigs have no replacement prop. Retry those slowly while idle,
                    // but inspect a new rig or an actual drink immediately.
                    if (drink == null && GameBridge.GetMember(product, "consumeAnimation") is Component animation &&
                        animation != null && (animation != scannedRig || consuming || now >= retryRigAt))
                    {
                        scannedRig = animation;
                        retryRigAt = now + .5f;
                        drink = GameBridge.Hierarchy(animation.transform)
                            .FirstOrDefault(node => node.name == OpioidConsumption.DrinkPropName)?.gameObject;
                    }
                    if (drink != null && drink.activeSelf != consuming) drink.SetActive(consuming);
                }
                catch (Exception exception)
                {
                    if (!reportedError) Logger.Warning($"Equipped product: {exception.GetBaseException()}");
                    reportedError = true;
                }
            }
        }

        private static void PositionHeldProduct(Component product, Transform model, Vector3 position)
        {
            var root = product.transform;
            root.localPosition = position;
            root.localRotation = Quaternion.identity;
            root.localScale = Vector3.one;
            int layer = LayerMask.NameToLayer("Viewmodel");
            if (layer >= 0)
                foreach (Transform part in GameBridge.Hierarchy(model)) part.gameObject.layer = layer;
        }

        private static void HideLocalAvatarProp(ref Component? previous)
        {
            if (Player.Local is not { } player || GameBridge.GetMember(player, "S1Player") is not { } native ||
                GameBridge.GetMember(native, "Avatar") is not Component avatar || avatar == null ||
                GameBridge.GetMember(avatar, "CurrentEquippable") is not Component prop || prop == null ||
                prop == previous) return;
            string? path = GameBridge.GetMember(prop, "AssetPath") as string;
            if (path?.StartsWith("S1API/ProductPresentation/schedule2:", StringComparison.OrdinalIgnoreCase) != true &&
                !prop.name.StartsWith("schedule2:", StringComparison.OrdinalIgnoreCase)) return;

            previous = prop;
            foreach (Renderer renderer in GameBridge.ComponentsInHierarchy<Renderer>(prop.transform))
                renderer.forceRenderingOff = true;
        }

        private static void SetConsumeHint(Component equip, string verb)
        {
            if (GameBridge.GetMember(equip, "_consumeInputPrompt") is not { } stock ||
                GameBridge.GetMember(stock, "Id") is not string id || string.IsNullOrEmpty(id) ||
                GameBridge.NativeSingleton(PromptManagerType) is not { } manager) return;

            if (GameBridge.GetMember(manager, "_promptTextOverrides") is { } overrides &&
                AccessTools.Method(overrides.GetType(), "ContainsKey", new[] { typeof(string) })
                    ?.Invoke(overrides, new object[] { id }) is true)
            {
                _previousPromptOverride = overrides.GetType().GetProperty("Item", new[] { typeof(string) })
                    ?.GetValue(overrides, new object[] { id }) as string;
            }

            // The prompt manager owns the active panel and its text. A different
            // descriptor asset with the same panel ID can still render the cached label.
            _promptId = id;
            string label = $"(Hold) {verb}";
            UpdatePrompt(manager, id, label);
        }

        private static void RestoreConsumeHint()
        {
            if (_promptId is not { } id) return;
            string? previousOverride = _previousPromptOverride;
            _promptId = null;
            _previousPromptOverride = null;

            if (GameBridge.NativeSingleton(PromptManagerType) is not { } manager) return;
            if (previousOverride != null)
            {
                UpdatePrompt(manager, id, previousOverride);
                return;
            }

            if (GameBridge.GetMember(manager, "_promptTextOverrides") is { } overrides)
                AccessTools.Method(overrides.GetType(), "Remove", new[] { typeof(string) })
                    ?.Invoke(overrides, new object[] { id });
            AccessTools.Method(manager.GetType(), "RefreshInputPrompts", Type.EmptyTypes)?.Invoke(manager, null);
        }

        private static void UpdatePrompt(object manager, string id, string label)
        {
            var type = manager.GetType();
            var update = AccessTools.Method(type, "UpdateDisplayTextOverride", new[] { typeof(string), typeof(string) })
                ?? throw new MissingMethodException(type.Name, "UpdateDisplayTextOverride");
            update.Invoke(manager, new object[] { id, label });
            AccessTools.Method(type, "RefreshInputPrompts", Type.EmptyTypes)?.Invoke(manager, null);
        }

        private static void SetMember(object target, string name, object value)
        {
            var type = target.GetType();
            var property = AccessTools.Property(type, name);
            if (property?.CanWrite == true) property.SetValue(target, value);
            else if (AccessTools.Field(type, name) is { } field) field.SetValue(target, value);
            else throw new MissingMemberException(type.Name, name);
        }
    }
}
