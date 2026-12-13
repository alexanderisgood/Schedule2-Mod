using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Logging;
using Schedule2.Core.Market;
using UnityEngine;

namespace Schedule2.Market
{
    // Special customers can shop before anyone starts a group. Keep the native
    // schedule, budget, quality checks and handover, adjusting only product taste.
    internal static class VisitorPreferences
    {
        private static readonly Log Logger = new("Schedule2.Visitors");
        private static bool _warned;

        internal static void Install(HarmonyLib.Harmony harmony, Type? customer)
        {
            var definition = GameBridge.GetGameType("ScheduleOne.Product.ProductDefinition");
            var item = GameBridge.GetGameType("ScheduleOne.Product.ProductItemInstance");
            bool installed = false;
            foreach (var type in new[] { customer, GameBridge.GetGameType("ScheduleOne.SpecialCustomers.SpecialCustomer") })
            {
                if (type == null) continue;
                foreach (var method in AccessTools.GetDeclaredMethods(type))
                {
                    try
                    {
                        if (method.IsStatic || method.IsAbstract || method.IsGenericMethod ||
                            !AcceptsProduct(method, definition, item)) continue;
                        string hook;
                        if (method.ReturnType == typeof(float) && IsPreferenceScore(method.Name))
                            hook = nameof(Score);
                        else if (method.ReturnType == typeof(bool) && method.Name is "IsPreferredProduct" or "LikesProduct")
                            hook = nameof(LikesProduct);
                        else continue;
                        harmony.Patch(method, postfix: new HarmonyMethod(typeof(VisitorPreferences), hook));
                        Logger.Msg($"Enabled visitor preferences on {type.Name}.{method.Name}.");
                        installed = true;
                    }
                    catch (Exception error)
                    {
                        Logger.Warning($"Could not update {type.Name}.{method.Name}: {error.GetBaseException().Message}");
                    }
                }
            }
            if (!installed) Logger.Msg("No native per-product taste hook found. Using customer group preferences.");
        }

        private static bool IsPreferenceScore(string name) =>
            (name.StartsWith("Get", StringComparison.Ordinal) || name.StartsWith("Calculate", StringComparison.Ordinal) ||
             name.StartsWith("Evaluate", StringComparison.Ordinal)) &&
            (name.EndsWith("Affinity", StringComparison.Ordinal) || name.EndsWith("Enjoyment", StringComparison.Ordinal) ||
             name.EndsWith("Preference", StringComparison.Ordinal) || name.EndsWith("Appeal", StringComparison.Ordinal));

        private static bool AcceptsProduct(MethodInfo method, Type? definition, Type? item)
        {
            var args = method.GetParameters();
            if (args.Length == 0 || args.Skip(1).Any(arg => arg.ParameterType != typeof(bool) &&
                arg.ParameterType.Name != "EQuality")) return false;
            var product = args[0];
            return product.ParameterType == definition || product.ParameterType == item ||
                product.ParameterType == typeof(string) && string.Equals(product.Name, "productId", StringComparison.OrdinalIgnoreCase);
        }

        private static void Score(object __instance, object __0, ref float __result)
        {
            if (__result is >= -1 and < .95f && Loves(__instance, __0)) __result = .95f;
        }

        private static void LikesProduct(object __instance, object __0, ref bool __result)
        {
            if (!__result && Loves(__instance, __0)) __result = true;
        }

        private static bool Loves(object customer, object? product)
        {
            try
            {
                if (product == null || !HippieVisitors.Loves(product as string ??
                    GameBridge.GetMember(product, "ID") as string)) return false;
                var npc = GameBridge.GetMember(customer, "NPC");
                if (npc == null && customer is Component component && component != null)
                    npc = GameBridge.GetNativeComponent(component.gameObject, "ScheduleOne.NPCs.NPC");
                npc ??= customer;
                if (HippieVisitors.Includes(GameBridge.GetMember(npc, "ID") as string,
                    GameBridge.GetMember(npc, "fullName") as string)) return true;
                // The NPC framework stores newer identities in NPCData.BasicInfo.
                if (GameBridge.GetMember(npc, "NPCData") is not { } data ||
                    GameBridge.GetMember(data, "BasicInfo") is not { } info) return false;
                return HippieVisitors.Includes(GameBridge.GetMember(info, "ID") as string,
                    $"{GameBridge.GetMember(info, "FirstName")} {GameBridge.GetMember(info, "LastName")}");
            }
            catch (Exception error)
            {
                if (!_warned) Logger.Warning($"Could not read the visitor: {error.GetBaseException().Message}");
                _warned = true;
                return false;
            }
        }
    }
}
