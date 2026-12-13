using System.Text.Json;
using Schedule2.Core.Clinic;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public class ClinicMemoryTests
{
    private const int Morning = 8 * 60;

    [Fact]
    public void LockedAppointmentsExplainOnlyTheNextUnmetRequirement()
    {
        var memory = new ClinicMemory();
        Assert.Equal("Reach Hoodlum I.", memory.ClinicBlock(OpioidTier.Codeine, Morning, 0, true));
        string? PercsGate() => memory.ClinicBlock(OpioidTier.Percs, Morning, 35, true);
        Assert.Equal("Reach 15% Vance trust.", PercsGate());
        memory.VanceTrust = 15;
        Assert.Equal("Reach 10% dealer trust.", PercsGate());
        memory.DealerTrust = 10;
        Assert.Equal("Complete 1 more visit.", PercsGate());
        memory.ScamCount = 1;
        Assert.Null(PercsGate());
    }

    [Fact]
    public void ReceptionOffersOnlyWhatItCanHandOverAndRetainsTheRest()
    {
        const OpioidTier tier = OpioidTier.Codeine;
        var memory = new ClinicMemory();
        memory.ScriptsToClaim[tier] = 6;
        Assert.Equal(4, memory.PickupQuantity(tier));
        Assert.Equal(0, memory.ClaimScript(tier, (_, _) => false));
        Assert.Equal(6, memory.ScriptsToClaim[tier]);
        Assert.Equal(4, memory.ClaimScript(tier, (product, count) => product == tier && count == 4));
        memory = JsonSerializer.Deserialize<ClinicMemory>(JsonSerializer.Serialize(memory))!;
        Assert.Equal(2, memory.PickupQuantity(tier));
        Assert.Equal(2, memory.ClaimScript(tier, (_, count) => count == 2));
        Assert.Empty(memory.ScriptsToClaim);
        Assert.Equal(0, memory.ClaimScript(tier, (_, _) => throw new InvalidOperationException()));
    }

    [Fact]
    public void PoppiesNeedPaidSeedAndTimeAndSurviveSaveAndInventoryFailures()
    {
        var memory = JsonSerializer.Deserialize<ClinicMemory>("{}")!;
        var garden = memory.Poppies;
        Assert.False(garden.TryHarvest(0, Morning, () => throw new InvalidOperationException()));
        Assert.False(garden.TryPlant(0, Morning, () => false));
        Assert.True(garden.TryPlant(0, Morning, () => true));
        Assert.False(garden.TryPlant(0, Morning, () => throw new InvalidOperationException()));
        Assert.True(garden.TryPlant(1, Morning + 1, () => true));

        garden = JsonSerializer.Deserialize<ClinicMemory>(JsonSerializer.Serialize(memory))!.Poppies;
        int ready = Morning + PoppyGarden.GrowMinutes;
        Assert.False(garden.TryHarvest(0, ready - 1, () => throw new InvalidOperationException()));
        Assert.False(garden.TryHarvest(0, ready, () => false));
        Assert.True(garden.TryHarvest(0, ready, () => true));
        Assert.False(garden.TryHarvest(0, ready, () => throw new InvalidOperationException()));
        Assert.False(garden.TryHarvest(1, ready, () => throw new InvalidOperationException()));
        Assert.True(garden.TryPlant(0, ready, () => true));
    }

    [Fact]
    public void SeedVarietiesAndAvailableCutsSurviveReload()
    {
        var memory = JsonSerializer.Deserialize<ClinicMemory>("{\"Poppies\":{\"ReadyAt\":{\"0\":1200}}}")!;
        memory.CutRecipeDepths[OpioidTier.Codeine] = 3;
        Assert.True(memory.Poppies.TryPlant(1, Morning, PoppySeed.Earlybird, () => true));
        Assert.True(memory.Poppies.TryPlant(2, Morning, PoppySeed.Longbloom, () => true));

        var restored = JsonSerializer.Deserialize<ClinicMemory>(JsonSerializer.Serialize(memory))!;
        var garden = restored.Poppies;
        Assert.Equal(3, restored.CutRecipeDepths[OpioidTier.Codeine]);
        Assert.Equal(PoppySeed.Common, garden.SeedAt(0));
        Assert.Equal(PoppySeed.Earlybird, garden.SeedAt(1));
        Assert.Equal(Morning + 8 * 60, garden.ReadyAt[1]);
        Assert.Equal(PoppySeed.Longbloom, garden.SeedAt(2));
        Assert.Equal(Morning + 18 * 60, garden.ReadyAt[2]);
        Assert.Equal(4, PoppyGarden.SeedInfo(garden.SeedAt(2)).Yield);
        Assert.False(garden.TryHarvest(2, garden.ReadyAt[2], () => false));
        Assert.Equal(PoppySeed.Longbloom, garden.SeedAt(2));
        Assert.True(garden.TryHarvest(2, garden.ReadyAt[2], () => true));
        Assert.False(garden.PlantedSeeds.ContainsKey(2));
    }

    [Fact]
    public void PercsAndMorphineKeepTheirSharedCapAndIndependentCooldowns()
    {
        var memory = new ClinicMemory { VanceTrust = 60, DealerTrust = 65, ScamCount = 4 };
        Record(memory, Morning, OpioidTier.Codeine);
        Assert.Equal(0, memory.CooldownRemaining(OpioidTier.Codeine, Morning));
        Assert.Equal(0, memory.DailyScripts(Morning));
        Assert.Null(memory.ClinicBlock(OpioidTier.Codeine, Morning + 60, 35, true));
        Assert.Null(memory.ClinicBlock(OpioidTier.Percs, Morning + 60, 35, true));
        Record(memory, Morning + 60, OpioidTier.Percs);
        Assert.Equal(18 * 60, memory.CooldownRemaining(OpioidTier.Percs, Morning + 60));
        Assert.Null(memory.ClinicBlock(OpioidTier.Morphine, Morning + 120, 35, true));
        Record(memory, Morning + 120, OpioidTier.Morphine);
        Assert.Equal(24 * 60, memory.CooldownRemaining(OpioidTier.Morphine, Morning + 120));
        Assert.Equal(2, memory.DailyScripts(Morning + 120));
        Assert.Equal("Today's shared prescriptions are used up.", memory.ClinicBlock(OpioidTier.Percs, Morning + 121, 35, true, "guest"));
        Assert.Null(memory.ClinicBlock(OpioidTier.Codeine, Morning + 121, 35, true));
        Assert.Equal(0, memory.DailyScripts(Morning + ClinicMemory.MinutesPerDay));
        Assert.Null(memory.ClinicBlock(OpioidTier.Codeine, Morning + ClinicMemory.MinutesPerDay, 35, true));
        Assert.NotNull(memory.ClinicBlock(OpioidTier.Codeine, Morning + ClinicMemory.MinutesPerDay, 35, false));
    }

    [Fact]
    public void OnlyTheMostRecentThreeVisitsCanAddRepeatedStorySuspicion()
    {
        var memory = new ClinicMemory();
        Record(memory, Morning, story: "first", outcome: ClinicOutcome.WalkedOut);
        Record(memory, Morning + 1, story: "second", outcome: ClinicOutcome.WalkedOut);
        Record(memory, Morning + 2, story: "third", outcome: ClinicOutcome.WalkedOut);
        Record(memory, Morning + 3, story: "fourth", outcome: ClinicOutcome.WalkedOut);
        Assert.Equal(new[] { "second", "third", "fourth" }, memory.Visits.Select(visit => visit.Story));
        Assert.Equal(5, memory.BeginVisit(OpioidTier.Codeine, Morning + 7 * 60, "first", "outfit"));
        Assert.Equal(30, memory.BeginVisit(OpioidTier.Codeine, Morning + 7 * 60, "second", "outfit"));
        Assert.Equal(5, memory.BeginVisit(OpioidTier.Codeine, Morning + 1 + ClinicMemory.RepeatWindow, "second", "outfit"));
    }

    [Fact]
    public void ReturningSoonRaisesSuspicionAndChangingAnOutfitClearsItsFlag()
    {
        var memory = new ClinicMemory();
        Record(memory, Morning, outcome: ClinicOutcome.Busted);
        Assert.Equal(50, memory.BeginVisit(OpioidTier.Codeine, Morning + 60, "other", "outfit"));
        Assert.Equal(20, memory.BeginVisit(OpioidTier.Codeine, Morning + 60, "other", "new outfit"));
        Assert.Null(memory.FlaggedOutfit);
        Assert.Equal(20, memory.BeginVisit(OpioidTier.Codeine, Morning + 60, "other", "outfit"));
    }

    [Fact]
    public void ForgeryHasABanAndAuditPenaltyWithoutIncreasingDailyScripts()
    {
        var memory = new ClinicMemory();
        Record(memory, Morning, outcome: ClinicOutcome.ForgeryCaught);
        Assert.Equal(Morning + 48 * 60, memory.BanUntil);
        Assert.Equal(35, memory.AuditHeat);
        Assert.Equal(0, memory.DailyScripts(Morning));
        Assert.Equal(0, memory.VanceTrust);
        Assert.NotNull(memory.ClinicBlock(OpioidTier.Codeine, memory.BanUntil - 1, 35, true));
        Assert.Null(memory.ClinicBlock(OpioidTier.Codeine, memory.BanUntil, 35, true));
    }

    [Fact]
    public void AuditDecaysOncePerDayAndHighAuditAddsSuspicion()
    {
        var memory = new ClinicMemory { AuditHeat = 76 };
        Assert.Equal(25, memory.BeginVisit(OpioidTier.Codeine, Morning, "story", "outfit"));
        memory.Refresh(Morning + ClinicMemory.MinutesPerDay);
        Assert.Equal(61, memory.AuditHeat);
        memory.Refresh(Morning + ClinicMemory.MinutesPerDay + 60);
        Assert.Equal(61, memory.AuditHeat);
        memory.Refresh(Morning + 2 * ClinicMemory.MinutesPerDay);
        Assert.Equal(46, memory.AuditHeat);
        Assert.Equal(5, memory.BeginVisit(OpioidTier.Codeine, Morning + 2 * ClinicMemory.MinutesPerDay, "story", "outfit"));
    }

    [Fact]
    public void OutcomesTrackTrustCorruptibilityAndPrestige()
    {
        var memory = new ClinicMemory { SecondOpinion = true, VanceTrust = 38 };
        Record(memory, Morning);
        Record(memory, Morning + 60, OpioidTier.Percs, outcome: ClinicOutcome.Bumped);
        memory.RefreshProgression(25, 50);
        Assert.Equal(56, memory.VanceTrust);
        Assert.Equal(5, memory.Corruptibility);
        Assert.Equal(2, memory.ScamCount);
        Assert.Equal(15, memory.AuditHeat);
        Assert.Equal(25, memory.Prestige);
        Assert.Contains(OpioidTier.Heroin, memory.UnlockedTiers);
        Assert.DoesNotContain(OpioidTier.Fentanyl, memory.UnlockedTiers);
        memory.RefreshProgression(25, 0);
        Assert.Equal(50, memory.DealerTrust);
    }

    [Fact]
    public void GameClockContinuesThroughMidnightUntilTheNextSleep()
    {
        int late = ClinicMemory.ToGameMinute(0, 2359);
        int midnight = ClinicMemory.ToGameMinute(0, 0);
        int sleep = ClinicMemory.ToGameMinute(0, 400);
        int wake = ClinicMemory.ToGameMinute(1, 700);
        Assert.Equal(1, midnight - late);
        Assert.Equal(4 * 60, sleep - midnight);
        Assert.Equal(3 * 60, wake - sleep);
    }

    [Fact]
    public void ClinicProgressionAndAnOutstandingPickupRoundTrip()
    {
        var memory = new ClinicMemory
        {
            SecondOpinion = true,
            VanceTrust = 70,
            DropReady = 960,
            DropId = "native-stash",
            PendingDrop = OpioidTier.Heroin,
            PendingUnits = 2,
            NextOrder = 2400
        };
        memory.ScaredBuyers["buyer"] = 3000;
        Record(memory, Morning, outcome: ClinicOutcome.ForgeryCaught);
        memory.RefreshProgression(25, 55);

        ClinicMemory decoded = JsonSerializer.Deserialize<ClinicMemory>(JsonSerializer.Serialize(memory))!;
        Assert.True(decoded.SecondOpinion);
        Assert.Equal(70, decoded.VanceTrust);
        Assert.Contains(OpioidTier.Heroin, decoded.UnlockedTiers);
        Assert.Equal(25, decoded.Prestige);
        Assert.Equal("outfit", decoded.FlaggedOutfit);
        Assert.Equal(memory.BanUntil, decoded.BanUntil);
        Assert.Equal(ClinicOutcome.ForgeryCaught, Assert.Single(decoded.Visits).Outcome);
        Assert.Equal(3000, decoded.ScaredBuyers["buyer"]);
        Assert.Equal("native-stash", decoded.DropId);
        Assert.Equal(OpioidTier.Heroin, decoded.PendingDrop);
        Assert.Equal(2, decoded.PendingUnits);
        Assert.Equal(960, decoded.DropReady);
        Assert.Equal(2400, decoded.NextOrder);
    }

    private static void Record(ClinicMemory memory, int minute, OpioidTier tier = OpioidTier.Codeine,
        string story = "story", ClinicOutcome outcome = ClinicOutcome.Standard) =>
        memory.Record(tier, minute, story, "outfit", 0, outcome, 1);
}
