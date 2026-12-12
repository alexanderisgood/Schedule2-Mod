using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using S1API.Entities;
using S1API.Logging;
using S1API.Products;
using Schedule2.Core.Opioids;
using UnityEngine;

namespace Schedule2.Products
{
    internal static class OpioidEquipPresentation
    {
        private const string PromptManagerType = "ScheduleOne.UI.Input.InputPromptsManager";
        private static readonly Log Logger = new Log("Schedule2.OpioidEquip");
        private static readonly Vector3 BottlePosition = new(.205f, -.175f, .415f);
        private static readonly Vector3 TabletPosition = new(.19f, -.17f, .43f);
        private static readonly MethodInfo GetComponent = typeof(GameObject).GetMethods()
            .Single(method => method.Name == nameof(GameObject.GetComponent) &&
                method.IsGenericMethodDefinition && method.GetParameters().Length == 0);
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

        private static Component? ProductComponent(Component root)
        {
            var type = GameBridge.GetGameType("ScheduleOne.Product.Product_Equippable")
                ?? throw new TypeLoadException("Product_Equippable");
            // IL2CPP exposes PlayerInventory.Equippable through the base-class wrapper.
            return GetComponent.MakeGenericMethod(type).Invoke(root.gameObject, null) as Component;
        }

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
            Transform? drink = null;
            Component? lastAvatarProp = null;
            bool reportedError = false;
            float nextCheck = 0;
            float inspectAt = float.PositiveInfinity;
            bool inspected = false;
            while (true)
            {
                yield return null;
                if (Time.unscaledTime < nextCheck) continue;
                nextCheck = Time.unscaledTime + (model == null ? .1f : .033f);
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
                        product = current == null ? null : ProductComponent(current);
                        if (product == null) continue;
                        var item = GameBridge.GetMember(inventory, "EquippedItem");
                        var id = item == null ? null : GameBridge.GetMember(item, "ID") as string;
                        var visual = GameBridge.GetMember(product, "ModelContainer") as Transform;
                        var tier = OpioidCatalog.ResolveTier(id) ?? OpioidCatalog.All
                            .FirstOrDefault(spec => visual != null &&
                                visual.name.StartsWith(spec.VisualAssetName, StringComparison.Ordinal))?.Tier;
                        string? labProduct = LabProducts.HeldProduct(id, visual?.name);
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
                            if (!inspected) inspectAt = Time.unscaledTime + .35f;
                        }
                        Logger.Msg($"Equipped {id ?? tier.ToString()}, model '{visual?.name}', " +
                            $"root {product.transform.localPosition}, rotation {product.transform.localEulerAngles}.");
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
                    if (model != null && Time.unscaledTime >= inspectAt)
                    {
                        inspected = true;
                        inspectAt = float.PositiveInfinity;
                        InspectRig(inventory, product);
                    }
                    if (lastAvatarProp == null) HideLocalAvatarProp(ref lastAvatarProp);
                    if (model == null) continue;
                    if (drink == null && GameBridge.GetMember(product, "consumeAnimation") is Component animation &&
                        animation != null)
                    {
                        drink = GameBridge.Hierarchy(animation.transform)
                            .FirstOrDefault(node => node.name == OpioidConsumption.DrinkPropName);
                        if (drink != null)
                            Logger.Msg($"Drinking rig '{animation.name}', prop at {drink.position}, held at {model.position}.");
                    }
                    if (drink != null)
                    {
                        bool consuming = GameBridge.GetMember(product, "consumingInProgress") as bool?
                            ?? !model.gameObject.activeSelf;
                        if (drink.gameObject.activeSelf != consuming) drink.gameObject.SetActive(consuming);
                    }
                }
                catch (Exception exception)
                {
                    if (!reportedError) Logger.Warning($"Equipped product: {exception.GetBaseException()}");
                    reportedError = true;
                }
            }
        }

        private static void InspectRig(Component inventory, Component product)
        {
            var root = GameBridge.GetMember(inventory, "EquipContainer") as Transform ?? product.transform;
            var states = product.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(property => property.PropertyType == typeof(bool)).Select(property => property.Name);
            Logger.Msg($"Codeine equipment states: {string.Join(", ", states)}.");
            foreach (Renderer mesh in GameBridge.ComponentsInHierarchy<Renderer>(root))
            {
                var part = mesh.transform;
                if (part.name != OpioidConsumption.DrinkPropName && !mesh.gameObject.activeInHierarchy) continue;
                Logger.Msg($"Equip mesh '{part.parent?.name}/{part.name}', enabled={mesh.enabled}, " +
                    $"active={mesh.gameObject.activeInHierarchy}, layer={mesh.gameObject.layer}, " +
                    $"position={root.InverseTransformPoint(part.position)}, scale={part.lossyScale}.");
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
            Logger.Msg($"Hid the local avatar's '{prop.name}' at {prop.transform.position}.");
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
            Logger.Msg($"Set native prompt '{id}' to '{label}'.");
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
