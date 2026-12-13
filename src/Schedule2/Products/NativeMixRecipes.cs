using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Items;
using S1API.Logging;
using S1API.Products;
using Schedule2.Logistics;

namespace Schedule2.Products
{
    internal static partial class NativeMixRecipes
    {
        private const string Manager = "ScheduleOne.Product.ProductManager";
        private const string Finish = "RpcLogic___FinishAndNameMix_4237212381";
        private static readonly Log Logger = new("Schedule2.MixRecipes");
        private static bool _warned;

        internal static void Install()
        {
            InstallLookupGuards();
            try
            {
                var manager = GameBridge.GetGameType(Manager) ?? throw new TypeLoadException(Manager);
                var finish = AccessTools.Method(manager, Finish,
                    new[] { typeof(string), typeof(string), typeof(string), typeof(string) })
                    ?? throw new MissingMethodException(Manager, Finish);
                new HarmonyLib.Harmony("schedule2.mix-recipes").Patch(finish,
                    postfix: new HarmonyMethod(typeof(NativeMixRecipes), nameof(Finished)) { priority = Priority.Last });
            }
            catch (Exception error)
            {
                Logger.Warning($"Could not attach native recipe capture. {error.GetBaseException().Message}");
            }
        }

        // S1API's prefix replaces mixID and can register the output without
        // running the original method. Both paths arrive here after creation.
        private static void Finished(string productID, string ingredientID, string mixID)
        {
            try
            {
                if (Definition(mixID) is ProductDefinition output &&
                    Resolve(output.ID, productID, ingredientID, out string source, out string mixer))
                    ProductRecipes.Record(output.ID, source, mixer);
            }
            catch (Exception error) { Warn(error); }
        }

        // Consult the active game's recipes on demand for products from older saves.
        // Several recipes can yield one definition. Keep native discovery order.
        internal static bool TryInputs(string outputId, out string sourceId, out string additiveId)
        {
            sourceId = additiveId = "";
            try
            {
                if (Definition(outputId) is not ProductDefinition product ||
                    GameBridge.NativeProduct(product) is not { } native) return false;
                if (Find(GameBridge.GetMember(native, "Recipes"), 64, product.ID, out sourceId, out additiveId))
                    return true;

                if (GameBridge.NativeSingleton(Manager) is not { } manager) return false;
                return Find(Recipes(manager), 2048, product.ID, out sourceId, out additiveId);
            }
            catch (Exception error) { Warn(error); }
            return false;
        }

        private static object? Recipes(object manager)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            return GameBridge.GetMember(manager, "MixRecipes") ?? GameBridge.GetMember(manager, "mixRecipes") ??
                manager.GetType().GetProperty("MixRecipes", flags)?.GetValue(null) ??
                manager.GetType().GetField("MixRecipes", flags)?.GetValue(null);
        }

        private static bool Find(object? recipes, int limit, string output, out string source, out string mixer)
        {
            source = mixer = "";
            if (recipes == null) return false;
            foreach (object recipe in DispatchNative.Items(recipes).Take(limit))
            {
                if (GameBridge.GetMember(recipe, "Ingredients") is { } ingredients)
                {
                    // StationRecipe has one output ItemQuantity and each ingredient
                    // can allow several interchangeable items. Only accept exact pairs.
                    if (GameBridge.GetMember(recipe, "Product") is not { } result ||
                        !Same(Id(result, "Item"), output)) continue;
                    var pair = DispatchNative.Items(ingredients).Take(3).ToArray();
                    if (pair.Length != 2) continue;
                    var first = OnlyItem(pair[0]);
                    var second = OnlyItem(pair[1]);
                    // An ingredient list need not follow station slot order.
                    // The native definition types establish which is the product.
                    if (Resolve(output, first, second, out source, out mixer) ||
                        Resolve(output, second, first, out source, out mixer)) return true;
                }
                else if (Same(Id(recipe, "Output") ?? Id(recipe, "Mix"), output) &&
                    Resolve(output, Id(recipe, "Product"), Id(recipe, "Ingredient") ?? Id(recipe, "Mixer"),
                        out source, out mixer)) return true;
            }
            return false;
        }

        private static string? OnlyItem(object ingredient)
        {
            var options = DispatchNative.Members(ingredient, "Items").Take(2).ToArray();
            return options.Length == 1 ? GameBridge.GetMember(options[0], "ID") as string : null;
        }

        private static string? Id(object record, string name)
        {
            var value = GameBridge.GetMember(record, name);
            if (value == null) return GameBridge.GetMember(record, name + "ID") as string;
            return value as string ?? GameBridge.GetMember(value, "ID") as string;
        }

        private static bool Resolve(string output, string? product, string? ingredient, out string source, out string mixer)
        {
            source = mixer = "";
            if (!Core.Products.MixIdentity.CanReuse(product, output) ||
                Definition(product) is not ProductDefinition input || Definition(ingredient) is not { } additive ||
                Same(output, input.ID) || Same(output, additive.ID) || Same(input.ID, additive.ID) ||
                GameBridge.GetGameType("ScheduleOne.Product.PropertyItemDefinition") is not { } type ||
                GameBridge.GetMember(additive, "S1ItemDefinition") is not { } item ||
                DispatchNative.Cast(item, type) == null) return false;
            source = input.ID;
            mixer = additive.ID;
            return true;
        }

        private static ItemDefinition? Definition(string? id) => !string.IsNullOrWhiteSpace(id) &&
            ItemManager.IsItemRegistered(id) ? ItemManager.GetDefinition(id) : null;

        private static bool Same(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static void Warn(Exception error)
        {
            if (!_warned) Logger.Warning($"Could not read a native mix recipe. {error.GetBaseException().Message}");
            _warned = true;
        }
    }
}
