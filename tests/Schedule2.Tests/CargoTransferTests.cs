using System.Reflection;
using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public class CargoTransferTests
{
    [Theory]
    [InlineData(3, 3, 3)]
    [InlineData(1, 3, 1)]
    [InlineData(3, 1, 1)]
    [InlineData(3, 0, 0)]
    [InlineData(0, 3, 0)]
    public void RecordsOnlyMatchedQuantities(int capacity, int removable, int expected)
    {
        int van = 8, dealer = 4;
        int? moved = CargoTransfer.Move(3, () => van, () => dealer, () => dealer += capacity,
            accepted => van -= Math.Min(removable, accepted), extra => dealer -= extra);
        Assert.Equal(expected, moved);
        Assert.Equal(8 - expected, van);
        Assert.Equal(4 + expected, dealer);
    }

    [Fact]
    public void AThrowingInventoryEventCannotRepeatAPartialHandoff()
    {
        // Three ordered from eight in the trunk, with only one removable per tick.
        // Each slot update invokes a listener after the mutation, even on a refund.
        int van = 8, dealer = 0, remaining = 3;
        for (int tick = 0; tick < 3; tick++)
        {
            int? moved = CargoTransfer.Move(remaining, () => van, () => dealer,
                () => { dealer += remaining; throw Callback(); },
                _ => { van--; throw Callback(); },
                extra => { dealer -= extra; throw Callback(); });
            Assert.Equal(1, moved);
            remaining -= moved.GetValueOrDefault();
            Assert.Equal(8, van + dealer);
        }
        Assert.Equal((5, 3, 0), (van, dealer, remaining));

        static TargetInvocationException Callback() => new(new InvalidOperationException());
    }

    [Fact]
    public void MissingStackNeverCreditsTheDealer()
    {
        int dealer = 0;
        int? moved = CargoTransfer.Move(2, () => 1, () => dealer, () => dealer += 2,
            _ => Assert.Fail("Tried to remove missing cargo."), extra => dealer -= extra);
        Assert.Equal(0, moved);
        Assert.Equal(0, dealer);
    }

    [Fact]
    public void FailedRollbackStopsAutomaticRetries()
    {
        int van = 5, dealer = 2;
        int? moved = CargoTransfer.Move(3, () => van, () => dealer, () => dealer += 3,
            _ => van--, _ => { });
        Assert.Null(moved);
    }

    [Fact]
    public void UnexpectedChangeDuringCreditCannotDebitAnotherStack()
    {
        int van = 5, dealer = 2;
        int? moved = CargoTransfer.Move(2, () => van, () => dealer,
            () => { dealer += 2; van = 1; },
            _ => Assert.Fail("The source changed before the debit."), extra => dealer -= extra);
        Assert.Null(moved);
    }
}
