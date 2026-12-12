using System;
using System.Linq;
using HarmonyLib;
using S1API.Logging;
using Schedule2.Clinic;
using Schedule2.Core.Clinic;

namespace Schedule2.Products
{
    internal static class BuyerScare
    {
        private static readonly Log Logger = new Log("Schedule2.BuyerScare");

        internal static void Register()
        {
            var customer = GameBridge.GetGameType("ScheduleOne.Economy.Customer");
            if (customer == null) return;

            var harmony = new HarmonyLib.Harmony("schedule2.buyer-scare");
            var prefix = new HarmonyMethod(typeof(BuyerScare), nameof(AllowDeal));
            // Gate both normal generation and forced offers, including orders sent to dealers.
            foreach (var method in AccessTools.GetDeclaredMethods(customer).Where(method =>
                method.Name is "ShouldTryGenerateDeal" or "ShouldTryApproachPlayer" or
                    "OfferContract" or "OfferContractToDealer" or "RequestProduct"))
            {
                try
                {
                    harmony.Patch(method, prefix: prefix);
                }
                catch (Exception exception)
                {
                    Logger.Warning($"Could not intercept {method.Name}: {exception.GetBaseException().Message}");
                }
            }
        }

        internal static void BlockUntil(string id, int until)
        {
            var buyers = ClinicSaveData.State.ScaredBuyers;
            if (!buyers.TryGetValue(id, out int previous) || previous < until) buyers[id] = until;
        }

        internal static void BlockForToday(string id) =>
            BlockUntil(id, (ClinicModule.Now / ClinicMemory.MinutesPerDay + 1) * ClinicMemory.MinutesPerDay);

        internal static bool IsBlocked(string id)
        {
            if (!ClinicModule.Ready || !GameBridge.IsHost ||
                !ClinicSaveData.State.ScaredBuyers.TryGetValue(id, out int until)) return false;
            if (ClinicModule.Now < until) return true;
            ClinicSaveData.State.ScaredBuyers.Remove(id);
            return false;
        }

        private static bool AllowDeal(object __instance)
        {
            if (!ClinicModule.Ready || ClinicSaveData.State.ScaredBuyers.Count == 0) return true;
            return GameBridge.GetMember(__instance, "NPC") is not { } npc ||
                GameBridge.GetMember(npc, "ID") is not string id || !IsBlocked(id);
        }
    }
}
