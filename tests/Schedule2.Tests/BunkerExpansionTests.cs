using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public sealed class BunkerExpansionTests
{
    [Fact]
    public void EveryManagerWithoutALockerMeetsAtTheB1LiftRegardlessOfHireOrder()
    {
        for (int slot = 0; slot < BunkerLayout.Employees; slot++)
        {
            Assert.Equal(2, BunkerLayout.WaitingLevel(slot, true, null));
            Assert.Equal(BunkerLayout.IdlePoint(slot).Level, BunkerLayout.WaitingLevel(slot, false, null));
        }
        Assert.False(BunkerLayout.CanBuild(2, BunkerLayout.ManagerX, BunkerLayout.ManagerZ));
        Assert.InRange(BunkerLayout.ManagerZ, -7.8f, -7f);
        Assert.InRange(BunkerLayout.ManagerX, .9f, 1.6f);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ManagersAndOtherEmployeesFollowTheirAssignedLocker(int level)
    {
        for (int slot = 0; slot < BunkerLayout.Employees; slot++)
        {
            float y = level * BunkerLayout.Rise + .35f;
            Assert.Equal(level, BunkerLayout.WaitingLevel(slot, true, y));
            Assert.Equal(level, BunkerLayout.WaitingLevel(slot, false, y));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void OldGridsKeepEveryFurniturePositionIncludingDoorEnds(int level)
    {
        for (int x = -35; x <= 35; x++)
        for (int z = -35; z <= 35; z++)
        {
            float side = Math.Abs(x / 2f);
            float depth = z / 2f;
            if (side is >= 3.25f and <= 12f && depth is >= -7.1f and <= .65f ||
                side is >= 6.25f and <= 12f && depth is >= 4.1f and <= 6.6f)
                Assert.True(BunkerLayout.CanBuild(level, x / 2f, depth));
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void WorkbenchesFitAgainstFrontAndSideWallsButNotInsideTheLobby(int side)
    {
        for (int level = 0; level < 3; level++)
        {
            for (int i = 0; i < 4; i++)
            for (int j = 0; j < 2; j++)
            {
                Assert.True(BunkerLayout.CanBuild(level, side * (4f + i * .5f), -11f + j * .5f));
                Assert.True(BunkerLayout.CanBuild(level, side * (12.5f - j * .5f), -4f + i * .5f));
                Assert.True(BunkerLayout.CanBuild(level, side * (12.5f - j * .5f), 4f + i * .5f));
            }
            Assert.False(BunkerLayout.CanBuild(level, side * 13f, -3f));
            Assert.False(BunkerLayout.CanBuild(level, side * 10f, -11.5f));
            Assert.False(BunkerLayout.CanBuild(level, side * 2.5f, -6f));
            Assert.False(BunkerLayout.CanBuild(level, side * 5f, 7f));
            Assert.False(BunkerLayout.CanBuild(level, side * 8f, 2.5f));
            Assert.False(BunkerLayout.CanBuild(level, side * 8f, 3f));
            Assert.True(BunkerLayout.CanBuild(level, side * 11f, 11f));
            Assert.True(BunkerLayout.CanBuild(level, side * 8f, 9f));
            Assert.True(BunkerLayout.CanBuild(level, side * 4f, -9f));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void ExplicitDeliveryBayKeepsNativeIndexEvenIfOccupied(int first)
    {
        for (int i = first; i < first + GarageLayout.BayCount; i++)
            Assert.Equal(i, MotorPoolOrders.Resolve(i, first, GarageLayout.BayCount, _ => false));
    }

    [Fact]
    public void OldBarnOrderGoesToFirstFreeGarageBayAndNeverToTheTemplate()
    {
        var occupied = new HashSet<int> { 2, 3, 5, 6, 7, 8 };
        int first = MotorPoolOrders.Resolve(0, 2, 24, slot => !occupied.Contains(slot));
        Assert.Equal(4, first);
        occupied.Add(first);
        int second = MotorPoolOrders.Resolve(1, 2, 24, slot => !occupied.Contains(slot));
        Assert.Equal(9, second);
        occupied.Add(second);
        for (int bay = 10; bay <= 25; bay++)
        {
            Assert.Equal(bay, MotorPoolOrders.Resolve(0, 2, 24, slot => !occupied.Contains(slot)));
            occupied.Add(bay);
        }
        Assert.Equal(-1, MotorPoolOrders.Resolve(0, 2, 24, slot => !occupied.Contains(slot)));
    }

    [Theory]
    [InlineData(-1, 24)]
    [InlineData(2, 8)]
    [InlineData(2, 23)]
    [InlineData(2, 0)]
    [InlineData(2, 6)]
    public void NoPaymentWhenGarageFailedToRegister(int first, int total) =>
        Assert.Equal(-1, MotorPoolOrders.Resolve(0, first, total, _ => true));
}
