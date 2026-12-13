using System;
using System.Linq;
using HarmonyLib;
using S1API.Entities;
using S1API.Logging;
using Schedule2.Core.Effects;
using UnityEngine;

namespace Schedule2.Products
{
    // S1API's effect dispatcher requires the exact registered custom definition
    // on the incoming ProductItemInstance. Player.ConsumeProduct is the owning
    // player's completed use, before any dependence on a replicated wrapper.
    internal static class GuestConsumption
    {
        private static readonly Log Logger = new("Schedule2.Effects");

        internal static void Install()
        {
            try
            {
                var player = GameBridge.GetGameType("ScheduleOne.PlayerScripts.Player");
                var product = GameBridge.GetGameType("ScheduleOne.Product.ProductItemInstance");
                var consume = player == null || product == null ? null :
                    AccessTools.GetDeclaredMethods(player).FirstOrDefault(method =>
                        !method.IsStatic && method.Name == "ConsumeProduct" &&
                        method.GetParameters().FirstOrDefault()?.ParameterType == product);
                if (consume == null) throw new MissingMethodException("Player.ConsumeProduct(ProductItemInstance)");
                new HarmonyLib.Harmony("schedule2.guest-consumption").Patch(consume,
                    postfix: new HarmonyMethod(typeof(GuestConsumption), nameof(Consumed)));
            }
            catch (Exception error)
            {
                Logger.Warning($"Guest consumption fallback unavailable: {error.GetBaseException().Message}");
            }
        }

        private static void Consumed(object __instance, object __0, bool __runOriginal)
        {
            try
            {
                if (!__runOriginal || __0 == null || __instance is not Component owner ||
                    owner == null || Player.Local is not { } player || player.Transform != owner.transform ||
                    GameBridge.GetMember(__0, "ID") is not string id || string.IsNullOrEmpty(id)) return;

                // Vanilla products have no custom apply callback. Retire a previous
                // hybrid on the owning client even when the host plays solo.
                DrugScreenEffects.ClearOtherHybrid(id);
                if (GameBridge.IsHost) return;
                if (EffectUse.GuestRecipe(id, BatchProducts.Composition) is { } batch)
                    DrugScreenEffects.PlayBatch(id, batch, guestFallback: true);
            }
            catch (Exception error)
            {
                Logger.Warning($"Resolving a guest product effect: {error.GetBaseException().Message}");
            }
        }
    }
}
