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
            Assert.True(before.StillDryAndUnchanged(Read(moisture)));
            Assert.Equal(3.6f, before.BotanistAmount(0f), 5);
            Assert.Equal(3.8f, before.BotanistAmount(.5f), 5);
            Assert.Equal(4f, before.BotanistAmount(1f), 5);
        }

        [Fact]
        public void NativeOrPlayerChangesCancelRecoveryEvenIfDelayed()
        {
            var before = Read();
            Assert.True(before.StillDryAndUnchanged(Read()));
            Assert.False(before.StillDryAndUnchanged(Read(.95f)));
            Assert.False(before.StillDryAndUnchanged(Read(.150001f)));
            Assert.False(before.StillDryAndUnchanged(Read(.14f)));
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
            Assert.False(before.StillDryAndUnchanged(Read(bed: 9)));
            Assert.False(before.StillDryAndUnchanged(Read(colony: 13)));
            Assert.False(before.StillDryAndUnchanged(Read(capacity: 8f)));
            Assert.False(before.StillDryAndUnchanged(default));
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
    }
}
