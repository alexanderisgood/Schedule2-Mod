using Schedule2.Core.Clinic;
using Schedule2.Core.Minigame;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public class ScamSessionTests
{
    [Theory]
    [InlineData(OpioidTier.Codeine, 3, 10)]
    [InlineData(OpioidTier.Percs, 4, 8)]
    [InlineData(OpioidTier.Morphine, 5, 6)]
    public void EachTierHasTheExpectedQuestionCountAndTimer(OpioidTier tier, int questions, int time)
    {
        var session = Create(tier);
        Assert.Equal(ScamPhase.Intake, session.Phase);
        Assert.Equal(questions, session.QuestionCount);
        session.Tick(200);
        session.SubmitIntake();
        Assert.Equal(time, session.SecondsLeft);
        session.Tick(time);
        Assert.Equal(2, session.QuestionNumber);
        Assert.Equal(20, session.Suspicion);
    }

    [Fact]
    public void AgreeingWithAContradictionSpikesSuspicion()
    {
        var session = Create(OpioidTier.Morphine);
        session.SubmitIntake();
        AdvanceToQuestion(session, "on the intake sheet");
        session.Answer(IndexOf(session, 35));
        Assert.Equal(35, session.Suspicion);
    }

    [Theory]
    [InlineData(0, 40)]
    [InlineData(69, 40)]
    [InlineData(70, 0)]
    public void DrugSeekerBaitDependsOnCorruptibility(int corruptibility, int suspicion)
    {
        var session = Create(OpioidTier.Codeine, corruptibility: corruptibility);
        session.SubmitIntake();
        AdvanceToQuestion(session, "locked cabinet");
        session.Answer(session.Question.Answers.ToList().FindIndex(answer => answer.Label.StartsWith("Whatever")));
        Assert.Equal(suspicion, session.Suspicion);
    }

    [Fact]
    public void ReachingOneHundredSuspicionEndsTheVisitImmediately()
    {
        var session = Create(OpioidTier.Morphine, 95);
        session.SubmitIntake();
        session.Tick(30);
        Assert.Equal(ClinicOutcome.Busted, session.Outcome);
        Assert.Equal(100, session.Suspicion);
        Assert.Equal(ScamPhase.Finished, session.Phase);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 40)]
    public void ReactingToAFeintAddsFortySuspicion(bool wince, int suspicion)
    {
        var session = Create(OpioidTier.Percs);
        AnswerQuestions(session);
        if (!session.IsFeint) HitTimingWindow(session, session.Wince);
        Assert.True(session.IsFeint);
        if (wince) session.Wince();
        else session.Tick(2.3);
        Assert.Equal(suspicion, session.Suspicion);
    }

    [Fact]
    public void RealExamUsesATierSpecificWindowAndTimedMissesCostSuspicion()
    {
        Assert.Equal(.24, ReflexBluffLogic.WindowWidth(OpioidTier.Codeine));
        Assert.Equal(.16, ReflexBluffLogic.WindowWidth(OpioidTier.Percs));
        Assert.Equal(.11, ReflexBluffLogic.WindowWidth(OpioidTier.Morphine));
        var miss = Create(OpioidTier.Codeine);
        AnswerQuestions(miss);
        miss.Tick(2.3);
        Assert.Equal(20, miss.Suspicion);
        Assert.Equal(ScamPhase.ScriptPad, miss.Phase);

        var hit = Create(OpioidTier.Codeine);
        AnswerQuestions(hit);
        HitTimingWindow(hit, hit.Wince);
        Assert.Equal(0, hit.Suspicion);
    }

    [Theory]
    [InlineData(0, ClinicOutcome.Standard)]
    [InlineData(1, ClinicOutcome.Bumped)]
    [InlineData(2, ClinicOutcome.ForgeryCaught)]
    [InlineData(3, ClinicOutcome.ForgeryCaught)]
    [InlineData(4, ClinicOutcome.ForgeryCaught)]
    public void PrescriptionPadResolvesOnce(int choice, ClinicOutcome expected)
    {
        var session = Create(OpioidTier.Codeine);
        AnswerQuestions(session);
        HitTimingWindow(session, session.Wince);
        Assert.Equal(ScamPhase.ScriptPad, session.Phase);
        if (choice == 0) session.TakeStandard();
        else
        {
            session.StartForgery();
            if (choice == 1) HitTimingWindow(session, session.Stamp);
            if (choice == 2) session.Stamp();
            if (choice == 3) session.Tick(3);
            if (choice == 4) session.Leave();
        }

        Assert.Equal(expected, session.Outcome);
        session.Leave();
        session.Stamp();
        Assert.Equal(expected, session.Outcome);
    }

    [Fact]
    public void SteadyingBreathingSpendsTimeAndCanOnlyBeUsedOnce()
    {
        var session = Create(OpioidTier.Codeine, 30);
        session.SteadyBreathing();
        Assert.False(session.HasSteadiedBreathing);
        session.SubmitIntake();
        session.Tick(8);
        session.SteadyBreathing();
        Assert.Equal(2, session.SecondsLeft);
        Assert.False(session.HasSteadiedBreathing);
        session.Answer(IndexOf(session, -5));
        session.SteadyBreathing();
        Assert.Equal(10, session.Suspicion);
        Assert.Equal(7.5, session.SecondsLeft);
        session.SteadyBreathing();
        Assert.True(session.HasSteadiedBreathing);
        Assert.Equal(7.5, session.SecondsLeft);
    }

    [Fact]
    public void ForgeryWindowShrinksWithSuspicionAndTier()
    {
        Assert.Equal(.28, ScriptForgeryLogic.WindowWidth(0, OpioidTier.Codeine), 5);
        Assert.Equal(.23, ScriptForgeryLogic.WindowWidth(0, OpioidTier.Percs), 5);
        Assert.Equal(.18, ScriptForgeryLogic.WindowWidth(0, OpioidTier.Morphine), 5);
        Assert.Equal(.08, ScriptForgeryLogic.WindowWidth(100, OpioidTier.Morphine), 5);
    }

    private static ScamSession Create(OpioidTier tier, int suspicion = 0, int corruptibility = 0) =>
        new(tier, AilmentDatabase.All[0], "outfit", suspicion, corruptibility, 1, new Random(1337));

    private static void AnswerQuestions(ScamSession session)
    {
        session.SubmitIntake();
        while (session.Phase == ScamPhase.Diagnostic)
            session.Answer(IndexOf(session, -5));
    }

    private static void AdvanceToQuestion(ScamSession session, string prompt)
    {
        while (session.Phase == ScamPhase.Diagnostic && !session.Question.Prompt.Contains(prompt, StringComparison.Ordinal))
            session.Answer(IndexOf(session, -5));
        Assert.Equal(ScamPhase.Diagnostic, session.Phase);
    }

    private static int IndexOf(ScamSession session, int delta) =>
        session.Question.Answers.ToList().FindIndex(answer => answer.SuspicionDelta == delta);

    private static void HitTimingWindow(ScamSession session, Action action)
    {
        session.Tick(session.Center * 2.2);
        action();
    }
}
