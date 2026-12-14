using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using S1API.Products;
using S1API.Stations;
using S1API.Logging;
using Schedule2.Core.Opioids;
using UnityEngine;

namespace Schedule2.Products
{
    internal static class OpioidRecipes
    {
        private static readonly Log Logger = new Log("Schedule2.Opioids");
        private static ChemistryStationRecipe? _docksSeal;
        private static ChemistryStationRecipe? _docks;
        private static ChemistryStationRecipe? _eliteCrest;
        private static ChemistryStationRecipe? _elite;
        private static readonly Dictionary<(OpioidTier Tier, int Cuts), ChemistryStationRecipe> CutRecipes = new();
        private static bool _attemptedQualityPatch;

        internal static void Register()
        {
            // The seal is a shared inventory item. Spend it on a Docks batch now
            // or save it for the Elite route. Keep the original final recipe IDs.
            _docksSeal ??= RegisterStage(recipe => recipe
                .WithRecipeId("schedule2:docks_seal_recipe")
                .WithTitle("Start · Docks Seal")
                .WithInitialAvailability(false, false)
                .WithIngredient(OpioidCatalog.AceticPrecursorId, 1)
                .WithIngredient(OpioidCatalog.PoppyFlowerId, 1)
                .WithProduct(OpioidCatalog.DocksSealId, 1)
                .WithFinalLiquidColor(new Color(.94f, .61f, .16f))
                .WithCookTimeMinutes(20));
            _docks ??= RegisterStage(recipe => recipe
                .WithRecipeId("schedule2:docks_batch")
                .WithTitle("Docks 2/2 · Stamp Heroin")
                .WithInitialAvailability(false, false)
                .WithIngredient(OpioidCatalog.DocksSealId, 1)
                .WithIngredient(OpioidCatalog.Morphine.ProductId, 1)
                .WithProduct(OpioidCatalog.Heroin.ProductId, 1)
                .WithFinalLiquidColor(new Color(0.63f, 0.44f, 0.29f))
                .WithCookTimeMinutes(35));
            _eliteCrest ??= RegisterStage(recipe => recipe
                .WithRecipeId("schedule2:elite_crest_recipe")
                .WithTitle("Elite 2/3 · Elite Crest")
                .WithInitialAvailability(false, false)
                .WithIngredient(OpioidCatalog.SyntheticPrecursorId, 1)
                .WithIngredient(OpioidCatalog.PoppyFlowerId, 2)
                .WithProduct(OpioidCatalog.EliteCrestId, 1)
                .WithFinalLiquidColor(new Color(.57f, .32f, .84f))
                .WithCookTimeMinutes(35));
            _elite ??= RegisterStage(recipe => recipe
                .WithRecipeId("schedule2:elite_batch")
                .WithTitle("Elite 3/3 · Synthetic Fentanyl")
                .WithInitialAvailability(false, false)
                .WithIngredient(OpioidCatalog.DocksSealId, 1)
                .WithIngredient(OpioidCatalog.EliteCrestId, 1)
                .WithIngredient(OpioidCatalog.CuttingAgentId, 1)
                .WithProduct(OpioidCatalog.Fentanyl.ProductId, 1)
                .WithFinalLiquidColor(new Color(0.30f, 0.57f, 0.86f))
                .WithCookTimeMinutes(50));
            foreach (OpioidDefinitionSpec spec in OpioidCatalog.All)
                EnsureCutRecipe(spec, 1);
        }

        private static ChemistryStationRecipe? RegisterStage(Action<ChemistryStationRecipeBuilder> configure)
        {
            try { return ChemistryStationRecipes.CreateAndRegister(configure); }
            catch (Exception exception)
            {
                // OnLoadComplete retries missing definitions without duplicating earlier stages.
                Logger.Warning($"Could not register a station stage: {exception.GetBaseException().Message}");
                return null;
            }
        }

        private static void EnsureCutRecipe(OpioidDefinitionSpec spec, int cuts)
        {
            if (CutRecipes.ContainsKey((spec.Tier, cuts))) return;
            if (OpioidRegistry.GetPrecursorDefinition(OpioidCatalog.CuttingAgentId) == null ||
                OpioidRegistry.RegisterBatch(spec, cuts - 1)?.HasStationItem != true ||
                OpioidRegistry.RegisterBatch(spec, cuts) is not { } output) return;
            var recipe = ChemistryStationRecipes.CreateAndRegister(builder => builder
                .WithRecipeId(output.ID + "_recipe")
                .WithTitle($"Cut {spec.DisplayName} to {OpioidEconomyRules.PurityLabel(cuts)}")
                .WithInitialAvailability(false, false)
                .WithIngredient(OpioidCatalog.BatchId(spec.Tier, cuts - 1), 1)
                .WithIngredient(OpioidCatalog.CuttingAgentId, 1)
                .WithProduct(output.ID, OpioidEconomyRules.CutYield)
                .WithFinalLiquidColor(new Color(0.68f, 0.61f, 0.72f))
                .WithCookTimeMinutes(15));
            CutRecipes.Add((spec.Tier, cuts), recipe);
        }

        internal static void RestoreCuts(IReadOnlyDictionary<OpioidTier, int> depths)
        {
            foreach (var spec in OpioidCatalog.All)
            {
                if (!depths.TryGetValue(spec.Tier, out int depth)) continue;
                // S1API persists at most 256 custom product descriptors in a save.
                for (int cuts = 2; cuts <= Math.Min(depth, 256); cuts++)
                    EnsureCutRecipe(spec, cuts);
            }
        }

        internal static void SetAvailability(bool docks, bool elite)
        {
            bool docksAvailable = docks && _docksSeal != null && _docks != null;
            bool eliteAvailable = elite && docks && _docksSeal != null && _eliteCrest != null && _elite != null;
            bool sealAvailable = docksAvailable || eliteAvailable;
            ApplyAvailability(_docksSeal, sealAvailable);
            ApplyAvailability(_docks, docksAvailable);
            ApplyAvailability(_eliteCrest, eliteAvailable);
            ApplyAvailability(_elite, eliteAvailable);
        }

        private static void ApplyAvailability(ChemistryStationRecipe? recipe, bool available)
        {
            // A load or another registration can change either flag independently.
            if (recipe != null && (recipe.IsDiscovered != available || recipe.IsUnlocked != available))
                recipe.SetAvailability(available, available);
        }

        internal static void SetCutAvailability(int rank, Dictionary<OpioidTier, int>? depths = null,
            bool checkDiscovered = true)
        {
            if (depths != null && rank >= OpioidCatalog.Codeine.RequiredRankIndex)
            {
                // Advancing a tier's depth also skips duplicate stacks and already known cuts.
                foreach (var item in GameBridge.CarriedItems()) DiscoverCut(item.Id, rank, depths);
                if (checkDiscovered)
                    foreach (var product in ProductManager.DiscoveredProducts)
                        if (product != null) DiscoverCut(product.ID, rank, depths);
            }
            foreach (var recipe in CutRecipes)
            {
                var (tier, cuts) = recipe.Key;
                bool available = !MixingStations.Ready && rank >= OpioidCatalog.GetSpec(tier).RequiredRankIndex &&
                    (cuts == 1 || (depths != null && depths.TryGetValue(tier, out int depth) && cuts <= depth));
                ApplyAvailability(recipe.Value, available);
            }
        }

        private static void DiscoverCut(string id, int rank, Dictionary<OpioidTier, int> depths)
        {
            if (!OpioidCatalog.TryGetBatch(id, out var spec, out int cuts) ||
                cuts <= 0 || cuts == int.MaxValue || rank < spec.RequiredRankIndex) return;
            if (depths.TryGetValue(spec.Tier, out int previous) && cuts < previous) return;
            EnsureCutRecipe(spec, cuts + 1);
            if (CutRecipes.ContainsKey((spec.Tier, cuts + 1)))
                depths[spec.Tier] = cuts + 1;
        }

        internal static void PatchCutQuality()
        {
            if (_attemptedQualityPatch) return;
            var stationRecipe = GameBridge.GetGameType("ScheduleOne.StationFramework.StationRecipe");
            if (stationRecipe == null) return;
            _attemptedQualityPatch = true;
            var original = AccessTools.GetDeclaredMethods(stationRecipe)
                .FirstOrDefault(method => method.Name == "CalculateQuality" && method.ReturnType.Name == "EQuality");
            if (original == null)
            {
                Logger.Warning("Could not find native chemistry recipe quality calculation.");
                return;
            }
            try
            {
                new HarmonyLib.Harmony("schedule2.cut-quality").Patch(original,
                    postfix: new HarmonyMethod(typeof(OpioidRecipes), nameof(CutQualityPatch)));
            }
            catch (Exception ex)
            {
                Logger.Warning($"Could not apply chemistry quality limits: {ex.GetBaseException().Message}");
            }
        }

        // The native enum belongs to a different assembly on each game backend.
        private static System.Reflection.MethodInfo CutQualityPatch(System.Reflection.MethodBase original) =>
            AccessTools.Method(typeof(OpioidRecipes), nameof(ApplyCutQuality))
                .MakeGenericMethod(((System.Reflection.MethodInfo)original).ReturnType);

        private static void ApplyCutQuality<T>(object __instance, ref T __result) where T : struct, Enum
        {
            if (GameBridge.GetMember(__instance, "RecipeID") is not string id ||
                !id.EndsWith("_recipe", StringComparison.Ordinal) ||
                !OpioidCatalog.TryGetBatch(id.Substring(0, id.Length - "_recipe".Length), out _, out int cuts) ||
                cuts <= 0) return;
            int quality = Math.Min(Convert.ToInt32(__result), OpioidEconomyRules.CutQuality(cuts));
            __result = (T)Enum.ToObject(typeof(T), quality);
        }
    }
}
