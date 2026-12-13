using Schedule2.Core.Products;
using Xunit;

namespace Schedule2.Tests
{
    public sealed class MethProductRecoveryTests
    {
        [Theory]
        [InlineData("meth", 1, true, true)]
        [InlineData("Meth", 2, true, true)]
        [InlineData("meth", 0, true, false)]
        [InlineData("meth", 1, false, false)]
        [InlineData("liquidmeth", 2, true, false)]
        [InlineData("schedule2:batch", 5, true, false)]
        [InlineData("meth_mix", 1, true, false)]
        public void RequiresPositiveStockOfTheExactDefinition(string id, int count, bool matches, bool accepted) =>
            Assert.Equal(accepted, MethProductRecovery.IsStock(id, count, matches));

        [Fact]
        public void RegistrationOrGuestInventoryCannotUnlockTheProduct()
        {
            Assert.False(MethProductRecovery.EnsureDiscovered(true, () => false, () => false, Fail));
            Assert.False(MethProductRecovery.EnsureDiscovered(false, () => false, () => true, Fail));
        }

        [Fact]
        public void NewlyConfirmedDiscoveryIsNotRepeatedOnReopen()
        {
            int requests = 0;
            bool Confirm() => MethProductRecovery.EnsureDiscovered(true, () => requests > 0, () => true, () => requests++);
            Assert.True(Confirm());
            Assert.True(Confirm());
            Assert.Equal(1, requests);
        }

        [Fact]
        public void DelayedDiscoveryWaitsForConfirmationAndGuestsCanRestoreKnownRows()
        {
            Assert.False(MethProductRecovery.EnsureDiscovered(true, () => false, () => true, () => { }));
            Assert.True(MethProductRecovery.EnsureDiscovered(false, () => true, () => throw new Exception(), Fail));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ReopeningNeverDuplicatesRowsCreatedByTheGameOrRepair(bool nativeEvent)
        {
            var rows = new List<object>();
            if (nativeEvent) rows.Add(new object());
            object? Open() => MethProductRecovery.FindOrCreateRow(() => rows.FirstOrDefault(), () => rows.Add(new object()));
            var first = Open();
            Assert.Same(first, Open());
            Assert.Same(first, Assert.Single(rows));
        }

        [Fact]
        public void BlendsAndCutsCannotBecomeTheNativeSection()
        {
            Assert.True(MethProductRecovery.IsCustomSection("S1API_ProductKind_schedule2:batch"));
            Assert.False(MethProductRecovery.IsCustomSection("Methamphetamine"));
        }

        private static void Fail() => throw new Exception("Unexpected discovery request.");
    }
}
