using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Products;
using Schedule2.Core.Products;
using Schedule2.Logistics;

namespace Schedule2.Products
{
    internal static partial class NativeMixRecipes
    {
        // GetKnownProduct only receives a native drug type and a list of effects.
        // Carry the real input through the synchronous preview or machine lookup.
        // A different station can finish while the player is viewing another one.
        [ThreadStatic] private static string? _source;

        private static void InstallLookupGuards()
        {
            var manager = GameBridge.GetGameType(Manager);
            if (manager == null) return;
            var harmony = new HarmonyLib.Harmony("schedule2.mix-identity");
            foreach (string name in new[] { "ScheduleOne.ObjectScripts.MixOperation",
                "ScheduleOne.UI.Stations.MixingStationInterface", "ScheduleOne.UI.Stations.MixingStationCanvas" })
            {
                if (GameBridge.GetGameType(name) is not { } type ||
                    AccessTools.Method(type, "IsOutputKnown") is not { } lookup) continue;
                try
                {
                    harmony.Patch(lookup, prefix: new HarmonyMethod(typeof(NativeMixRecipes), nameof(EnterLookup)),
                        finalizer: new HarmonyMethod(typeof(NativeMixRecipes), nameof(LeaveLookup)));
                }
                catch (Exception e) { Logger.Warning($"Could not identify inputs in {name}. {e.GetBaseException().Message}"); }
            }

            int installed = 0;
            foreach (var method in manager.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var args = method.GetParameters();
                if (args.Length != 2) continue;
                string? guard = method.Name switch
                {
                    "GetKnownProduct" when method.ReturnType.Name == "ProductDefinition" => nameof(FilterProduct),
                    "GetRecipe" when method.ReturnType.Name == "StationRecipe" && args[0].ParameterType == typeof(string)
                        && args[1].ParameterType == typeof(string) => nameof(FilterRecipe),
                    "GetRecipe" when method.ReturnType.Name == "StationRecipe" && args[1].ParameterType.Name == "Effect"
                        => nameof(FilterPropertyRecipe),
                    _ => null
                };
                if (guard == null) continue;
                try
                {
                    var check = AccessTools.Method(typeof(NativeMixRecipes), guard)!.MakeGenericMethod(method.ReturnType);
                    harmony.Patch(method, postfix: new HarmonyMethod(check) { priority = Priority.Last });
                    installed++;
                }
                catch (Exception e) { Logger.Warning($"Could not isolate {method.Name}. {e.GetBaseException().Message}"); }
            }
            Logger.Msg($"Attached {installed} native mix lookup guards.");
        }

        private static void EnterLookup(object __instance, out string? __state)
        {
            __state = _source;
            _source = GameBridge.GetMember(__instance, "ProductID") as string;
            if (_source != null) return;
            var station = GameBridge.GetMember(__instance, "Station") ?? GameBridge.GetMember(__instance, "MixingStation");
            if (station == null) return;
            if (GameBridge.GetMember(station, "CurrentMixOperation") is { } op)
                _source = GameBridge.GetMember(op, "ProductID") as string;
            if (_source == null && GameBridge.GetMember(station, "ProductSlot") is { } slot &&
                GameBridge.GetMember(slot, "ItemInstance") is { } item)
                _source = GameBridge.GetMember(item, "ID") as string;
        }

        private static void LeaveLookup(string? __state) => _source = __state;

        private static string[] Effects(object properties) =>
            DispatchNative.Items(properties).Select(p => DispatchNative.ReadString(p, "ID")).ToArray();

        private static void FilterProduct<T>(object __1, ref T? __result) where T : class
        {
            if (__result == null || GameBridge.GetMember(__result, "ID") is not string id ||
                MixIdentity.CanReuse(_source, id)) return;
            var wrong = __result;
            // No compatible discovery means a new native mix. Returning the
            // original match here would hand the player the wrong product.
            __result = null;
            try
            {
                if (GameBridge.GetMember(wrong, "DrugType") is not { } map || __1 == null) return;
                var effects = Effects(__1);
                foreach (var known in ProductManager.DiscoveredProducts)
                {
                    if (known == null || !MixIdentity.CanReuse(_source, known.ID) ||
                        !MixIdentity.Custom(_source) && known is CustomProductDefinition ||
                        GameBridge.NativeProduct(known) is not T native ||
                        !Equals(map, GameBridge.GetMember(native, "DrugType")) ||
                        GameBridge.GetMember(native, "Properties") is not { } properties ||
                        !MixIdentity.SameEffects(effects, Effects(properties))) continue;
                    __result = native;
                    break;
                }
            }
            catch (Exception e) { Warn(e); }
        }

        private static string? RecipeOutput(object recipe) =>
            GameBridge.GetMember(recipe, "Product") is { } product && Id(product, "Item") is { } output
                ? output : Id(recipe, "Output") ?? Id(recipe, "Mix");

        private static void FilterPropertyRecipe<T>(ref T? __result) where T : class
        {
            if (__result != null && RecipeOutput(__result) is { } output && !MixIdentity.CanReuse(_source, output))
                __result = null;
        }

        // A save can already have a wrong pairing. Ignore just that route and
        // prefer an exact valid recipe if the player has since discovered one.
        private static void FilterRecipe<T>(object __instance, string __0, string __1, ref T? __result) where T : class
        {
            if (__result == null || MixIdentity.Custom(__1) || RecipeOutput(__result) is not { } output ||
                MixIdentity.CanReuse(__0, output)) return;
            __result = null;
            try
            {
                if (Recipes(__instance) is not { } recipes) return;
                foreach (var recipe in DispatchNative.Items(recipes).OfType<T>())
                {
                    if (RecipeOutput(recipe) is not { } candidate || !MixIdentity.CanReuse(__0, candidate) ||
                        !ExactPair(recipe, __0, __1)) continue;
                    __result = recipe;
                    break;
                }
            }
            catch (Exception e) { Warn(e); }
        }

        private static bool ExactPair(object recipe, string source, string addon)
        {
            if (GameBridge.GetMember(recipe, "Ingredients") is not { } ingredients)
                return Same(Id(recipe, "Product"), source) && Same(Id(recipe, "Ingredient") ?? Id(recipe, "Mixer"), addon);
            var pair = DispatchNative.Items(ingredients).Take(3).ToArray();
            if (pair.Length != 2) return false;
            var first = OnlyItem(pair[0]);
            var second = OnlyItem(pair[1]);
            return Same(first, source) && Same(second, addon) || Same(first, addon) && Same(second, source);
        }
    }
}
