using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests
{
    public sealed class GuestOfficerRecoveryTests
    {
        [Fact]
        public void RequiresConsecutiveSamplesForTheSameAvatar()
        {
            var recovery = new GuestOfficerRecovery();
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1));
            Assert.False(recovery.ShouldRefresh(1));
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(2));
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1));
            Assert.True(recovery.ShouldRefresh(2));
            Assert.False(recovery.ShouldRefresh(2));
        }

        [Fact]
        public void RetriesOnlyAfterRecoveryOrSceneChange()
        {
            var recovery = new GuestOfficerRecovery();
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1));
            recovery.BeginSample();
            Assert.True(recovery.ShouldRefresh(1));
            Assert.True(recovery.WaitingForVisible(1));
            recovery.BeginSample();
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1));
            recovery.Visible(1);
            Assert.False(recovery.WaitingForVisible(1));
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1));
            recovery.BeginSample();
            Assert.True(recovery.ShouldRefresh(1));
            recovery.Reset();
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1));
            recovery.BeginSample();
            Assert.True(recovery.ShouldRefresh(1));
        }
    }
}
