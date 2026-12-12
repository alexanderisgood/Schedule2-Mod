using Schedule2.Core.Clinic;
using Schedule2.Core.Minigame;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public sealed class CoopVisitTests
{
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
