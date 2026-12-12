using System;
using System.Collections;
using MelonLoader;
using S1API.Entities;
using S1API.GameTime;
using S1API.Law;
using S1API.Logging;
using S1API.Money;
using Schedule2.Config;
using Schedule2.Core.Clinic;
using Schedule2.Core.Minigame;
using Schedule2.Core.Opioids;
using Schedule2.Minigame;
using Schedule2.Products;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Schedule2.Clinic
{
    public sealed class ClinicModule : ISchedule2Module
    {
        private static readonly Log Logger = new Log("Schedule2.Clinic");
        private static readonly System.Random Random = new System.Random();
        private static object? _update;

        internal static bool Ready { get; private set; }
        internal static int Now => ClinicMemory.ToGameMinute(TimeManager.ElapsedDays, TimeManager.CurrentTime);
        internal static bool Open => TimeManager.IsCurrentTimeWithinRange(ModConfig.ClinicOpenHour, ModConfig.ClinicCloseHour)
            && TimeManager.CurrentTime != ModConfig.ClinicCloseHour;
        internal static int Rank => OpioidRegistry.GetCurrentPlayerRankIndex();
        internal static ClinicMemory State => ClinicSaveData.State;

        public int Order => 10;

        public void Initialize() { }

        public void OnPreLoad() => Ready = false;

        public void OnLoadComplete()
        {
            if (_update != null) MelonCoroutines.Stop(_update);
            Ready = true;
            _update = MelonCoroutines.Start(UpdateWorld());
            Logger.Msg("Vance clinic systems ready.");
        }

        public void OnPreSceneChange()
        {
            Ready = false;
            if (_update != null) MelonCoroutines.Stop(_update);
            _update = null;
            ScamMinigameUI.Close(false);
            ClinicLocation.Clear();
            VanceSupply.Reset();
            ClinicSaveData.Reset();
        }

        internal static string? CheckAccess()
        {
            if (!Ready || Player.Local == null) return "The clinic is loading.";
            if (!GameBridge.IsHost) return "This appointment is handled by the host.";
            if (!ClinicLocation.PlayerIsNearby) return "Visit Vance Walk-In for an appointment.";
            return null;
        }

        internal static void OpenIntake()
        {
            if (!Ready) return;
            UpdateProgression();
            ScamMinigameUI.OpenIntake();
        }

        internal static void OpenBusiness()
        {
            if (!Ready) return;
            UpdateProgression();
            ScamMinigameUI.OpenBusiness();
        }

        internal static string? CheckTier(OpioidTier tier) =>
            CheckAccess() ?? State.ClinicBlock(tier, Now, Rank, Open) ??
            (Money.GetCashBalance() < OpioidEconomyRules.ClinicFee(tier) ? "You need more cash for the visit fee." : null);

        internal static ScamSession? Start(OpioidTier tier, AilmentCoverStory story)
        {
            if (CheckTier(tier) != null) return null;
            string outfit = GetOutfit();
            int suspicion = State.BeginVisit(tier, Now, story.Id, outfit);
            var session = new ScamSession(tier, story, outfit, suspicion, State.Corruptibility,
                ModConfig.DifficultyMultiplier, Random);
            Money.ChangeCashBalance(-OpioidEconomyRules.ClinicFee(tier));
            return session;
        }

        internal static string Complete(ScamSession session)
        {
            if (!Ready || !GameBridge.IsHost || session.Outcome is not { } outcome)
                return "The appointment ended.";
            OpioidTier tier = session.Tier;
            State.Record(tier, Now, session.Story.Id, session.Outfit, session.Suspicion, outcome, ModConfig.PoliceHeatMultiplier);
            UpdateProgression();
            if (outcome == ClinicOutcome.ForgeryCaught)
            {
                LawController.ChangeIntensity(0.35f * ModConfig.PoliceHeatMultiplier);
                if (Player.Local != null && ModConfig.PoliceHeatMultiplier > 0)
                    LawManager.CallPolice(Player.Local);
                return "Vance spotted the alteration. Clinic access blocked for 48 hours.";
            }

            if (outcome == ClinicOutcome.Busted)
            {
                if (State.AuditHeat >= OpioidEconomyRules.AuditHeatThreshold)
                    LawController.ChangeIntensity(0.2f * ModConfig.PoliceHeatMultiplier);
                return "Vance ended the appointment and remembered your outfit.";
            }

            if (outcome == ClinicOutcome.WalkedOut)
                return "You left before Vance signed a script.";

            if (State.AuditHeat >= OpioidEconomyRules.AuditHeatThreshold)
                LawController.ChangeIntensity(0.2f * ModConfig.PoliceHeatMultiplier);
            int yield = OpioidEconomyRules.GetClinicYield(tier, outcome == ClinicOutcome.Bumped);
            State.ScriptsToClaim.TryGetValue(tier, out int owed);
            State.ScriptsToClaim[tier] = owed + yield;
            return $"{DrVanceDialogue.Finish}\n{ClaimScript(tier)}";
        }

        internal static string ClaimScript(OpioidTier tier)
        {
            if (CheckAccess() is { } blocked) return blocked;
            if (State.PickupQuantity(tier) == 0) return "Nothing left to collect.";
            int given = State.ClaimScript(tier, GiveProduct);
            if (given == 0) return "Your prescription is still at reception. Check your inventory space and try again.";
            string receipt = $"Received {given} × {OpioidCatalog.GetSpec(tier).DisplayName}.";
            return State.ScriptsToClaim.TryGetValue(tier, out int remaining)
                ? $"{receipt} {remaining} more at reception." : receipt;
        }

        internal static bool GiveProduct(OpioidTier tier, int count)
        {
            var definition = OpioidRegistry.GetProductDefinition(tier);
            if (definition == null || !GameBridge.TryGive(definition, count)) return false;
            definition.Discover();
            return true;
        }

        internal static void UpdateProgression()
        {
            if (!Ready || !GameBridge.IsHost) return;
            State.Refresh(Now);
            State.RefreshProgression(Rank, OpioidRegistry.ComputeDealerTrustScore());
            OpioidRecipes.SetAvailability(State.CanAccess(OpioidTier.Heroin, Rank), State.CanAccess(OpioidTier.Fentanyl, Rank));
            OpioidRecipes.SetCutAvailability(Rank, State.CutRecipeDepths);
        }

        private static string GetOutfit()
        {
            var clothing = Player.Local?.GetCurrentBasicAvatarSettings();
            if (clothing == null) return "";
            return string.Join("|", clothing.Top, (Color32)clothing.TopColor, clothing.Bottom, (Color32)clothing.BottomColor,
                clothing.Shoes, (Color32)clothing.ShoesColor, clothing.Headwear, (Color32)clothing.HeadwearColor,
                clothing.Eyewear, (Color32)clothing.EyewearColor);
        }

        private static IEnumerator UpdateWorld()
        {
            float refreshAt = 0;
            string? previousError = null;
            Logger.Msg($"Vance clinic world update started in {SceneManager.GetActiveScene().name}.");
            while (Ready)
            {
                try
                {
                    ClinicLocation.TickPlacement();
                    bool refreshed = Time.unscaledTime >= refreshAt;
                    if (refreshed)
                    {
                        refreshAt = Time.unscaledTime + 1f;
                        ClinicLocation.Refresh();
                        UpdateProgression();
                        VanceSupply.Refresh();
                        ClinicPhoneApp.Refresh();
                        ClinicContacts.Refresh();
                    }
                    ScamMinigameUI.Tick(Time.unscaledDeltaTime);
                    if (refreshed) previousError = null;
                }
                catch (Exception exception)
                {
                    if (previousError != exception.Message)
                        Logger.Warning($"Clinic update: {exception}");
                    previousError = exception.Message;
                }
                yield return null;
            }
        }
    }
}
