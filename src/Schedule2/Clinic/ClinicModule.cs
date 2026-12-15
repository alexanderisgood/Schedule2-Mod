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
using Schedule2.Core.Performance;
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
        internal static int Rank => !GameBridge.IsHost && ClinicCoop.HasSnapshot
            ? ClinicCoop.HostRank : OpioidRegistry.GetCurrentPlayerRankIndex();
        internal static ClinicMemory State => GameBridge.IsHost ? ClinicSaveData.State : ClinicCoop.Snapshot;
        internal static bool Synced => GameBridge.IsHost || ClinicCoop.HasSnapshot;
        internal static bool SeedsUnlocked => Synced && State.SeedsAvailable(Rank);
        internal static string SeedLockHint
        {
            get
            {
                var recipe = OpioidCatalog.Heroin;
                int rank = Rank;
                string next = !State.SecondOpinion
                    ? "At Hustler II, the host can read the exam room ledger or finish three visits, then confront Vance."
                    : rank < recipe.RequiredRankIndex
                        ? "Check your rank on the phone."
                        : State.VanceTrust < recipe.RequiredVanceTrust
                            ? $"A successful standard appointment adds {ClinicMemory.SignedTrustGain} trust."
                            : "Recruit dealers and improve your relationships with them.";
                return $"{State.MissingSeedRequirement(rank)}. {next}\n" +
                    $"{recipe.RankName} · Vance {State.VanceTrust}/{recipe.RequiredVanceTrust}% · Dealer {State.DealerTrust}/{recipe.RequiredDealerTrust}%";
            }
        }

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

        internal static string? CheckVisit()
        {
            if (!Ready || Player.Local is not { } player) return "The clinic is loading.";
            if (!Synced) return "Waiting for clinic records. Check that both players have the same mod version.";
            if (!ClinicLocation.NearClinic(player.Position)) return "Visit Vance Walk-In for an appointment.";
            return null;
        }

        // The wholesale ledger and shared clinic planters still belong to the world owner.
        internal static string? CheckAccess() => CheckVisit() ??
            (GameBridge.IsHost ? null : "The host manages the back room and clinic planters.");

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
            CheckVisit() ?? (ClinicCoop.Reserved ? "Vance is seeing another patient." : null) ??
            State.ClinicBlock(tier, Now, Rank, Open) ??
            (Money.GetCashBalance() < OpioidEconomyRules.ClinicFee(tier) ? "You need more cash for the visit fee." : null);

        internal static ScamSession? Start(OpioidTier tier, AilmentCoverStory story)
        {
            if (!GameBridge.IsHost || CheckTier(tier) != null) return null;
            string outfit = GetOutfit(Player.Local);
            int suspicion = State.BeginVisit(tier, Now, story.Id, outfit);
            var session = new ScamSession(tier, story, outfit, suspicion, State.Corruptibility,
                ModConfig.DifficultyMultiplier, Random);
            Money.ChangeCashBalance(-OpioidEconomyRules.ClinicFee(tier));
            return session;
        }

        internal static string Complete(ScamSession session) => GameBridge.IsHost
            ? Complete(session, null, null, out _) : ClinicCoop.Finish(session);

        internal static string Complete(ScamSession session, Player? guest, string? patientId, out int issued)
        {
            issued = 0;
            if (!GameBridge.IsHost || !Ready || session.Outcome is not { } outcome || (guest == null) != (patientId == null))
                return "The appointment ended.";
            OpioidTier tier = session.Tier;
            issued = State.Record(tier, Now, session.Story.Id, session.Outfit, session.Suspicion, outcome,
                ModConfig.PoliceHeatMultiplier, patientId);
            UpdateProgression();
            if (outcome == ClinicOutcome.ForgeryCaught)
            {
                LawController.ChangeIntensity(0.35f * ModConfig.PoliceHeatMultiplier);
                if ((guest ?? Player.Local) is { } patient && ModConfig.PoliceHeatMultiplier > 0)
                    LawManager.CallPolice(patient);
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

            if (issued == 0) return "Vance couldn't issue that amount. Check your allowance at reception.";
            if (State.AuditHeat >= OpioidEconomyRules.AuditHeatThreshold)
                LawController.ChangeIntensity(0.2f * ModConfig.PoliceHeatMultiplier);
            return guest != null ? DrVanceDialogue.Finish : $"{DrVanceDialogue.Finish}\n{ClaimScript(tier, issued)}";
        }

        internal static string ClaimScript(OpioidTier tier, int requested = ClinicMemory.ReceptionPickup)
        {
            if (!GameBridge.IsHost) return ClinicCoop.Claim(tier);
            if (CheckAccess() is { } blocked) return blocked;
            if (State.PickupQuantity(tier) == 0) return "Nothing left to collect.";
            int given = State.ClaimScript(tier, GiveProduct, requested);
            if (given == 0) return "Your prescription is still at reception. Check your inventory space and try again.";
            State.ScriptsToClaim.TryGetValue(tier, out int remaining);
            return Receipt(tier, given, remaining);
        }

        internal static string Receipt(OpioidTier tier, int count, int waiting)
        {
            string message = $"Received {count} × {OpioidCatalog.GetSpec(tier).DisplayName}.";
            if (waiting > 0) message += $" {waiting} more at reception.";
            if (tier != OpioidTier.Codeine) return message;
            var today = State.CodeineToday(Now);
            return message + " Packed for sale. List it under Products → Opioids for orders." +
                $"\nYour Codeine allowance today · {today.Remaining} of {today.Limit} left.";
        }

        internal static bool GiveProduct(OpioidTier tier, int count) =>
            GameBridge.IsHost && OpioidRegistry.TryGivePrescription(tier, count);

        internal static string PurchaseSeed(string id) => GameBridge.IsHost
            ? SeedDealer.BuyLocal(id) : ClinicCoop.PurchaseSeed(id);

        internal static void UpdateProgression()
        {
            if (!Ready || !GameBridge.IsHost) return;
            int rank = Rank;
            RefreshProgression(rank, checkDealers: true);
            OpioidRecipes.SetCutAvailability(rank, State.CutRecipeDepths);
        }

        private static void RefreshProgression(int rank, bool checkDealers)
        {
            var state = State;
            state.Refresh(Now);
            // The save keeps the highest trust ever earned. A capped score cannot improve.
            int trust = checkDealers && state.DealerTrust < 100
                ? OpioidRegistry.ComputeDealerTrustScore() : state.DealerTrust;
            state.RefreshProgression(rank, trust);
            OpioidRecipes.SetAvailability(state.CanAccess(OpioidTier.Heroin, rank), state.CanAccess(OpioidTier.Fentanyl, rank));
        }

        internal static string GetOutfit(Player player)
        {
            var clothing = player.GetCurrentBasicAvatarSettings();
            if (clothing == null) return "";
            return string.Join("|", clothing.Top, (Color32)clothing.TopColor, clothing.Bottom, (Color32)clothing.BottomColor,
                clothing.Shoes, (Color32)clothing.ShoesColor, clothing.Headwear, (Color32)clothing.HeadwearColor,
                clothing.Eyewear, (Color32)clothing.EyewearColor);
        }

        private static IEnumerator UpdateWorld()
        {
            float refreshAt = 0, checkDealersAt = 0, checkProductsAt = 0;
            int lastRank = -1;
            bool refreshCuts = false;
            string? previousError = null;
            Logger.Msg($"Vance clinic world update started in {SceneManager.GetActiveScene().name}.");
            while (Ready)
            {
                try
                {
                    using var timing = FrameTiming.Measure(refreshCuts ? FrameArea.Recipes : FrameArea.Clinic);
                    ClinicLocation.TickPlacement();
                    float now = Time.unscaledTime;
                    bool refreshed = false;
                    if (refreshCuts)
                    {
                        // Don't enumerate inventory and every discovered product on the NPC scan frame.
                        refreshCuts = false;
                        if (GameBridge.IsHost)
                        {
                            int rank = Rank;
                            bool checkProducts = !MixingStations.Ready || rank != lastRank || now >= checkProductsAt;
                            OpioidRecipes.SetCutAvailability(rank, State.CutRecipeDepths, checkProducts);
                            if (checkProducts) checkProductsAt = now + 4f;
                            lastRank = rank;
                        }
                        refreshed = true;
                    }
                    else if (now >= refreshAt)
                    {
                        refreshAt = now + 1f;
                        var phone = ClinicPhoneApp.Visible;
                        bool host = GameBridge.IsHost;
                        int rank = Rank;
                        if (host)
                        {
                            bool checkDealers = now >= checkDealersAt || rank != lastRank || phone != null ||
                                ScamMinigameUI.IsOpen || ClinicCoop.Reserved || ClinicLocation.PlayerIsNearby;
                            RefreshProgression(rank, checkDealers);
                            refreshCuts = true;
                            if (checkDealers) checkDealersAt = now + 4f;
                        }
                        // Character and map setup can lag behind a co-op join. Update
                        // the records and the phone even when the NPCs aren't ready.
                        phone?.RefreshStatus();
                        var doctor = ClinicContacts.Spawned<DrVanceNPC>();
                        var mara = ClinicContacts.Spawned<SeedDealer>();
                        ClinicLocation.Refresh(doctor, mara);
                        if (host)
                        {
                            VanceSupply.Refresh(doctor);
                            ClinicContacts.Refresh(doctor, mara, rank);
                        }
                        refreshed = !refreshCuts;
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
