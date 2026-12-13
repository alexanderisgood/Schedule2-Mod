using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using S1API.Items;
using S1API.Logging;
using S1API.Products;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Products
{
    internal static class ProductPackaging
    {
        private const string Station = "ScheduleOne.ObjectScripts.PackagingStation";
        private const string StationMk2 = Station + "Mk2";
        internal const float RockScale = .46f;
        // In the imported models the pair spans 131 mm and the bottle is
        // 170 mm tall. Centre the actual graspable pieces inside the same
        // 24 mm envelope as the MDMA rock, including diagonal orientations.
        internal static ProductPresentationTransform PairedTablets =>
            new(new Vector3(0, -.0018f, 0), Vector3.zero, Vector3.one * .17f);
        internal static ProductPresentationTransform Bottle =>
            new(new Vector3(0, -.0102f, 0), Vector3.zero, Vector3.one * .12f);
        private const string ProductItem = "ScheduleOne.Product.ProductItemInstance";
        private static readonly Log Logger = new("Schedule2.Packaging");
        private static readonly HashSet<string> LabInputs = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> Strains = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Reported = new();
        private static ProductPackagingContentProfile? _tabletBag, _tabletJar, _tabletBrick, _weed;
        private static ProductPackagingContentProfile? _rockBag, _rockJar, _rockBrick;
        private static ProductPackagingContentProfile? _pairBag, _pairJar, _pairBrick;
        private static ProductPackagingContentProfile? _bottleBag, _bottleJar, _bottleBrick;
        private static Type? _mk2;
        private static MethodInfo? _filter;

        internal static void Install()
        {
            var harmony = new HarmonyLib.Harmony("schedule2.packaging");
            try
            {
                _mk2 = GameBridge.GetGameType(StationMk2);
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
                    var preview = AccessTools.Method(typeof(ProductPackaging), nameof(Preview)).MakeGenericMethod(item);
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
            if (substance != LabProducts.Ecstasy && substance != LabProducts.Mdma && substance != LabProducts.TwoCb) return;
            LabInputs.Add(id);
            if (substance == LabProducts.TwoCb)
            {
                // The pair is one inventory unit. Do not reuse the single
                // Ecstasy tablet's cached provider when registrations reorder.
                _pairBag ??= new ProductPackagingContentProfileBuilder().WithContent(model)
                    .AddPlacement(new ProductPresentationTransform(new Vector3(0, .019f, .003f),
                        new Vector3(-70f, 0, 12f), Vector3.one * .32f)).Build();
                _pairJar ??= new ProductPackagingContentProfileBuilder().WithContent(model)
                    .AddPlacement(Pair(.006f, 0)).AddPlacement(Pair(.013f, 67)).AddPlacement(Pair(.020f, -42))
                    .AddPlacement(Pair(.027f, 15)).AddPlacement(Pair(.034f, 110)).Build();
                _pairBrick ??= Brick(new Color32(232, 166, 127, 255));
                Register(id, _pairBag, _pairJar, _pairBrick);
                return;
            }
            if (substance == LabProducts.Mdma)
            {
                RegisterRocks(id, model);
                return;
            }
            _tabletBag ??= new ProductPackagingContentProfileBuilder()
                .WithContent(model)
                .AddPlacement(new ProductPresentationTransform(new Vector3(0, .012f, 0),
                    new Vector3(-65f, 0, 12f), Vector3.one * .85f)).Build();
            _tabletJar ??= new ProductPackagingContentProfileBuilder()
                .WithContent(model)
                .AddPlacement(Tablet(.008f, 0))
                .AddPlacement(Tablet(.022f, 20))
                .AddPlacement(Tablet(.036f, -15))
                .AddPlacement(Tablet(.050f, 40))
                .AddPlacement(Tablet(.064f, 10)).Build();
            _tabletBrick ??= Brick(new Color32(0x73, 0xb8, 0xeb, 255));
            Register(id, _tabletBag, _tabletJar, _tabletBrick);

            static ProductPresentationTransform Tablet(float y, float angle) =>
                new(new Vector3(0, y, 0), new Vector3(0, angle, 0), Vector3.one * .63f);
            static ProductPresentationTransform Pair(float y, float angle) =>
                new(new Vector3(0, y, 0), new Vector3(0, angle, 0), Vector3.one * .27f);
        }

        private static ProductPackagingContentProfile Brick(Color colour) =>
            new ProductPackagingContentProfileBuilder().WithNativeFilledVisualScaffold(
                ProductPackagingVisualTemplate.Methamphetamine, clone => Tint(clone, colour)).Build();

        internal static void RegisterCodeine(string id, Func<GameObject?> model)
        {
            LabInputs.Add(id);
            _bottleBag ??= new ProductPackagingContentProfileBuilder().WithContent(model)
                .AddPlacement(new ProductPresentationTransform(new Vector3(0, .01f, 0),
                    Vector3.zero, Vector3.one * .30f)).Build();
            // Three bottles on the bottom and two above. These are only the
            // contents of the filled jar. The station still counts each unit.
            _bottleJar ??= new ProductPackagingContentProfileBuilder().WithContent(model)
                .AddPlacement(At(-.009f, .004f, -.0052f)).AddPlacement(At(.009f, .004f, -.0052f))
                .AddPlacement(At(0, .004f, .0104f))
                .AddPlacement(At(-.009f, .04f, 0)).AddPlacement(At(.009f, .04f, 0)).Build();
            _bottleBrick ??= Brick(new Color32(148, 85, 179, 255));
            Register(id, _bottleBag, _bottleJar, _bottleBrick);

            static ProductPresentationTransform At(float x, float y, float z) =>
                new(new Vector3(x, y, z), Vector3.zero, Vector3.one * .2f);
        }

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
                    (!LabInputs.Contains(id) && !Strains.ContainsKey(id)) || MixingStations.Packaged(__0)) return;
                for (var node = setter.transform; node != null; node = node.parent)
                {
                    var station = GameBridge.GetNativeComponent(node.gameObject, Station)
                        ?? (_mk2 != null ? GameBridge.GetNativeComponent(node.gameObject, StationMk2) : null);
                    if (station == null) continue;
                    if (GameBridge.GetMember(station, "ProductSlot") is not { } slot ||
                        GameBridge.GetMember(slot, "ItemInstance") is not { } input ||
                        !string.Equals(GameBridge.GetMember(input, "ID") as string, id, StringComparison.OrdinalIgnoreCase) ||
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
            if (GameBridge.GetMember(item, "ID") is not string id) return false;
            pack = ItemManager.GetDefinition(id) as PackagingDefinition;
            return pack != null && product.SupportsPackaging(pack);
        }

        private static object? ResolveStation(object owner)
        {
            if (GameBridge.GetGameType(Station) is { } type && DispatchNative.Cast(owner, type) is { } station)
                return station;
            return _mk2 == null ? null : DispatchNative.Cast(owner, _mk2);
        }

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
                    GameBridge.GetGameType(ProductItem) is not { } productType ||
                    DispatchNative.Cast(__0, productType) is not { } item || MixingStations.Packaged(item) ||
                    GameBridge.GetMember(item, "Quantity") is not int quantity || quantity < 1 ||
                    ItemManager.GetDefinition(id) is not CustomProductDefinition product ||
                    !TryPackaging(station, product, out _)) return;

                // A generic ProductDefinition cannot pass a native family-only filter.
                // Ask that same slot about the lab's native donor without inserting it.
                // Its ID is never registered in LabInputs, so this check cannot recurse.
                if (ItemManager.GetDefinition("meth") is MethDefinition donor &&
                    GameBridge.GetMember(donor.CreateInstance(quantity), "S1ItemInstance") is { } probe)
                    __result = _filter.Invoke(__instance, new[] { probe }) is true;
            }
            catch (Exception error) { WarnOnce("Keeping the native Packaging Station result", error); }
        }
    }
}
