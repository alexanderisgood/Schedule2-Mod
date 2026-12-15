using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public sealed class BayReservationTests
{
    [Theory]
    [InlineData(false, false, null, false)]
    [InlineData(true, false, null, true)]
    [InlineData(false, true, null, true)]
    [InlineData(true, false, 64f, false)]
    [InlineData(true, true, 64f, true)]
    [InlineData(false, true, 64f, true)]
    [InlineData(false, false, 20.25f, true)]
    [InlineData(true, false, 20.25f, true)]
    [InlineData(true, false, float.NaN, true)]
    [InlineData(true, false, float.PositiveInfinity, true)]
    public void OnlyConfirmedDepartureCanClearTheDetector(bool inUse, bool assignedOrParked,
        float? distanceSquared, bool expected) =>
        Assert.Equal(expected, BayReservation.Occupied(inUse, assignedOrParked, distanceSquared));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PickupReservationEndsWhenDriverCollectsTheLoad(bool dealer)
    {
        Assert.True(BayReservation.ForDriver("A", "A", "B", false, dealer));
        Assert.False(BayReservation.ForDriver("A", "A", "B", true, dealer));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyAPropertyDestinationReservesADock(bool pickedUp)
    {
        Assert.True(BayReservation.ForDriver("B", "A", "B", pickedUp, false));
        Assert.False(BayReservation.ForDriver("B", "A", "B", pickedUp, true));
        Assert.False(BayReservation.ForDriver("C", "A", "B", pickedUp, false));
    }
}
