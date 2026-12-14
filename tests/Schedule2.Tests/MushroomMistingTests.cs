using Schedule2.Core.Growing;
using Xunit;

namespace Schedule2.Tests
{
    public sealed class MushroomMistingTests
    {
        private static MushroomBedReading Read(float moisture = .15f, int bed = 7, int colony = 12, float capacity = 4f)
            => new(bed, colony, moisture, capacity);

        [Theory]
        [InlineData(0f)]
        [InlineData(.15f)]
        [InlineData(.30f)]
        public void RepairsOnlyAnUnchangedDryBedAtNormalBotanistLevels(float moisture)
        {
            var before = Read(moisture);
            Assert.True(before.StillDryWithoutGain(Read(moisture)));
            Assert.Equal(3.6f, before.BotanistAmount(0f), 5);
            Assert.Equal(3.8f, before.BotanistAmount(.5f), 5);
            Assert.Equal(4f, before.BotanistAmount(1f), 5);
        }

        [Fact]
        public void NativeOrPlayerGainsCancelRecoveryEvenIfDelayed()
        {
            var before = Read();
            Assert.True(before.StillDryWithoutGain(Read()));
            Assert.False(before.StillDryWithoutGain(Read(.95f)));
            Assert.False(before.StillDryWithoutGain(Read(.150001f)));
            Assert.True(before.StillDryWithoutGain(Read(.14f)));
        }

        [Fact]
        public void OnlySyncsAnObservedIncreaseOnTheSameColony()
        {
            var before = Read();
            Assert.True(before.WasWatered(Read(.95f)));
            Assert.False(before.WasWatered(Read()));
            Assert.False(before.WasWatered(Read(.14f)));
            Assert.False(before.WasWatered(Read(.95f, colony: 13)));
            Assert.False(before.WasWatered(Read(float.NaN)));
            Assert.False(before.WasWatered(default));
        }

        [Fact]
        public void NeverTransfersACompletedMistToAnotherBedOrColony()
        {
            var before = Read();
            Assert.False(before.StillDryWithoutGain(Read(bed: 9)));
            Assert.False(before.StillDryWithoutGain(Read(colony: 13)));
            Assert.False(before.StillDryWithoutGain(Read(capacity: 8f)));
            Assert.False(before.StillDryWithoutGain(default));
        }

        [Fact]
        public void MissingInvalidAndAlreadyWateredBedsAreIneligible()
        {
            Assert.False(default(MushroomBedReading).NeedsMisting);
            Assert.False(Read(.301f).NeedsMisting);
            Assert.False(Read(-.01f).NeedsMisting);
            Assert.False(Read(float.NaN).NeedsMisting);
            Assert.False(Read(capacity: 0f).NeedsMisting);
            Assert.False(Read(capacity: float.PositiveInfinity).NeedsMisting);
            Assert.False(Read(capacity: float.NaN).NeedsMisting);
        }

        [Fact]
        public void DrainDuringSprayUpdatesTheRemainingAmountAndPartialRefillCancels()
        {
            var progress = new MistingProgress(Read(), 10, 10, 1);
            Assert.True(progress.Observe(Read(.11f), 10.2f));
            Assert.Equal(.44f, progress.Reading.Amount, 5);
            Assert.False(progress.Observe(Read(.12f), 10.4f));
        }

        [Theory]
        [InlineData(1f, 10f)]
        [InlineData(2f, 5f)]
        [InlineData(.5f, 20f)]
        public void SustainedSprayWatersBeforeTheEndCallbackEvenIfThatCallbackNeverComes(float speed, float duration)
        {
            var progress = new MistingProgress(Read(), 5, 10, speed);
            for (int i = 1; i <= duration * 4; ++i)
            {
                float elapsed = i * .25f;
                float now = 5 + elapsed;
                Assert.True(progress.Observe(Read(), now));
                Assert.Equal(elapsed >= duration * 2 / 3, progress.Sustained(now));
                Assert.False(progress.Sustained(now + .25f));
            }
        }

        [Fact]
        public void StoppedOrInterruptedSpraysCannotFinishByWaiting()
        {
            var progress = new MistingProgress(Read(), 0, 10, 1);
            for (int i = 1; i <= 24; i++)
            {
                Assert.True(progress.Observe(Read(), i * .25f));
                Assert.False(progress.Sustained(i * .25f));
            }
            Assert.False(progress.Sustained(7));
            Assert.False(progress.Observe(Read(), 8));
            Assert.False(progress.Sustained(8));
        }

        [Theory]
        [InlineData(10, 1, 10)]
        [InlineData(10, 2, 5)]
        [InlineData(6, 1.5f, 4)]
        [InlineData(0, 0, 10)]
        [InlineData(float.NaN, float.PositiveInfinity, 10)]
        public void WaitsForWorkSpeedAdjustedSprayOrRecoversStuckAction(float duration, float speed, int seconds)
        {
            var progress = new MistingProgress(Read(), 0, duration, speed);
            for (int i = 1; i <= seconds * 4; ++i)
            {
                float now = i * .25f;
                Assert.True(progress.Observe(Read(), now));
                Assert.False(progress.Due(now, true));
                if (now < seconds) Assert.False(progress.Due(now, false));
            }
            Assert.True(progress.Due(seconds, false));
            Assert.True(progress.Observe(Read(), seconds + .25f));
            Assert.True(progress.Due(seconds + .25f, true));
        }

        [Fact]
        public void AGapInObservationRequiresANewFullSprayWindow()
        {
            var progress = new MistingProgress(Read(), 0, 2, 1);
            Assert.True(progress.Observe(Read(), .5f));
            Assert.False(progress.Expired(.8f));
            Assert.True(progress.Expired(2));
            Assert.False(progress.Due(2, false));
            Assert.True(progress.Expired(.4f));
            progress = new MistingProgress(Read(), 2, 2, 1);
            for (int i = 1; i <= 8; i++)
                Assert.True(progress.Observe(Read(), 2 + i * .25f));
            Assert.True(progress.Due(4, false));
        }

        [Fact]
        public void NoCreditForCancelledReassignedOrStaleJob()
        {
            var progress = new MistingProgress(Read(), 0, 10, 1);
            Assert.False(progress.Due(10f, false));
            Assert.True(progress.Observe(Read(), .5f));
            Assert.False(progress.Due(.75f, false));
            Assert.False(progress.Observe(Read(bed: 8), .75f));
            Assert.False(progress.Observe(Read(colony: 25), .75f));
            Assert.False(progress.Observe(default, .75f));
            Assert.False(progress.Observe(Read(), 11f));
            Assert.False(progress.Due(11f, false));
            Assert.False(progress.Due(11f, true));
        }
    }
}
