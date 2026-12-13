using System.Text.Json;
using Schedule2.Core.Clinic;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public sealed class CodeineAllowanceTests
{
    private const OpioidTier Tier = OpioidTier.Codeine;
    private const int Morning = 60;

    private static int Visit(ClinicMemory state, ClinicOutcome outcome, string? patient = null, int minute = Morning) =>
        state.Record(Tier, minute, "story", "outfit", 0, outcome, 1, patient);

    [Theory]
    [InlineData(0, 4, 25)]
    [InlineData(24, 4, 25)]
    [InlineData(25, 8, 50)]
    [InlineData(49, 8, 50)]
    [InlineData(50, 12, 75)]
    [InlineData(74, 12, 75)]
    [InlineData(75, 16, null)]
    [InlineData(100, 16, null)]
    public void TrustSetsTheDailyLimitAndBothOffers(int trust, int limit, int? next)
    {
        var state = new ClinicMemory { VanceTrust = trust };
        var today = state.CodeineToday(Morning);
        Assert.Equal(limit, today.Limit);
        Assert.Equal(limit, today.Remaining);
        Assert.Equal(next, today.NextTrust);
        Assert.Equal(limit / 2, state.Offer(Tier, Morning).StandardYield);
        Assert.Equal(limit, state.Offer(Tier, Morning).BumpedYield);
        Assert.Equal(limit, Visit(state, ClinicOutcome.Bumped));
        Assert.Equal(limit, state.ScriptsToClaim[Tier]);
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(25, 8)]
    [InlineData(50, 12)]
    [InlineData(75, 16)]
    public void TwoSignedVisitsCanFillTheAllowanceWithoutAnAlteration(int trust, int limit)
    {
        var state = new ClinicMemory { VanceTrust = trust };
        Assert.Equal(limit / 2, Visit(state, ClinicOutcome.Standard));
        Assert.Null(state.ClinicBlock(Tier, Morning, 5, true));
        var second = state.Offer(Tier, Morning);
        Assert.Equal(second.StandardYield, second.BumpedYield);
        Assert.Equal(0, Visit(state, ClinicOutcome.Bumped)); // Cannot submit the hidden option.
        Assert.Equal(limit / 2, Visit(state, ClinicOutcome.Standard));
        Assert.NotNull(state.ClinicBlock(Tier, Morning, 5, true));
        Assert.Equal(0, Visit(state, ClinicOutcome.Standard));
        Assert.Equal(2, state.ScamCount);
        Assert.Equal(trust + 20, state.VanceTrust);
        Assert.Equal(limit, state.ScriptsToClaim[Tier]);
        Assert.Equal(0, state.DailyScripts(Morning));
    }

    [Fact]
    public void CrossingAThresholdExpandsTheNextOfferWithoutChangingTheSignedScript()
    {
        var state = new ClinicMemory { VanceTrust = 20 };
        Assert.Equal(2, Visit(state, ClinicOutcome.Standard));
        Assert.Equal(30, state.VanceTrust);
        Assert.Equal(6, state.CodeineToday(Morning).Remaining);
        Assert.Equal(8, state.CodeineToday(Morning, "guest").Remaining);
        var offer = state.Offer(Tier, Morning);
        Assert.Equal(4, offer.StandardYield);
        Assert.Equal(6, offer.BumpedYield);
        Assert.Equal(6, Visit(state, ClinicOutcome.Bumped));
        Assert.Equal(38, state.VanceTrust);
        Assert.Equal(8, state.ScriptsToClaim[Tier]);
        Assert.Equal(0, state.CodeineToday(Morning).Remaining);
    }

    [Fact]
    public void PatientBalancesSurviveReconnectAndResetAtWakeWithoutErasingUncollectedScripts()
    {
        var state = new ClinicMemory { VanceTrust = 100 };
        Assert.Equal(8, Visit(state, ClinicOutcome.Standard));
        Assert.Equal(16, Visit(state, ClinicOutcome.Bumped, "guest-a"));
        Assert.Equal(8, Visit(state, ClinicOutcome.Standard, "guest-b"));
        state = JsonSerializer.Deserialize<ClinicMemory>(JsonSerializer.Serialize(state))!;
        int midnight = ClinicMemory.ToGameMinute(0, 0);
        Assert.Equal(8, state.CodeineToday(midnight).Remaining);
        Assert.NotNull(state.ClinicBlock(Tier, midnight, 5, true, "guest-a"));
        Assert.Null(state.ClinicBlock(Tier, midnight, 5, true, "guest-b"));
        Assert.Equal(0, Visit(state, ClinicOutcome.Standard, "guest-a", midnight));
        Assert.Equal(8, state.ScriptsToClaim[Tier]);
        Assert.Equal(16, state.GuestScripts["guest-a"][Tier]);
        Assert.Equal(8, state.GuestScripts["guest-b"][Tier]);

        int wake = ClinicMemory.ToGameMinute(1, 700);
        Assert.Equal(16, state.CodeineToday(wake, "guest-a").Remaining);
        Assert.Equal(8, Visit(state, ClinicOutcome.Standard, "guest-a", wake));
        Assert.Equal(16, state.CodeineToday(wake).Remaining);
        Assert.Equal(16, state.CodeineToday(wake, "guest-b").Remaining);
        Assert.Equal(8, state.CodeineToday(wake, "guest-a").Remaining);
        Assert.Equal(24, state.GuestScripts["guest-a"][Tier]);
    }

    [Fact]
    public void GuestPickupIsBoundToThePatientAndCanDeliverTheWholeNewPrescription()
    {
        var state = new ClinicMemory { VanceTrust = 100 };
        int issued = Visit(state, ClinicOutcome.Bumped, "guest-a");
        Assert.Equal(0, state.PickupQuantity(Tier, issued));
        Assert.Equal(0, state.PickupQuantity(Tier, issued, "guest-b"));
        Assert.Equal(4, state.PickupQuantity(Tier, patient: "guest-a"));
        Assert.Equal(16, state.PickupQuantity(Tier, issued, "guest-a"));
        Assert.False(state.ConfirmPickup(Tier, issued, "guest-b"));
        Assert.False(state.ConfirmPickup(Tier, issued + 1, "guest-a"));
        Assert.True(state.ConfirmPickup(Tier, issued, "guest-a"));
        Assert.False(state.ConfirmPickup(Tier, issued, "guest-a"));
        Assert.Equal(0, state.CodeineToday(Morning, "guest-a").Remaining);
        Assert.Equal(16, state.CodeineToday(Morning, "guest-b").Remaining);
    }

    [Fact]
    public void LegacyCooldownExpiresOnceAndOlderBalancesRemainCollectible()
    {
        var state = JsonSerializer.Deserialize<ClinicMemory>("""
            {"VanceTrust":75,"ScriptDay":0,"ScriptsOnDay":2,"NextScript":{"Codeine":120},
             "ScriptsToClaim":{"Codeine":2},"GuestScripts":{"guest":{"Codeine":4}}}
            """)!;
        Assert.NotNull(state.ClinicBlock(Tier, Morning, 5, true));
        Assert.Equal(0, Visit(state, ClinicOutcome.Standard, "guest"));
        Assert.Equal(2, state.ClaimScript(Tier, (_, count) => count == 2));
        Assert.Null(state.ClinicBlock(Tier, 120, 5, true, "guest"));
        Assert.Equal(8, Visit(state, ClinicOutcome.Standard, "guest", 120));
        Assert.Equal(12, state.GuestScripts["guest"][Tier]);
        Assert.Equal(0, state.CooldownRemaining(Tier, 120));
        Assert.Equal(8, state.CodeineToday(120, "guest").Remaining);
        Assert.Equal(16, state.CodeineToday(120).Remaining);
    }

    [Fact]
    public void FullInventoryDoesNotRefundTheDayOrConsumeTomorrow()
    {
        var state = new ClinicMemory { VanceTrust = 75 };
        int issued = Visit(state, ClinicOutcome.Bumped);
        Assert.Equal(0, state.ClaimScript(Tier, (_, count) => { Assert.Equal(16, count); return false; }, issued));
        Assert.Equal(0, state.CodeineToday(Morning).Remaining);
        Assert.Equal(16, state.ScriptsToClaim[Tier]);
        Assert.Equal(4, state.ClaimScript(Tier, (_, count) => count == 4));
        Assert.Equal(0, Visit(state, ClinicOutcome.Standard));
        int tomorrow = Morning + ClinicMemory.MinutesPerDay;
        int fresh = Visit(state, ClinicOutcome.Bumped, minute: tomorrow);
        Assert.Equal(16, state.ClaimScript(Tier, (_, count) => count == 16, fresh));
        Assert.Equal(12, state.ScriptsToClaim[Tier]);
        Assert.Equal(0, state.CodeineToday(tomorrow).Remaining);
    }

    [Theory]
    [InlineData(ClinicOutcome.WalkedOut)]
    [InlineData(ClinicOutcome.ForgeryCaught)]
    [InlineData(ClinicOutcome.Busted)]
    public void UnsuccessfulVisitsNeverSpendAllowance(ClinicOutcome outcome)
    {
        var state = new ClinicMemory();
        Assert.Equal(0, Visit(state, outcome, "guest"));
        Assert.Empty(state.GuestScripts);
        Assert.Equal(4, state.CodeineToday(Morning, "guest").Remaining);
        Assert.Equal(0, state.VanceTrust);
    }
}
