using Schedule2.Core.Clinic;
using Schedule2.Core.Minigame;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public sealed class CoopVisitTests
{
    [Fact]
    public void MaraShowsTheMissingStepAndRemembersAnEarnedUnlockAfterReload()
    {
        var state = new ClinicMemory();
        var first = OpioidCatalog.Heroin;
        int rank = first.RequiredRankIndex;
        Assert.Equal("Complete Second Opinion", state.MissingSeedRequirement(rank));
        state.SecondOpinion = true;
        Assert.Equal("Reach " + first.RankName, state.MissingSeedRequirement(rank - 1));
        Assert.Equal("Vance trust 0/55%", state.MissingSeedRequirement(rank));
        state.VanceTrust = first.RequiredVanceTrust;
        Assert.Equal("Dealer trust 0/50%", state.MissingSeedRequirement(rank));
        state.RefreshProgression(rank, first.RequiredDealerTrust);
        var json = System.Text.Json.JsonSerializer.Serialize(state);
        var loaded = System.Text.Json.JsonSerializer.Deserialize<ClinicMemory>(json)!;
        Assert.True(loaded.SeedsAvailable(0));
        Assert.Null(loaded.MissingSeedRequirement(0));
        loaded.UnlockedTiers.Clear();
        loaded.UnlockedTiers.Add(OpioidTier.Fentanyl);
        Assert.True(loaded.SeedsAvailable(0));
    }

    [Fact]
    public void ExistingClinicWithZeroDealerTrustUnlocksMaraOnRosterRefresh()
    {
        const string oldSave = """{"SecondOpinion":true,"VanceTrust":55,"DealerTrust":0,"UnlockedTiers":null}""";
        var state = System.Text.Json.JsonSerializer.Deserialize<ClinicMemory>(oldSave)!;
        int rank = OpioidCatalog.Heroin.RequiredRankIndex;
        Assert.False(state.SeedsAvailable(rank));
        state.RefreshProgression(rank, ClinicMemory.ScoreDealers(new[] { 1f, .40f }));
        Assert.Equal(49, state.DealerTrust);
        Assert.False(state.SeedsAvailable(rank));
        state.RefreshProgression(rank, ClinicMemory.ScoreDealers(new[] { 1f, .45f }));
        Assert.Equal(50, state.DealerTrust);
        Assert.True(state.SeedsAvailable(rank));
        Assert.Contains(OpioidTier.Heroin, state.UnlockedTiers);
        state.RefreshProgression(0, ClinicMemory.ScoreDealers(Array.Empty<float>()));
        Assert.Equal(50, state.DealerTrust);
        Assert.True(state.SeedsAvailable(0));
        Assert.Equal(100, ClinicMemory.ScoreDealers(new[] { 1f, 1f, 1f, 1f }));
        Assert.Equal(54, ClinicMemory.ScoreDealers(new[] { 1f, float.NaN, -1f }));
    }

    [Fact]
    public void DealerNetworkCannotReplaceVanceQuestTrustOrRank()
    {
        var state = new ClinicMemory { VanceTrust = 54 };
        int rank = OpioidCatalog.Heroin.RequiredRankIndex;
        state.RefreshProgression(rank, 100);
        Assert.False(state.SeedsAvailable(rank));
        state.SecondOpinion = true;
        state.RefreshProgression(rank, 100);
        Assert.False(state.SeedsAvailable(rank));
        state.VanceTrust++;
        state.RefreshProgression(rank - 1, 100);
        Assert.False(state.SeedsAvailable(rank - 1));
        state.RefreshProgression(rank, 100);
        Assert.True(state.SeedsAvailable(rank));
    }

    private static ScamSession NewVisit(OpioidTier tier, int seed = 1) =>
        new(tier, AilmentDatabase.All[0], "", 12, 0, 1, new Random(seed));

    [Theory]
    [InlineData(OpioidTier.Codeine)]
    [InlineData(OpioidTier.Percs)]
    [InlineData(OpioidTier.Morphine)]
    public void HostResolvesGuestActionsExactlyOnce(OpioidTier tier)
    {
        for (int seed = 0; seed < 32; seed++)
        {
            var client = NewVisit(tier, seed);
            var host = NewVisit(tier, seed);
            var inputs = new List<VisitInput>();
            client.Input += inputs.Add;
            client.SubmitIntake();
            client.SteadyBreathing();
            while (client.Phase == ScamPhase.Diagnostic)
            {
                client.Tick(0.2);
                var answers = client.Question.Answers;
                client.Answer(Enumerable.Range(0, answers.Count).MinBy(i => answers[i].SuspicionDelta));
            }
            while (client.Phase == ScamPhase.Exam)
            {
                if (client.IsFeint) client.Tick(2.4);
                else { client.Tick(client.Center * 2.2); client.Wince(); }
            }
            if (seed % 2 == 0) client.TakeStandard();
            else { client.StartForgery(); client.Tick(client.Center * 2.2); client.Stamp(); }
            Assert.Equal(seed % 2 == 0 ? ClinicOutcome.Standard : ClinicOutcome.Bumped, client.Outcome);
            Assert.True(host.Replay(inputs));
            Assert.Equal(client.Outcome, host.Outcome);
            Assert.Equal(client.Suspicion, host.Suspicion);
            Assert.False(host.Replay(inputs));
        }
    }

    [Fact]
    public void WalkoutsAndExpiredQuestionsReplayButInvalidClaimsFail()
    {
        var inputs = new List<VisitInput>();
        var client = NewVisit(OpioidTier.Codeine);
        client.Input += inputs.Add;
        client.SubmitIntake();
        client.Tick(10.1);
        client.Leave();
        var host = NewVisit(OpioidTier.Codeine);
        Assert.True(host.Replay(inputs));
        Assert.Equal(ClinicOutcome.WalkedOut, host.Outcome);
        foreach (var move in new[] {
            new VisitInput { Move = VisitMove.Accept },
            new VisitInput { Move = VisitMove.Leave, Elapsed = double.NaN },
            new VisitInput { Move = VisitMove.Timeout, Elapsed = 0.2 },
            new VisitInput { Move = VisitMove.Answer, Choice = -1 }
        })
            Assert.False(NewVisit(OpioidTier.Codeine).Replay(new[] { inputs[0], move }));
        inputs.Add(new VisitInput { Move = VisitMove.Accept });
        Assert.False(NewVisit(OpioidTier.Codeine).Replay(inputs));
    }

    [Fact]
    public void SeedStockFollowsFirstRecipeOnExistingSaves()
    {
        var recipe = OpioidCatalog.Heroin;
        var state = new ClinicMemory {
            VanceTrust = recipe.RequiredVanceTrust,
            DealerTrust = recipe.RequiredDealerTrust,
            ScamCount = recipe.RequiredCompletedScams
        };
        Assert.False(state.SeedsAvailable(recipe.RequiredRankIndex));
        state.SecondOpinion = true;
        Assert.False(state.SeedsAvailable(recipe.RequiredRankIndex - 1));
        Assert.True(state.SeedsAvailable(recipe.RequiredRankIndex));
        state.DealerTrust--;
        Assert.False(state.SeedsAvailable(recipe.RequiredRankIndex));
    }
}
