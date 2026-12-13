using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using S1API.Items;
using S1API.Logging;
using S1API.Products;
using Schedule2.Core.Lab;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Products
{
    internal static class ProductPackaging
    {
        private const string Station = "ScheduleOne.ObjectScripts.PackagingStation";
        private const string StationMk2 = "ScheduleOne.Packaging.PackagingStationMk2";
        internal const float RockScale = .46f;
        internal static ProductPresentationTransform PairedTablets => Loose(PackagingModel.TwoCb);

        internal static ProductPresentationTransform Loose(PackagingModel model) =>
            new(new Vector3(0, model.CentreOffset, 0), Vector3.zero,
                new Vector3(model.Scale, model.VerticalScale, model.Scale));

        private const string ProductItem = "ScheduleOne.Product.ProductItemInstance";
        private static readonly Log Logger = new("Schedule2.Packaging");
        private static readonly HashSet<string> LabInputs = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> Strains = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Reported = new();
        private static readonly Dictionary<PackagingModel, (ProductPackagingContentProfile Bag,
            ProductPackagingContentProfile Jar, ProductPackagingContentProfile Brick)> Profiles = new();
        private static ProductPackagingContentProfile? _weed;
        private static ProductPackagingContentProfile? _rockBag, _rockJar, _rockBrick;
        private static string _mk2Name = StationMk2;
        private static Type? _mk2;
        private static MethodInfo? _filter;

        internal static void Install()
        {
            var harmony = new HarmonyLib.Harmony("schedule2.packaging");
            try
            {
                // Mk II lives in Packaging even though its base is in ObjectScripts.
                // Resolve once so neither slot checks nor previews scan assemblies.
                _mk2Name = GameBridge.GetGameType(StationMk2) != null ? StationMk2 : Station + "Mk2";
                _mk2 = GameBridge.GetGameType(_mk2Name);
                var slot = GameBridge.GetGameType("ScheduleOne.ItemFramework.ItemSlot");
                var item = GameBridge.GetGameType("ScheduleOne.ItemFramework.ItemInstance");
                if (slot != null && item != null &&
                    AccessTools.Method(slot, "DoesItemMatchHardFilters", new[] { item }) is { ReturnType: var result } filter &&
                    result == typeof(bool))
                {
                    _filter = filter;
                    harmony.Patch(filter, postfix: new HarmonyMethod(typeof(ProductPackaging), nameof(CheckLabInput)));
                }
            }
            catch (Exception error)
            {
                Logger.Warning($"Could not attach the Packaging Station input check: {error.GetBaseException().Message}");
            }

            try
            {
                var setter = GameBridge.GetGameType("ScheduleOne.Product.MultiTypeVisualsSetter");
                var item = GameBridge.GetGameType(ProductItem);
                if (setter != null && item != null &&
                    AccessTools.Method(setter, "ApplyVisuals", new[] { item }) is { } apply)
                {
                    var preview = AccessTools.Method(typeof(ProductPackaging), nameof(Preview))!.MakeGenericMethod(item);
                    harmony.Patch(apply, prefix: new HarmonyMethod(preview) { priority = Priority.First });
                }
            }
            catch (Exception error)
            {
                Logger.Warning($"Could not attach the Packaging Station preview: {error.GetBaseException().Message}");
            }

            try
            {
                var manager = GameBridge.GetGameType("ScheduleOne.Product.ProductIconManager");
                if (manager != null && AccessTools.Method(manager, "GetIcon",
                    new[] { typeof(string), typeof(string), typeof(bool) }) is { } lookup)
                    harmony.Patch(lookup,
                        prefix: new HarmonyMethod(typeof(ProductPackaging), nameof(SelectIcon)) { priority = Priority.First },
                        postfix: new HarmonyMethod(typeof(ProductPackaging), nameof(FallbackIcon)));
            }
            catch (Exception error)
            {
                Logger.Warning($"Using the generic weed package icon: {error.GetBaseException().Message}");
            }
        }

        private static void WarnOnce(string operation, Exception error)
        {
            if (Reported.Add(operation)) Logger.Warning($"{operation}: {error.GetBaseException().Message}");
        }

        // S1API resolves the filled model and inventory sprite by (product, package).
        // Reuse each immutable profile on re-registration, including save and co-op restores.
        internal static void RegisterLab(string id, string substance, Func<GameObject?> model)
        {
            switch (substance)
            {
                case LabProducts.Ecstasy:
                    RegisterModel(id, PackagingModel.Ecstasy, model, new Color32(0x73, 0xb8, 0xeb, 255));
                    break;
                case LabProducts.TwoCb:
                    RegisterModel(id, PackagingModel.TwoCb, model, new Color32(232, 166, 127, 255));
                    break;
                case LabProducts.Lsd:
                    RegisterModel(id, PackagingModel.Blotter, model, new Color32(106, 163, 206, 255));
                    break;
                case LabProducts.Mdma:
                    LabInputs.Add(id);
                    RegisterRocks(id, model);
                    break;
            }
        }

        internal static void RegisterModel(string id, PackagingModel shape, Func<GameObject?> model, Color wrapper)
        {
            LabInputs.Add(id);
            if (!Profiles.TryGetValue(shape, out var profiles))
            {
                var bag = new ProductPackagingContentProfileBuilder().WithContent(model)
                    .AddPlacement(shape.Upright
                        ? new ProductPresentationTransform(new Vector3(0, .01f, 0),
                            Vector3.zero, Vector3.one * shape.BagScale)
                        : new ProductPresentationTransform(new Vector3(0, .025f, .004f),
                            new Vector3(-75f, 0, 8f), Vector3.one * shape.BagScale)).Build();
                var jar = new ProductPackagingContentProfileBuilder().WithContent(model);
                if (shape.Upright)
                {
                    // Three bottles below, two above. These are display copies only.
                    jar.AddPlacement(At(-.009f, 0, -.0052f)).AddPlacement(At(.009f, 0, -.0052f))
                        .AddPlacement(At(0, 0, .0104f))
                        .AddPlacement(At(-.009f, 1, 0)).AddPlacement(At(.009f, 1, 0));
                }
                else
                {
                    // Both tablets in the paired mesh represent one unit.
                    for (int i = 0; i < 5; i++) jar.AddPlacement(At(0, i, 0, 67 * i));
                }
                profiles = (bag, jar.Build(), Brick(wrapper));
                Profiles.Add(shape, profiles);
            }
            Register(id, profiles.Bag, profiles.Jar, profiles.Brick);

            ProductPresentationTransform At(float x, int row, float z, float yaw = 0) =>
                new(new Vector3(x, .005f + row * shape.JarStep, z),
                    new Vector3(0, yaw, 0), Vector3.one * shape.JarScale);
        }

        private static ProductPackagingContentProfile Brick(Color colour) =>
            new ProductPackagingContentProfileBuilder().WithNativeFilledVisualScaffold(
                ProductPackagingVisualTemplate.Methamphetamine, clone => Tint(clone, colour)).Build();

        private static void RegisterRocks(string id, Func<GameObject?> model)
        {
            _rockBag ??= new ProductPackagingContentProfileBuilder()
                .WithContent(model)
                .AddPlacement(new ProductPresentationTransform(new Vector3(0, .014f, .009f),
                    new Vector3(-73, 0, -16), Vector3.one * .66f)).Build();
            // Five loose pieces, bottom pivot. Offset the cleaved edges so the
            // filled jar reads as irregular chunks instead of a column of tablets.
            _rockJar ??= new ProductPackagingContentProfileBuilder()
                .WithContent(model)
                .AddPlacement(Rock(-.004f, .004f, 21))
                .AddPlacement(Rock(.004f, .0185f, 141))
                .AddPlacement(Rock(-.003f, .033f, 245))
                .AddPlacement(Rock(.004f, .0475f, 76))
                .AddPlacement(Rock(-.002f, .062f, 180)).Build();
            _rockBrick ??= Brick(new Color32(0xe5, 0xc1, 0x9a, 255));
            Register(id, _rockBag, _rockJar, _rockBrick);

            static ProductPresentationTransform Rock(float x, float y, float angle) =>
                new(new Vector3(x, y, 0), new Vector3(0, angle, 0), Vector3.one * RockScale);
        }

        internal static void RegisterHybrid(string id, ProductPackagingContentProfile bag,
            ProductPackagingContentProfile jar, ProductPackagingContentProfile brick)
        {
            LabInputs.Add(id);
            Register(id, bag, jar, brick);
        }

        internal static void RegisterWeed(string id, string sourceId)
        {
            Strains[id] = sourceId;
            _weed ??= new ProductPackagingContentProfileBuilder()
                .WithNativeFilledVisualScaffold(ProductPackagingVisualTemplate.Marijuana,
                    clone => Tint(clone, new Color32(0x85, 0xa7, 0x53, 255))).Build();
            Register(id, _weed, _weed, _weed);
        }

        private static void Register(string id, ProductPackagingContentProfile bag,
            ProductPackagingContentProfile jar, ProductPackagingContentProfile brick)
        {
            Add("baggie", bag);
            Add("jar", jar);
            Add("brick", brick);

            void Add(string pack, ProductPackagingContentProfile profile)
            {
                try { ProductPackagingContentProfileRegistry.Register("schedule2", id, pack, profile); }
                catch (InvalidOperationException error) { WarnOnce($"Could not register {id} in {pack}", error); }
            }
        }

        // A cloned native mesh has no family-specific setter to colour it. Keep the
        // change local to this renderer so stock items and shared materials stay intact.
        internal static void Tint(GameObject clone, Color colour)
        {
            var block = new MaterialPropertyBlock();
            foreach (var renderer in GameBridge.ComponentsInHierarchy<Renderer>(clone.transform))
            {
                renderer.GetPropertyBlock(block);
                block.SetColor("_BaseColor", colour);
                block.SetColor("_Color", colour);
                renderer.SetPropertyBlock(block);
            }
        }

        // Use the source strain's actual package sprite if available. Only the icon
        // lookup sees this ID. The item, quality, composition and price stay private.
        private static void SelectIcon(ref string __0, string __1, out string? __state)
        {
            __state = null;
            if (string.IsNullOrEmpty(__0) || string.IsNullOrEmpty(__1)) return;
            if (LabInputs.Contains(__0)) __state = __0;
            else if (Strains.TryGetValue(__0, out var source))
            {
                __state = __0;
                try
                {
                    if (ItemManager.GetDefinition(source) is WeedDefinition weed) __0 = weed.ID;
                }
                catch (Exception error) { WarnOnce("Could not resolve the original strain icon", error); }
            }
        }

        // Unity displays a white rectangle for a missing sprite. The authored loose
        // icon remains usable while the scene's package icon renderer warms up.
        private static void FallbackIcon(string? __state, ref Sprite __result)
        {
            if (__state == null) return;
            try
            {
                if (__result != null && __result.texture != null && __result.texture != Texture2D.whiteTexture) return;
                var loose = ItemManager.GetDefinition(__state)?.Icon;
                if (loose != null) __result = loose;
            }
            catch (Exception error) { WarnOnce("Could not resolve the loose icon", error); }
        }

        // S1API's package renderer ignores loose items. If the machine asks it to
        // preview the input, supply a display-only instance before S1API's prefix.
        // Neither the input stack nor any of the station's slots is changed.
        private static void Preview<T>(object __instance, ref T __0) where T : class
        {
            if (__0 == null || __instance is not Component setter || setter == null) return;
            try
            {
                if (GameBridge.GetMember(__0, "ID") is not string id ||
                    (!LabInputs.Contains(id) && !Strains.ContainsKey(id)) || !IsLoose(__0)) return;
                for (var node = setter.transform; node != null; node = node.parent)
                {
                    var station = (_mk2 != null ? GameBridge.GetNativeComponent(node.gameObject, _mk2Name) : null)
                        ?? GameBridge.GetNativeComponent(node.gameObject, Station);
                    if (station == null) continue;
                    if (GameBridge.GetMember(station, "ProductSlot") is not { } slot ||
                        GameBridge.GetMember(slot, "ItemInstance") is not { } input ||
                        !string.Equals(GameBridge.GetMember(input, "ID") as string, id, StringComparison.OrdinalIgnoreCase) ||
                        GameBridge.GetGameType(ProductItem) is not { } productType ||
                        DispatchNative.Cast(input, productType) is not { } source || !IsLoose(source) ||
                        ItemManager.GetDefinition(id) is not CustomProductDefinition product ||
                        !TryPackaging(station, product, out var pack) || pack == null) return;

                    var quality = (Quality)Convert.ToInt32(GameBridge.GetMember(__0, "Quality") ?? (int)Quality.Standard);
                    if (product.CreatePackagedInstance(1, pack, quality) is { } preview &&
                        GameBridge.GetMember(preview, "S1ProductInstance") is T visual) __0 = visual;
                    return;
                }
            }
            catch (Exception error) { WarnOnce("Keeping the native packaging preview", error); }
        }

        // A player can insert loose stock before selecting the packaging.
        private static bool TryPackaging(object station, CustomProductDefinition product, out PackagingDefinition? pack)
        {
            pack = null;
            if (product.ValidPackaging.Count == 0 ||
                GameBridge.GetMember(station, "PackagingSlot") is not { } slot) return false;
            if (GameBridge.GetMember(slot, "ItemInstance") is not { } item) return true;
            if (GameBridge.GetMember(item, "ID") is not string id ||
                GameBridge.GetMember(item, "Quantity") is not int count || count < 1) return false;
            pack = ItemManager.GetDefinition(id) as PackagingDefinition;
            return pack != null && product.SupportsPackaging(pack);
        }

        private static object? ResolveStation(object owner)
        {
            if (_mk2 != null && DispatchNative.Cast(owner, _mk2) is { } station) return station;
            return GameBridge.GetGameType(Station) is { } type ? DispatchNative.Cast(owner, type) : null;
        }

        // AppliedPackaging can be unavailable briefly while an IL2CPP peer
        // restores a stack. Never treat a non-empty package ID as loose stock.
        private static bool IsLoose(object product) =>
            GameBridge.GetMember(product, "Quantity") is int count && count > 0 &&
            !MixingStations.Packaged(product) &&
            string.IsNullOrWhiteSpace(GameBridge.GetMember(product, "PackagingID") as string);

        private static void CheckLabInput(object __instance, object __0, ref bool __result)
        {
            if (__result || __0 == null || _filter == null || LabInputs.Count == 0) return;
            try
            {
                if (GameBridge.GetMember(__0, "ID") is not string id || !LabInputs.Contains(id) ||
                    GameBridge.GetMember(__instance, "SlotOwner") is not { } owner ||
                    ResolveStation(owner) is not { } station ||
                    GameBridge.GetMember(station, "ProductSlot") is not { } slot ||
                    !MixingStations.SameSlot(__instance, slot) || GameBridge.GetMember(slot, "IsAddLocked") is true ||
                    GameBridge.GetMember(slot, "IsLocked") is true ||
                    GameBridge.GetGameType(ProductItem) is not { } productType ||
                    DispatchNative.Cast(__0, productType) is not { } item || !IsLoose(item) ||
                    ItemManager.GetDefinition(id) is not CustomProductDefinition product ||
                    !TryPackaging(station, product, out _)) return;

                // A probe cannot tell whether this particular stack merges
                // into the occupied slot. Never use it to mix IDs or grades.
                if (GameBridge.GetMember(slot, "ItemInstance") is { } current &&
                    (DispatchNative.Cast(current, productType) is not { } stored || !IsLoose(stored) ||
                     !string.Equals(GameBridge.GetMember(stored, "ID") as string, id, StringComparison.OrdinalIgnoreCase) ||
                     !Equals(GameBridge.GetMember(stored, "Quality"), GameBridge.GetMember(item, "Quality")))) return;

                // A generic ProductDefinition cannot pass a native family-only filter.
                // Ask that same slot about the lab's native donor without inserting it.
                // Its ID is never registered in LabInputs, so this check cannot recurse.
                if (GameBridge.GetMember(item, "Quantity") is int quantity &&
                    ItemManager.GetDefinition("meth") is MethDefinition donor &&
                    GameBridge.GetMember(donor.CreateInstance(quantity), "S1ItemInstance") is { } probe)
                    __result = _filter.Invoke(__instance, new[] { probe }) is true;
            }
            catch (Exception error) { WarnOnce("Keeping the native Packaging Station result", error); }
        }
    }
}
