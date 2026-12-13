using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Xunit;

namespace Schedule2.Tests;

public sealed class HybridEffectTests
{
    [Theory]
    [InlineData(EffectKind.SweetLeaf, "weed", ProductEffect.Mdma, null)]
    [InlineData(EffectKind.DiscoBud, "weed", ProductEffect.Ecstasy, null)]
    [InlineData(EffectKind.Wonderland, "weed", ProductEffect.Lsd, null)]
    [InlineData(EffectKind.NeonHaze, "weed", ProductEffect.TwoCb, null)]
    [InlineData(EffectKind.FairyRing, "shrooms", ProductEffect.Mdma, null)]
    [InlineData(EffectKind.Kaleidoscope, ProductEffect.Lsd, ProductEffect.TwoCb, null)]
    [InlineData(EffectKind.Heartbeat, ProductEffect.Mdma, ProductEffect.Ecstasy, null)]
    [InlineData(EffectKind.Aurora, "weed", ProductEffect.TwoCb, ProductEffect.Lsd)]
    [InlineData(EffectKind.Stardust, "shrooms", ProductEffect.Mdma, ProductEffect.Lsd)]
    [InlineData(EffectKind.Pulsewave, ProductEffect.Mdma, ProductEffect.Ecstasy, ProductEffect.TwoCb)]
    public void EveryOrderGetsOneExclusiveSceneWithTheOriginalTimer(EffectKind kind, string a, string b, string? c)
    {
        var selector = new TripSelector(new Random(595));
        var combinations = c == null
            ? new[] { new[] { a, b }, new[] { b, a } }
            : new[] { new[] { a, b, c }, new[] { b, a, c }, new[] { b, c, a },
                new[] { c, b, a }, new[] { c, a, b }, new[] { a, c, b } };
        foreach (var order in combinations)
        {
            var batch = BatchComposition.Single(order[0]).Blend(BatchComposition.Single(order[1]));
            if (order.Length == 3) batch = batch.Blend(BatchComposition.Single(order[2]));
            var plan = EffectPlan.FromBatch(batch)!.Value;
            Assert.True(plan.IsHybrid);
            Assert.Equal(kind, plan.Activity.Kind);
            Assert.Equal(BlendRecipe.SpecialName(batch), plan.Activity.Name);
            Assert.False(string.IsNullOrWhiteSpace(plan.Activity.Hint));
            Assert.False(plan.Main.IsOpioid);
            Assert.Equal((float)batch.Share(plan.Main.Id), plan.Strength);
            Assert.Equal(plan.Main.Duration(plan.Strength), plan.Seconds);
            Assert.Null(plan.Accent);
            Assert.Equal(0, plan.AccentStrength);
            Assert.Equal(0, plan.WorldLevel(plan.Seconds));
            for (int i = 0; i < 16; i++)
                Assert.Same(plan.Activity, selector.Draw(plan).Activity);

            var guest = EffectUse.GuestRecipe("opaque-batch", _ => batch);
            Assert.Same(plan.Activity, EffectPlan.FromBatch(guest!)!.Value.Activity);
            Assert.False(EffectPlan.FromBatch(batch.Cut())!.Value.IsHybrid);
        }
    }

    [Fact]
    public void RemixesAndOpioidBatchesDoNotInheritTheOriginalScene()
    {
        var pair = BatchComposition.Single(ProductEffect.Mdma).Blend(BatchComposition.Single(ProductEffect.Ecstasy));
        var remix = EffectPlan.FromBatch(pair.Blend(BatchComposition.Single(ProductEffect.Ecstasy)))!.Value;
        Assert.False(remix.IsHybrid);
        Assert.Same(remix.Main.Signature, remix.Activity);
        Assert.Equal(EffectKind.DanceFloor, remix.Accent!.Kind);
        var quiet = EffectPlan.FromBatch(BatchComposition.Single(OpioidCatalog.Codeine.ProductId).Blend(pair))!.Value;
        Assert.False(quiet.IsHybrid);
        Assert.Equal(EffectKind.Warmth, quiet.Activity.Kind);
        Assert.Equal(.5f, quiet.Strength);
        Assert.Null(EffectUse.GuestRecipe("Wonderland", _ => null));
    }

    [Fact]
    public void HybridSelectionDoesNotConsumeEitherOrdinaryTripPool()
    {
        var logged = new TripSelector(new Random(31));
        var clean = new TripSelector(new Random(31));
        var batch = BatchComposition.Single(ProductEffect.Lsd).Blend(BatchComposition.Single(ProductEffect.TwoCb));
        var special = EffectPlan.FromBatch(batch)!.Value;
        foreach (string id in new[] { ProductEffect.Lsd, ProductEffect.TwoCb })
        {
            var ordinary = new EffectPlan(ProductEffect.Find(id)!);
            for (int i = 0; i < 50; i++)
            {
                logged.Draw(special);
                Assert.Equal(clean.Draw(ordinary).Activity.Kind, logged.Draw(ordinary).Activity.Kind);
            }
        }
    }

    [Fact]
    public void AlternateIsOccasionalAndFixedAcrossPausesAndSettings()
    {
        var random = new Random(748);
        int count = 0;
        for (int i = 0; i < 2000; ++i)
        {
            var show = new HybridShow(random);
            bool alternate = show.Alternate;
            if (alternate) ++count;
            Assert.True(show.Step(.05f, 2, true, false));
            Assert.False(show.Step(.1f, 2, true, false));
            float phase = show.Phase;
            Assert.False(show.Step(0, 2, true, true));
            Assert.Equal(phase, show.Phase);
            show.Suspend();
            Assert.Equal(0, show.Flourish);
            show.Step(.016f, 1, false, true);
            Assert.Equal(alternate, show.Alternate);
        }
        Assert.InRange(count, 420, 580);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(60)]
    [InlineData(120)]
    public void RunningAndJumpingAreBoundedAndReducedMotionSlowsTheScene(int fps)
    {
        var running = new HybridShow(new Random(1));
        var reduced = new HybridShow(new Random(1));
        var idle = new HybridShow(new Random(1));
        float peak = 0, lowPeak = 0;
        for (int i = 0; i < 2 * fps; ++i)
        {
            bool jump = i == 0 || i == fps / 2;
            Assert.Equal(i == 0, running.Step(1f / fps, 11, jump, false));
            Assert.Equal(i == 0, reduced.Step(1f / fps, 11, jump, true));
            idle.Step(1f / fps, 0, false, false);
            peak = Math.Max(peak, running.Flourish);
            lowPeak = Math.Max(lowPeak, reduced.Flourish);
        }
        Assert.InRange(peak, .98f, 1);
        Assert.InRange(lowPeak, .27f, .28f);
        Assert.True(reduced.Phase < idle.Phase && idle.Phase < running.Phase);
        Assert.Equal(0, running.Flourish);
        Assert.True(running.Step(1f / fps, 0, true, false));
    }
}
