using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public sealed class ProductEffectTests
{
    [Fact]
    public void AllNineProductsHaveTheirOwnActivityAndUseExistingDurations()
    {
        var all = ProductEffect.All;
        Assert.Equal(9, all.Count);
        Assert.Equal(9, all.Select(x => x.Name).Distinct().Count());
        Assert.Equal(9, all.Select(x => x.Kind).Distinct().Count());
        Assert.Equal(new[] { 43, 54, 65, 59, 39, 112, 66, 54, 61 }, all.Select(x => x.Seconds));
        foreach (var entry in all)
        {
            Assert.Same(entry, ProductEffect.Find(entry.Id.ToUpperInvariant()));
            Assert.False(string.IsNullOrWhiteSpace(entry.Hint));
            Assert.True(entry.Onset + entry.Tail < entry.Seconds);
        }
        Assert.Null(ProductEffect.Find("meth"));
        Assert.Null(ProductEffect.Find("schedule2:unpressed_unknown"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(9)]
    public void RegularCutAndRepressedDurationsAgree(int cuts)
    {
        foreach (var spec in OpioidCatalog.All)
        {
            var effect = ProductEffect.For(spec.Tier);
            Assert.Same(effect, ProductEffect.Find(OpioidCatalog.BatchId(spec.Tier, cuts)));
            var batch = BatchComposition.Single(spec.ProductId, cuts);
            var plan = EffectPlan.FromBatch(batch)!.Value;
            Assert.Same(effect, plan.Main);
            float strength = (float)OpioidEconomyRules.Purity(cuts);
            Assert.Equal(strength, plan.Strength);
            Assert.Equal(Math.Max(1, (int)MathF.Round(effect.Seconds * strength)), plan.Seconds);
            Assert.Null(plan.Accent);
        }
    }

    [Fact]
    public void ABlendHasOnePrimaryAndJustOneVisualAccent()
    {
        var blend = BatchComposition.Single(ProductEffect.Mdma)
            .Blend(BatchComposition.Single(ProductEffect.Ecstasy))
            .Blend(BatchComposition.Single(OpioidCatalog.Percs.ProductId));
        var plan = EffectPlan.FromBatch(blend)!.Value;
        Assert.Equal(EffectKind.Hearts, plan.Main.Kind);
        Assert.Equal(.25f, plan.Strength);
        Assert.Equal(EffectKind.SlowPulse, plan.Accent!.Kind);
        Assert.Equal(.5f, plan.AccentStrength);
        Assert.Equal(15, plan.Seconds);
        Assert.Equal(.25, blend.Share(ProductEffect.Mdma));
        Assert.Equal(0, blend.Cuts);
    }

    [Fact]
    public void VanillaUsesNoNewEffectUnlessTheBatchIncludesACustomProduct()
    {
        var batch = BatchComposition.Single("weed").Blend(BatchComposition.Single("meth"));
        Assert.Null(EffectPlan.FromBatch(batch));
        var blend = batch.Blend(BatchComposition.Single(ProductEffect.TwoCb));
        var plan = EffectPlan.FromBatch(blend)!.Value;
        Assert.Equal(EffectKind.Pinball, plan.Main.Kind);
        Assert.Equal(33, plan.Seconds);
        Assert.Null(plan.Accent);
    }

    [Fact]
    public void TiesAreIndependentOfSaveDictionaryOrder()
    {
        var batch = new BatchComposition { Primary = "meth" };
        batch.Substances["meth"] = .25;
        batch.Substances[ProductEffect.Mdma] = .25;
        batch.Substances[ProductEffect.Lsd] = .25;
        batch.Substances[ProductEffect.TwoCb] = .25;
        var a = EffectPlan.FromBatch(batch)!.Value;
        batch.Substances = batch.Substances.Reverse().ToDictionary(x => x.Key, x => x.Value);
        var b = EffectPlan.FromBatch(batch)!.Value;
        Assert.Same(a.Main, b.Main);
        Assert.Same(a.Accent, b.Accent);
        batch.Primary = ProductEffect.Mdma;
        var c = EffectPlan.FromBatch(batch)!.Value;
        Assert.Equal(EffectKind.Hearts, c.Main.Kind);
        Assert.Equal(EffectKind.Bloom, c.Accent!.Kind);
    }

    [Fact]
    public void OnlyTheTwoPsychedelicsDrawSurprises()
    {
        var selector = new TripSelector(new Random(200));
        var signatures = new[] { EffectKind.Warmth, EffectKind.SlowPulse, EffectKind.Relief,
            EffectKind.HeavyLids, EffectKind.FentLean };
        Assert.Equal(signatures, ProductEffect.All.Where(p => p.IsOpioid).Select(p => p.Kind));
        foreach (var product in ProductEffect.All.Where(p => p.Id != ProductEffect.Lsd && p.Id != ProductEffect.TwoCb))
        {
            var plan = new EffectPlan(product, .6f, ProductEffect.Find(ProductEffect.Lsd), .25f);
            for (int i = 0; i < 100; i++)
                Assert.Same(product.Signature, selector.Draw(plan).Activity);
        }
    }

    [Theory]
    [InlineData(ProductEffect.Lsd, EffectKind.Bloom, EffectKind.Bubbles, EffectKind.SnowGlobe, EffectKind.AlleyCats)]
    [InlineData(ProductEffect.TwoCb, EffectKind.Pinball, EffectKind.MoonBoots, EffectKind.ShadowTag, EffectKind.Bubbles)]
    public void TripKeepsProductAndStrengthAndCyclesEverySurprise(string id, EffectKind primary,
        EffectKind one, EffectKind two, EffectKind three)
    {
        var selector = new TripSelector(new Random(837));
        var other = new TripSelector(new Random(837));
        var batch = BatchComposition.Single(id).Blend(BatchComposition.Single(OpioidCatalog.Morphine.ProductId));
        var basePlan = EffectPlan.FromBatch(batch)!.Value;
        var round = new HashSet<EffectKind>();
        int originals = 0, consecutive = 0;
        EffectKind? last = null;
        for (int i = 0; i < 2000; ++i)
        {
            var pick = selector.Draw(basePlan);
            Assert.Same(basePlan.Main, pick.Main);
            Assert.Same(basePlan.Accent, pick.Accent);
            Assert.Equal(basePlan.Strength, pick.Strength);
            Assert.Equal(basePlan.AccentStrength, pick.AccentStrength);
            Assert.Equal(basePlan.Seconds, pick.Seconds);
            Assert.Equal(basePlan.Level(1.42f), pick.Level(1.42f));
            Assert.Equal(other.Draw(basePlan).Activity.Kind, pick.Activity.Kind);
            Assert.False(string.IsNullOrWhiteSpace(pick.Activity.Hint));
            Assert.False(string.IsNullOrWhiteSpace(pick.Activity.Name));
            if (pick.Activity.Kind == primary)
            {
                Assert.InRange(++consecutive, 1, 2);
                ++originals;
                continue;
            }
            consecutive = 0;
            Assert.NotEqual(last, pick.Activity.Kind);
            last = pick.Activity.Kind;
            Assert.True(round.Add(pick.Activity.Kind));
            if (round.Count == 3)
            {
                Assert.True(round.SetEquals(new[] { one, two, three }));
                round.Clear();
            }
        }
        Assert.InRange(originals, 850, 1150);
    }

    [Fact]
    public void ZeroStrengthAndOtherProductsLeaveTheTripSequenceAlone()
    {
        var a = new TripSelector(new Random(9));
        var b = new TripSelector(new Random(9));
        var product = ProductEffect.Find(ProductEffect.Lsd)!;
        for (int i = 0; i < 45; i++)
        {
            var skipped = a.Draw(new EffectPlan(product, 0));
            Assert.Equal(EffectKind.Bloom, skipped.Activity.Kind);
            a.Draw(new EffectPlan(ProductEffect.For(OpioidTier.Fentanyl)));
            Assert.Equal(a.Draw(new EffectPlan(product)).Activity.Kind, b.Draw(new EffectPlan(product)).Activity.Kind);
        }
    }

    [Theory]
    [InlineData(24)]
    [InlineData(60)]
    [InlineData(120)]
    public void FentLeanBuildsAtRestReleasesOnInputAndNeverAccumulates(int fps)
    {
        float dt = 1f / fps;
        var pose = new OpioidResponse(EffectKind.FentLean, new Random(55));
        for (int i = 0; i < 5 * fps; ++i) pose.Step(dt, false, 1);
        Assert.Equal(0, pose.Pitch);
        for (int i = 0; i < fps; ++i) pose.Step(dt, true, 1);
        Assert.Equal(0, pose.Lean);
        for (int i = 0; i < 6 * fps && pose.Lean < .66f; ++i) pose.Step(dt, true, 1);
        Assert.InRange(pose.Lean, .66f, 1);
        float before = pose.Lean;
        pose.Step(dt, false, 1);
        Assert.InRange(pose.Lean, before * .94f, before);
        for (int i = 0; i < .36f * fps; i++)
        {
            before = pose.Lean;
            pose.Step(dt, true, 1);
            Assert.InRange(pose.Lean, 0, before);
        }
        Assert.Equal(0, pose.Lean);
        Assert.Equal(0, pose.Tilt);
        int breaths = 0;
        float peak = 0;
        for (int i = 0; i < 39 * fps; i++)
        {
            pose.Step(dt, true, .5f);
            if (pose.Exhale) ++breaths;
            peak = Math.Max(peak, pose.Pitch);
            Assert.InRange(pose.Pitch, 0, 4);
            Assert.InRange(Math.Abs(pose.Tilt), 0, .375f);
        }
        Assert.InRange(peak, 3.04f, 4);
        Assert.InRange(breaths, 3, 7);
        pose.Reset();
        Assert.Equal(0, pose.Pitch);
        Assert.False(pose.Exhale);
    }

    [Fact]
    public void HeavyLidsStaySubtleAndOtherProductsCannotTriggerALean()
    {
        foreach (var kind in Enum.GetValues<EffectKind>())
        {
            var pose = new OpioidResponse(kind, new Random(495));
            float peak = 0;
            for (int i = 0; i < 100; ++i)
            {
                pose.Step(.1f, true, 1);
                peak = Math.Max(peak, pose.Pitch);
                if (kind != EffectKind.FentLean) Assert.Equal(0, pose.Lean);
            }
            if (kind == EffectKind.HeavyLids) Assert.InRange(peak, 1.2f, 1.65f);
            else if (kind != EffectKind.FentLean) Assert.Equal(0, peak);
            pose.Step(1, true, 1);
            Assert.Equal(0, pose.Pitch);
            Assert.Equal(0, pose.Tilt);
        }
    }

    [Fact]
    public void EveryEffectFadesInAndOutEvenOnVeryShortBatches()
    {
        foreach (var product in ProductEffect.All)
        foreach (float strength in new[] { 1, .5f, .125f, .001f })
        {
            var plan = new EffectPlan(product, strength);
            Assert.Equal(0, plan.Level(0));
            Assert.Equal(0, plan.WorldLevel(0));
            Assert.Equal(0, plan.Level(plan.Seconds));
            Assert.Equal(0, plan.WorldLevel(plan.Seconds));
            Assert.True(plan.WorldLevel(.5f) > 0);
            for (int step = -1; step <= 101; step++)
            {
                float age = step * plan.Seconds / 100f;
                Assert.InRange(plan.Level(age), 0, strength);
                Assert.InRange(plan.WorldLevel(age), 0, strength);
            }
        }
    }

    [Theory]
    [InlineData(15)]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void SecondPressAddsOneFrameRateIndependentLift(int fps)
    {
        var jump = new MoonJump();
        float dt = 1f/fps;
        float total = jump.Advance(dt, true, true, false);
        int launches = 0;
        for (int step = 0; step < fps; ++step)
        {
            total += jump.Advance(dt, false, step == fps / 5 || step == fps / 2, false);
            if (jump.Started) ++launches;
        }
        Assert.Equal(1, launches);
        Assert.Equal(MoonJump.Height, total, 4);
        Assert.Equal(0, jump.Advance(dt, true, false, false));
    }

    [Fact]
    public void WalkingOffALedgeOrHoldingJumpDoesNotGrantALift()
    {
        var jump = new MoonJump();
        for (int i = 0; i < 30; ++i)
            Assert.Equal(0, jump.Advance(.02f, false, i == 10, false));
        jump.Advance(.02f, true, true, false);
        for (int i = 0; i < 30; ++i)
            Assert.Equal(0, jump.Advance(.02f, false, true, false));
        jump.Advance(.02f, true, true, false);
        jump.Advance(.1f, false, false, false);
        Assert.True(jump.Advance(.02f, false, true, false) > 0);
        Assert.Equal(0, jump.Advance(.01f, false, false, true));
        Assert.Equal(0, jump.Advance(.01f, false, false, false));
    }

    [Theory]
    [InlineData(1, 6)]
    [InlineData(.5, 3)]
    [InlineData(.125, 0)]
    public void RecoveryNeedsStillnessAndHasABudgetAcrossPauses(float strength, int maximum)
    {
        var rest = new RestCharge();
        int hp = 0;
        for (int cycle = 0; cycle < 12; ++cycle)
        {
            hp += rest.Step(2.2f, true, strength, 60);
            Assert.False(rest.Ready);
            rest.Step(.1f, false, strength, 60);
            Assert.Equal(0, rest.Level);
            hp += rest.Step(3, true, strength, 60);
            Assert.True(rest.Ready);
            Assert.Equal(0, rest.Step(30, true, strength, 60));
            rest.ResetMovement();
        }
        Assert.Equal(maximum, hp);
        Assert.Equal(hp, rest.Recovered);
    }

    [Fact]
    public void TheBeatHasNoPauseSpamAndNoCatchUpBurst()
    {
        var beat = new DanceBeat();
        beat.Step(0, .01f, true, false);
        Assert.True(beat.Downbeat);
        beat.Step(.49f, .49f, true, true);
        Assert.True(beat.Hit);
        beat.Step(.54f, .05f, true, true);
        Assert.False(beat.Hit);
        Assert.True(beat.Downbeat);
        Assert.Equal(1, beat.Streak);
        beat.Step(.54f, 0, false, true);
        Assert.False(beat.Downbeat || beat.Hit);
        beat.Step(1.02f, .48f, true, true);
        Assert.Equal(2, beat.Streak);
        beat.Step(40f, 39f, false, false);
        Assert.Equal(0, beat.Streak);
        Assert.True(beat.Downbeat);
        Assert.Equal(0, beat.Groove);
        beat.Step(40.01f, .01f, false, false);
        Assert.False(beat.Downbeat);
    }

    [Fact]
    public void CuesAreDistinctBoundedAndEndAtSilence()
    {
        var fingerprints = new HashSet<string>();
        foreach (var cue in Enum.GetValues<EffectCue>())
        {
            var samples = EffectSounds.Render(cue);
            Assert.InRange(samples.Length, EffectSounds.Rate / 10, 2 * EffectSounds.Rate);
            Assert.Equal(0f, samples[0]);
            Assert.Equal(0f, samples[^1]);
            Assert.InRange(samples.Max(v => Math.Abs(v)), .84f, .88f);
            Assert.All(samples, value => Assert.True(float.IsFinite(value)));
            var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan());
            Assert.True(fingerprints.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))));
        }
    }

    [Theory]
    [InlineData(24)]
    [InlineData(60)]
    [InlineData(120)]
    public void ShadowTagRewardsDodgingDuringTheWarning(int fps)
    {
        var chase = new ShadowChase();
        float dt = 1f / fps;
        for (int round = 1; round <= 3; round++)
        {
            int warnings = 0;
            for (int step = 0; step < fps * 2; ++step)
                if (chase.Step(dt, false, false) == ChaseEvent.Warning) warnings++;
            Assert.Equal(1, warnings);
            Assert.InRange(chase.Closing, .26f, .28f);
            Assert.Equal(ChaseEvent.None, chase.Step(0, true, false));
            Assert.Equal(ChaseEvent.Dodge, chase.Step(dt, true, false));
            Assert.Equal(round, chase.Dodges);
            Assert.Equal(0, chase.Closing);
            Assert.Equal(ChaseEvent.None, chase.Step(dt, true, false));
        }
        int tagged = 0;
        for (int step = 0; step < fps * 3; ++step)
            if (chase.Step(dt, false, false) == ChaseEvent.Tagged) tagged++;
        Assert.Equal(1, tagged);
        Assert.Equal(0, chase.Dodges);
        Assert.Equal(ChaseEvent.Tagged, chase.Step(dt, true, true));
    }
}
