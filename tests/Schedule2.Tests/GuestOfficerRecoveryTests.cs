using Schedule2.Core.Market;
using Xunit;
using static Schedule2.Core.Market.GuestOfficerState;

namespace Schedule2.Tests
{
    public sealed class GuestOfficerRecoveryTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void EnabledAttachmentCannotMaskMissingBody(bool attachmentFirst)
        {
            var skins = new GuestOfficerSkins();
            if (attachmentFirst) skins.Observe("Hat", enabled: true, drawable: true);
            skins.Observe("Body_LOD0", enabled: false, drawable: true);
            if (!attachmentFirst) skins.Observe("Hat", enabled: true, drawable: true);
            Assert.Equal(DisabledBody, skins.State(avatarActive: true));

            skins.Observe("Body_LOD1", enabled: true, drawable: true);
            Assert.Equal(Healthy, skins.State(avatarActive: true));
            Assert.Equal(InactiveAvatar, skins.State(avatarActive: false));
        }

        [Fact]
        public void MissingOrExcludedSkinsNeverJustifyReactivation()
        {
            var skins = new GuestOfficerSkins();
            Assert.Equal(Unknown, skins.State(avatarActive: false));
            skins.Observe("Hat", enabled: true, drawable: true);
            Assert.Equal(Unknown, skins.State(avatarActive: false));
            skins.Observe("Body_LOD0", enabled: false, drawable: false);
            skins.Observe("Body_LOD1", enabled: false, drawable: true);
            Assert.Equal(Unknown, skins.State(avatarActive: true));
            Assert.Equal(Unknown, skins.State(avatarActive: false));
        }

        [Fact]
        public void UnrecognizedRigRequiresAllAttachedSkinsToBeDisabled()
        {
            var skins = new GuestOfficerSkins();
            skins.Observe("SkinA", enabled: false, drawable: true);
            Assert.Equal(DisabledBody, skins.State(avatarActive: true));
            skins.Observe("SkinB", enabled: true, drawable: true);
            Assert.Equal(Healthy, skins.State(avatarActive: true));
        }

        [Theory]
        [InlineData(DisabledBody)]
        [InlineData(InactiveAvatar)]
        public void RequiresConsecutiveSamplesForTheSameAvatar(GuestOfficerState fault)
        {
            var recovery = new GuestOfficerRecovery();
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1, fault));
            Assert.False(recovery.ShouldRefresh(1, fault));
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(2, fault));
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1, fault));
            Assert.True(recovery.ShouldRefresh(2, fault));
            Assert.False(recovery.ShouldRefresh(2, fault));
        }

        [Fact]
        public void TransitionOrObstructionBreaksConsecutiveFaults()
        {
            var recovery = new GuestOfficerRecovery();
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1, DisabledBody));
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1, InactiveAvatar));
            recovery.BeginSample(); // No inspection while occluded.
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1, InactiveAvatar));
            recovery.BeginSample();
            Assert.True(recovery.ShouldRefresh(1, InactiveAvatar));
        }

        [Fact]
        public void RetriesOnlyAfterRecoveryOrSceneChange()
        {
            var recovery = new GuestOfficerRecovery();
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1, InactiveAvatar));
            recovery.BeginSample();
            Assert.True(recovery.ShouldRefresh(1, InactiveAvatar));
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1, Unknown));
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1, DisabledBody));
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1, DisabledBody));
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1, Healthy));
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1, DisabledBody));
            recovery.BeginSample();
            Assert.True(recovery.ShouldRefresh(1, DisabledBody));
            recovery.Reset();
            recovery.BeginSample();
            Assert.False(recovery.ShouldRefresh(1, DisabledBody));
            recovery.BeginSample();
            Assert.True(recovery.ShouldRefresh(1, DisabledBody));
        }
    }
}
