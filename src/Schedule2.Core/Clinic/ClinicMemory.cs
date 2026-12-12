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
        public int ScriptDay { get; set; } = -1;
        public int ScriptsOnDay { get; set; }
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

        public int PickupQuantity(OpioidTier tier) =>
            ScriptsToClaim.TryGetValue(tier, out int owed) ? Math.Clamp(owed, 0, 4) : 0;

        public int ClaimScript(OpioidTier tier, Func<OpioidTier, int, bool> give)
        {
            int quantity = PickupQuantity(tier);
            if (quantity == 0 || !give(tier, quantity)) return 0;
            int remaining = ScriptsToClaim[tier] - quantity;
            if (remaining == 0) ScriptsToClaim.Remove(tier);
            else ScriptsToClaim[tier] = remaining;
            return quantity;
        }

        public int CooldownRemaining(OpioidTier tier, int minute) =>
            NextScript.TryGetValue(tier, out int until) ? Math.Max(0, until - minute) : 0;

        public bool CanAccess(OpioidTier tier, int rank) =>
            OpioidEconomyRules.CanAccessTier(tier, rank, VanceTrust, DealerTrust, SecondOpinion, ScamCount);

        public bool SeedsAvailable(int rank) =>
            CanAccess(OpioidTier.Heroin, rank) || CanAccess(OpioidTier.Fentanyl, rank);

        public void RefreshProgression(int rank, int dealerTrust)
        {
            DealerTrust = Math.Max(DealerTrust, Math.Clamp(dealerTrust, 0, 100));
            Prestige = Math.Max(Prestige, rank);
            foreach (OpioidDefinitionSpec spec in OpioidCatalog.All)
                if (CanAccess(spec.Tier, rank))
                    UnlockedTiers.Add(spec.Tier);
        }

        public string? ClinicBlock(OpioidTier tier, int minute, int rank, bool open)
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
            if (DailyScripts(minute) >= OpioidEconomyRules.MaxClinicScriptsPerDay) return "Today's prescriptions are used up.";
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

        public void Record(OpioidTier tier, int minute, string story, string outfit, int suspicion,
            ClinicOutcome outcome, float heatScale)
        {
            Refresh(minute);
            Visits.Add(new ClinicVisit { Minute = minute, Story = story, Outcome = outcome });
            if (Visits.Count > 3)
                Visits.RemoveRange(0, Visits.Count - 3);
            CarryoverSuspicion = Math.Clamp(suspicion / 4, 0, 25);

            if (outcome == ClinicOutcome.Standard || outcome == ClinicOutcome.Bumped)
            {
                bool bumped = outcome == ClinicOutcome.Bumped;
                ScriptsOnDay = DailyScripts(minute) + 1;
                ScriptDay = minute / MinutesPerDay;
                NextScript[tier] = minute + (int)(OpioidEconomyRules.GetTierCooldownHours(tier) * 60);
                ScamCount++;
                VanceTrust = Math.Min(100, VanceTrust + (bumped ? 8 : 10));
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
        }

        public static string FormatRemaining(int minutes) =>
            minutes < 60 ? $"{minutes}m" : $"{minutes / 60}h {minutes % 60:00}m";

        private void AddAuditHeat(int amount, float scale) =>
            AuditHeat = Math.Clamp(AuditHeat + (int)Math.Round(amount * Math.Clamp(scale, 0, 5)), 0, 100);
    }
}
