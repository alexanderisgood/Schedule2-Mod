using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Clinic
{
    public enum ClinicOutcome { Standard, Bumped, Busted, ForgeryCaught, WalkedOut }

    public sealed class ClinicVisit
    {
        public int Minute { get; set; }
        public string Story { get; set; } = "";
        public ClinicOutcome Outcome { get; set; }
    }

    // The save contains independent cooldowns and counters because the visit log is capped.
    public sealed class ClinicMemory
    {
        public const int MinutesPerDay = 1440;
        public const int RepeatWindow = 48 * 60;
        public const int BanDuration = 48 * 60;
        public const int SupplierInterval = 24 * 60;
        public const int ReceptionPickup = 4;
        public const int SignedTrustGain = 10;
        public const int AlteredTrustGain = 8;
        private const int DayStartsAt = 7 * 60;

        public List<ClinicVisit> Visits { get; set; } = new List<ClinicVisit>();
        public Dictionary<OpioidTier, int> NextScript { get; set; } = new Dictionary<OpioidTier, int>();
        public HashSet<OpioidTier> UnlockedTiers { get; set; } = new HashSet<OpioidTier>();
        public Dictionary<string, int> ScaredBuyers { get; set; } = new Dictionary<string, int>();
        public Dictionary<string, int> PendingBuyerReactions { get; set; } = new Dictionary<string, int>();
        public int VanceTrust { get; set; }
        public int DealerTrust { get; set; }
        public int Prestige { get; set; }
        public int Corruptibility { get; set; }
        public int ScamCount { get; set; }
        public bool FoundClue { get; set; }
        public bool QuestOffered { get; set; }
        public bool SecondOpinion { get; set; }
        public bool MaraTextSent { get; set; }
        public bool VanceTextSent { get; set; }
        public bool VanceWholesaleTextSent { get; set; }
        public int AuditHeat { get; set; }
        public int AuditDay { get; set; } = -1;
        // Keep the original shared ledger intact for Percs, Morphine and pre-upgrade visits.
        public int ScriptDay { get; set; } = -1;
        public int ScriptsOnDay { get; set; }
        public int CodeineDay { get; set; } = -1;
        public int CodeineIssued { get; set; }
        public Dictionary<string, int> GuestCodeineIssued { get; set; } = new();
        public int CarryoverSuspicion { get; set; }
        public string? FlaggedOutfit { get; set; }
        public int BanUntil { get; set; }
        public int NextOrder { get; set; }
        public int DropReady { get; set; }
        public string? DropId { get; set; }
        public bool IsMeetup { get; set; }
        public int PendingUnits { get; set; }
        public Dictionary<OpioidTier, int> ScriptsToClaim { get; set; } = new Dictionary<OpioidTier, int>();
        // Host save, keyed by a stable player identifier. Guests cannot collect other players' scripts.
        public Dictionary<string, Dictionary<OpioidTier, int>> GuestScripts { get; set; } = new();
        public OpioidTier? PendingDrop { get; set; }
        public PoppyGarden Poppies { get; set; } = new PoppyGarden();
        public Dictionary<OpioidTier, int> CutRecipeDepths { get; set; } = new Dictionary<OpioidTier, int>();

        public static int ToGameMinute(int elapsedDays, int clockHoursAndMinutes)
        {
            int hours = clockHoursAndMinutes / 100;
            int localMinutes = hours * 60 + clockHoursAndMinutes % 100;
            int minutesSinceWake = (localMinutes + MinutesPerDay - DayStartsAt) % MinutesPerDay;
            return elapsedDays * MinutesPerDay + minutesSinceWake;
        }

        public void Refresh(int minute)
        {
            int day = minute / MinutesPerDay;
            if (day > AuditDay)
            {
                if (AuditDay >= 0)
                    AuditHeat = OpioidEconomyRules.DecayAuditHeat(AuditHeat, day - AuditDay);
                AuditDay = day;
            }
        }

        public int DailyScripts(int minute) => ScriptDay == minute / MinutesPerDay ? ScriptsOnDay : 0;

        public CodeineAllowance CodeineToday(int minute, string? patient = null)
        {
            int issued = 0;
            if (CodeineDay == minute / MinutesPerDay)
            {
                if (patient == null) issued = CodeineIssued;
                else GuestCodeineIssued.TryGetValue(patient, out issued);
            }
            return new CodeineAllowance(VanceTrust, issued);
        }

        public ClinicYieldSpec Offer(OpioidTier tier, int minute, string? patient = null) =>
            tier == OpioidTier.Codeine ? CodeineToday(minute, patient).Offer : OpioidCatalog.GetSpec(tier).ClinicYield;

        private Dictionary<OpioidTier, int>? Claims(string? patient)
        {
            if (patient == null) return ScriptsToClaim;
            return GuestScripts.TryGetValue(patient, out var claims) ? claims : null;
        }

        // Try the new prescription in full. Later pickups stay small so limited inventory
        // space never strands a large script or an older save's accumulated balance.
        public int PickupQuantity(OpioidTier tier, int requested = ReceptionPickup, string? patient = null)
        {
            int maximum = tier == OpioidTier.Codeine ? CodeineAllowance.Maximum : ReceptionPickup;
            return Claims(patient) is { } claims && claims.TryGetValue(tier, out int owed)
                ? Math.Clamp(Math.Min(owed, requested), 0, maximum) : 0;
        }

        public bool ConfirmPickup(OpioidTier tier, int quantity, string? patient = null)
        {
            if (quantity <= 0 || PickupQuantity(tier, quantity, patient) != quantity || Claims(patient) is not { } claims)
                return false;
            int remaining = claims[tier] - quantity;
            if (remaining == 0) claims.Remove(tier);
            else claims[tier] = remaining;
            return true;
        }

        public int ClaimScript(OpioidTier tier, Func<OpioidTier, int, bool> give, int requested = ReceptionPickup)
        {
            int quantity = PickupQuantity(tier, requested);
            if (quantity == 0 || !give(tier, quantity)) return 0;
            ConfirmPickup(tier, quantity);
            return quantity;
        }

        public int CooldownRemaining(OpioidTier tier, int minute) =>
            NextScript.TryGetValue(tier, out int until) ? Math.Max(0, until - minute) : 0;

        public bool CanAccess(OpioidTier tier, int rank) =>
            OpioidEconomyRules.CanAccessTier(tier, rank, VanceTrust, DealerTrust, SecondOpinion, ScamCount);

        public bool SeedsAvailable(int rank) =>
            UnlockedTiers?.Contains(OpioidTier.Heroin) == true || UnlockedTiers?.Contains(OpioidTier.Fentanyl) == true ||
            CanAccess(OpioidTier.Heroin, rank) || CanAccess(OpioidTier.Fentanyl, rank);

        public string? MissingSeedRequirement(int rank)
        {
            if (SeedsAvailable(rank)) return null;
            var recipe = OpioidCatalog.Heroin;
            if (!SecondOpinion) return "Complete Second Opinion";
            if (rank < recipe.RequiredRankIndex) return $"Reach {recipe.RankName}";
            if (VanceTrust < recipe.RequiredVanceTrust) return $"Vance trust {VanceTrust}/{recipe.RequiredVanceTrust}%";
            return $"Dealer trust {DealerTrust}/{recipe.RequiredDealerTrust}%";
        }

        public static int ScoreDealers(IEnumerable<float> relationships)
        {
            float total = 0f;
            foreach (float value in relationships)
            {
                float relationship = float.IsNaN(value) ? 0f : Math.Clamp(value, 0f, 1f);
                total += 12f + 18f * relationship;
                if (total >= 100f) return 100;
            }
            return (int)Math.Round(total);
        }

        public void RefreshProgression(int rank, int dealerTrust)
        {
            UnlockedTiers ??= new();
            DealerTrust = Math.Max(DealerTrust, Math.Clamp(dealerTrust, 0, 100));
            Prestige = Math.Max(Prestige, rank);
            foreach (OpioidDefinitionSpec spec in OpioidCatalog.All)
                if (CanAccess(spec.Tier, rank))
                    UnlockedTiers.Add(spec.Tier);
        }

        public string? ClinicBlock(OpioidTier tier, int minute, int rank, bool open, string? patient = null)
        {
            OpioidDefinitionSpec spec = OpioidCatalog.GetSpec(tier);
            if (!spec.IsClinicScammable) return "Available from Vance after Second Opinion.";
            if (!open) return "Walk-ins are closed. Check VanceCare for hours.";
            if (minute < BanUntil) return $"Clinic ban · {FormatRemaining(BanUntil - minute)} left";
            if (rank < spec.RequiredRankIndex) return $"Reach {spec.RankName}.";
            if (VanceTrust < spec.RequiredVanceTrust) return $"Reach {spec.RequiredVanceTrust}% Vance trust.";
            if (DealerTrust < spec.RequiredDealerTrust) return $"Reach {spec.RequiredDealerTrust}% dealer trust.";
            if (spec.RequiresSecondOpinion && !SecondOpinion) return "Complete Second Opinion.";
            int missing = spec.RequiredCompletedScams - ScamCount;
            if (missing > 0) return missing == 1 ? "Complete 1 more visit." : $"Complete {missing} more visits.";
            if (tier == OpioidTier.Codeine)
            {
                if (CodeineToday(minute, patient).Remaining == 0) return "You've used today's Codeine allowance.";
            }
            else if (DailyScripts(minute) >= OpioidEconomyRules.MaxClinicScriptsPerDay)
                return "Today's shared prescriptions are used up.";
            // A legacy save can still have a running Codeine timer. Let it expire once.
            int cooldown = CooldownRemaining(tier, minute);
            return cooldown > 0 ? $"Restocks in {FormatRemaining(cooldown)}" : null;
        }

        public int BeginVisit(OpioidTier tier, int minute, string story, string outfit)
        {
            Refresh(minute);
            int suspicion = CarryoverSuspicion + (10 * (int)tier - 5);
            if (Visits.Any(visit => visit.Story == story && minute - visit.Minute < RepeatWindow))
                suspicion += 25;
            if (Visits.Count > 0 && minute - Visits[Visits.Count - 1].Minute < 6 * 60)
                suspicion += 15;
            if (FlaggedOutfit != null)
            {
                if (FlaggedOutfit == outfit)
                    suspicion += 30;
                else
                    FlaggedOutfit = null;
            }
            if (AuditHeat >= OpioidEconomyRules.AuditHeatThreshold)
                suspicion += OpioidEconomyRules.HighAuditSuspicionPenalty;
            return Math.Clamp(suspicion, 0, 100);
        }

        private int Issue(OpioidTier tier, int minute, bool bumped, string? patient)
        {
            // Use the offer shown on the pad before this visit earns any trust.
            var offer = Offer(tier, minute, patient);
            int issued = offer.GetYield(bumped);
            if (issued <= 0 || (bumped && issued <= offer.StandardYield) || CooldownRemaining(tier, minute) > 0)
                return 0;
            int day = minute / MinutesPerDay;
            if (tier == OpioidTier.Codeine)
            {
                if (CodeineDay != day)
                {
                    CodeineDay = day;
                    CodeineIssued = 0;
                    GuestCodeineIssued.Clear();
                }
                if (patient == null) CodeineIssued += issued;
                else
                {
                    GuestCodeineIssued.TryGetValue(patient, out int prior);
                    GuestCodeineIssued[patient] = prior + issued;
                }
            }
            else
            {
                int filled = DailyScripts(minute);
                if (filled >= OpioidEconomyRules.MaxClinicScriptsPerDay) return 0;
                ScriptsOnDay = filled + 1;
                ScriptDay = day;
                NextScript[tier] = minute + (int)(OpioidEconomyRules.GetTierCooldownHours(tier) * 60);
            }

            // Signing consumes allowance even if the inventory or the network is unavailable.
            var claims = ScriptsToClaim;
            if (patient != null && !GuestScripts.TryGetValue(patient, out claims))
                GuestScripts[patient] = claims = new();
            claims.TryGetValue(tier, out int owed);
            claims[tier] = owed + issued;
            return issued;
        }

        public int Record(OpioidTier tier, int minute, string story, string outfit, int suspicion,
            ClinicOutcome outcome, float heatScale, string? patient = null)
        {
            Refresh(minute);
            int issued = 0;
            bool bumped = outcome == ClinicOutcome.Bumped;
            if (outcome == ClinicOutcome.Standard || bumped)
            {
                issued = Issue(tier, minute, bumped, patient);
                if (issued == 0) return 0;
            }
            Visits.Add(new ClinicVisit { Minute = minute, Story = story, Outcome = outcome });
            if (Visits.Count > 3)
                Visits.RemoveRange(0, Visits.Count - 3);
            CarryoverSuspicion = Math.Clamp(suspicion / 4, 0, 25);

            if (issued > 0)
            {
                ScamCount++;
                VanceTrust = Math.Min(100, VanceTrust + (bumped ? AlteredTrustGain : SignedTrustGain));
                if (bumped)
                    Corruptibility = Math.Min(100, Corruptibility + 5);
                AddAuditHeat(OpioidEconomyRules.GetClinicAuditHeatGain(tier), heatScale);
            }
            else if (outcome == ClinicOutcome.Busted || outcome == ClinicOutcome.ForgeryCaught)
            {
                FlaggedOutfit = outfit;
                if (outcome == ClinicOutcome.ForgeryCaught)
                {
                    BanUntil = minute + BanDuration;
                    AddAuditHeat(35, heatScale);
                }
            }
            return issued;
        }

        public static string FormatRemaining(int minutes) =>
            minutes < 60 ? $"{minutes}m" : $"{minutes / 60}h {minutes % 60:00}m";

        private void AddAuditHeat(int amount, float scale) =>
            AuditHeat = Math.Clamp(AuditHeat + (int)Math.Round(amount * Math.Clamp(scale, 0, 5)), 0, 100);
    }
}
