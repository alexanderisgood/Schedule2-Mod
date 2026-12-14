using System;
using S1API.Interaction;
using S1API.Logging;
using Schedule2.Core.Clinic;
using Schedule2.Core.Opioids;
using Schedule2.Minigame;
using Schedule2.Products;
using UnityEngine;

namespace Schedule2.Clinic
{
    internal sealed class ClinicPoppies
    {
        private static readonly Log Logger = new Log("Schedule2.Poppies");
        private readonly (GameObject Pot, Transform Soil)[] _planters;
        private readonly PoppyModel?[] _plants = new PoppyModel?[PoppyGarden.PlanterCount];
        private readonly PoppySeed?[] _failedVisuals = new PoppySeed?[PoppyGarden.PlanterCount];
        private readonly (PoppySeed? Seed, int Remaining, bool Accessible)[] _displayed =
            new (PoppySeed?, int, bool)[PoppyGarden.PlanterCount];
        private readonly InteractionPrompt?[] _prompts;

        internal ClinicPoppies(ClinicBuilding building)
        {
            _planters = building.AddPoppyTray(PoppyGarden.PlanterCount);
            _prompts = new InteractionPrompt?[_planters.Length];
        }

        internal void PlacePrompts()
        {
            for (int index = 0; index < _planters.Length; index++)
            {
                int planter = index;
                _prompts[index] = InteractionPrompt.CreateBuilder(_planters[index].Pot)
                    .WithMessage("Poppy planter").WithRange(1.6f).WithPriority(6)
                    .OnInteractionStarted(() => Interact(planter)).Build();
            }
        }

        internal void Refresh()
        {
            var state = ClinicModule.State;
            var garden = state.Poppies;
            int now = garden.ReadyAt.Count > 0 ? ClinicModule.Now : 0;
            bool accessible = state.SecondOpinion && GameBridge.IsHost;
            for (int index = 0; index < _planters.Length; index++)
            {
                bool planted = garden.ReadyAt.TryGetValue(index, out int ready);
                var seed = planted ? garden.SeedAt(index) : default;
                int remaining = planted ? Math.Max(0, ready - now) : 0;
                var display = (planted ? seed : (PoppySeed?)null, remaining, accessible);
                if (_displayed[index] == display) continue;
                if (_plants[index] is { } previous && (!planted || previous.Seed != seed))
                {
                    previous.Dispose();
                    _plants[index] = null;
                }
                if (!planted) _failedVisuals[index] = null;
                else if (_failedVisuals[index] != seed)
                {
                    try
                    {
                        var plant = _plants[index] ??= PoppyModel.Create(_planters[index].Soil, (int)seed);
                        float progress = 1f - remaining / (float)PoppyGarden.SeedInfo(seed).Minutes;
                        // The open flower is the clinic's cue that harvesting is available.
                        plant.SetGrowth(progress, bloomAt: 1f);
                    }
                    catch (Exception ex)
                    {
                        _plants[index]?.Dispose();
                        _plants[index] = null;
                        _failedVisuals[index] = seed;
                        Logger.Warning($"Could not display the {seed} poppy: {ex.GetBaseException().Message}");
                    }
                }

                string label = !accessible ? "Poppy planter" : !planted ? "Plant poppy seeds" :
                    remaining == 0 ? "Harvest poppy flowers" : $"Poppies growing · {ClinicMemory.FormatRemaining(remaining)}";
                if (_prompts[index] is { } prompt && prompt.Message != label) prompt.SetMessage(label);
                _displayed[index] = display;
            }
        }

        internal void Clear()
        {
            foreach (InteractionPrompt? prompt in _prompts) prompt?.Remove();
            foreach (var plant in _plants) plant?.Dispose();
        }

        private void Interact(int planter)
        {
            if (ClinicModule.CheckAccess() is { } blocked)
            {
                ScamMinigameUI.ShowNotice(blocked);
                return;
            }
            if (!ClinicModule.State.SecondOpinion)
            {
                ScamMinigameUI.ShowNotice("Complete Second Opinion to use the planters.");
                return;
            }

            var definition = OpioidRegistry.GetPrecursorDefinition(OpioidCatalog.PoppyFlowerId);
            if (definition == null)
            {
                ScamMinigameUI.ShowNotice("Poppy supplies are unavailable.");
                return;
            }

            var garden = ClinicModule.State.Poppies;
            int now = ClinicModule.Now;
            if (!garden.ReadyAt.TryGetValue(planter, out int ready))
            {
                ScamMinigameUI.ChoosePoppySeed(seed => Plant(planter, seed));
                return;
            }
            else if (now < ready)
            {
                ScamMinigameUI.ShowNotice($"Poppies are ready in {ClinicMemory.FormatRemaining(ready - now)}.");
            }
            else
            {
                int count = PoppyGarden.SeedInfo(garden.SeedAt(planter)).Yield;
                ScamMinigameUI.ShowNotice(garden.TryHarvest(planter, now, () => GameBridge.TryGive(definition, count)) ?
                    $"Harvested {count} × {definition.Name}." : "Make room in your inventory and try again.");
            }
            Refresh();
        }

        private void Plant(int planter, PoppySeed seed)
        {
            if (ClinicModule.CheckAccess() != null || !ClinicModule.State.SecondOpinion) return;
            var variety = PoppyGarden.SeedInfo(seed);
            bool planted = ClinicModule.State.Poppies.TryPlant(planter, ClinicModule.Now, seed,
                () => GameBridge.TryTakeOne(variety.Id));
            ScamMinigameUI.ShowNotice(planted ? $"Planted {variety.Name}." : "That seed or planter is unavailable.");
            Refresh();
        }
    }
}
