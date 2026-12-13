using System.Reflection;
using System.Text.Json;
using Schedule2.Core.Effects;
using Schedule2.Core.Lab;
using Xunit;

namespace Schedule2.Tests;

public sealed class LabOrderTests
{
    private static string Key() => Guid.NewGuid().ToString();
    private static LabOrder Order(string input = ProductEffect.Mdma) => new()
    {
        Id = Key(), Chemist = "sam", Site = "bungalow", Station = Key(), Input = input,
        Equipment = input == LabRecipe.Cartridge ? LabRecipe.BlotterStation : LabRecipe.PillPress,
        Source = Key(), Destination = Key()
    };

    private static T SaveLoad<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(2, 1, true)]
    [InlineData(0, 4, false)]
    [InlineData(3, 1, false)]
    [InlineData(4, 0, false)]
    [InlineData(-1, 0, false)]
    public void SharesStationSlotsWithNativeJobs(int native, int existing, bool allowed)
    {
        var jobs = Enumerable.Range(0, existing).Select(_ => Order()).ToList();
        var other = Order();
        other.Chemist = "jesse";
        jobs.Add(other);
        Assert.Equal(allowed, Order(LabRecipe.Cartridge).CanAssign(jobs, native, 4));
    }

    [Fact]
    public void EachStationHasOneOperatorButRacksCanBeShared()
    {
        var first = Order();
        var next = Order();
        next.Chemist = "jesse";
        next.Source = next.Destination = first.Source;
        Assert.True(next.CanAssign([first], 0, 4));
        next.Station = first.Station;
        Assert.False(next.CanAssign([first], 0, 4));
        next.Station = Key();
        next.Id = first.Id;
        Assert.False(next.CanAssign([first], 0, 4));
    }

    [Fact]
    public void IgnoreBrokenBindings()
    {
        var o = Order();
        o.Equipment = LabRecipe.BlotterStation;
        Assert.False(o.Valid);
        o.Input = LabRecipe.Cartridge;
        Assert.True(o.Valid);
        o.Source = o.Station;
        Assert.False(o.Valid);
        o.Source = Guid.Empty.ToString();
        Assert.False(o.Valid);
        o.Source = Key();
        o.Site = "";
        Assert.False(o.Valid);
    }

    [Theory]
    [InlineData(ProductEffect.Mdma, 4, 60)]
    [InlineData(LabRecipe.PulseBase, 2, 60)]
    [InlineData(LabRecipe.Cartridge, 3, 120)]
    [InlineData("blend", 4, 60)]
    [InlineData("packet", 17, 60)]
    public void RepeatedBatchesResumeAfterSaving(string input, int quantity, int duration)
    {
        var order = Order(input);
        var station = new Dictionary<string, LabBatch>();
        int supplies = input == "packet" ? 34 : 2, onShelf = 0;
        for (int start = 30; start < 430; start += 200)
        {
            Assert.Equal(LabStep.Load, order.Next(null, start, false));
            var batch = input switch
            {
                "packet" => LabBatch.Repress(input, 17, start),
                "blend" => LabBatch.PressBlend(input, "paid descriptor", start),
                // A walk to a machine must not count as processing time.
                _ => LabRecipe.ForInput(order.Equipment, input)!.Start(start - 10)
            };
            Assert.True(order.Load(station, batch, start, () => supplies, n => supplies -= n));
            Assert.False(order.Load(station, batch, start, () => supplies, _ => Assert.Fail()));
            order = SaveLoad(order);
            station = SaveLoad(station);
            var paid = station[order.Station];
            if (input == "blend") Assert.Equal("paid descriptor", paid.PressedDescriptor);
            Assert.Equal(LabStep.Running, order.Next(paid, start + duration - 1, false));
            Assert.Equal(0, order.Store(station, paid, start + duration - 1, 50, () => onShelf, _ => Assert.Fail()));
            Assert.Equal(LabStep.Store, order.Next(paid, start + duration, false));
            Assert.Equal(0, order.Store(station, paid, start + duration, 0, () => onShelf, _ => Assert.Fail()));
            Assert.Equal(quantity, order.Store(station, paid, start + duration, 50, () => onShelf, n => onShelf += n));
            Assert.Empty(station);
            Assert.Equal(0, order.Store(station, paid, start + duration, 50, () => onShelf, _ => Assert.Fail()));
        }
        Assert.Equal(0, supplies);
        Assert.Equal(2 * quantity, onShelf);
    }

    [Fact]
    public void NoPaymentForWrongRecipeOrShortOrRefusedStack()
    {
        var job = Order();
        var batches = new Dictionary<string, LabBatch>();
        Assert.False(job.Load(batches, LabRecipe.TwoCb.Start(10), 10, () => 3, _ => Assert.Fail()));
        Assert.False(job.Load(batches, LabRecipe.Ecstasy.Start(10), 10, () => 0, _ => Assert.Fail()));
        Assert.False(job.Load(batches, LabRecipe.Ecstasy.Start(10), 10, () => 4, _ => { }));
        Assert.Empty(batches);
        job.Input = "blend";
        Assert.False(job.Load(batches, LabBatch.Repress("different", 4, 0), 10, () => 4, _ => Assert.Fail()));
        Assert.False(job.Load(batches, LabBatch.Repress("blend", 7, 0), 10, () => 6, _ => Assert.Fail()));
    }

    [Fact]
    public void ReservationsAndHandLoadedBatchesWin()
    {
        var order = Order();
        var manual = LabRecipe.Ecstasy.Start(0);
        var batches = new Dictionary<string, LabBatch> { [order.Station] = manual };
        Assert.Equal(LabStep.Busy, order.Next(null, 80, true));
        Assert.Equal(LabStep.Busy, order.Next(manual, 80, true));
        Assert.Equal(LabStep.Manual, order.Next(manual, 80, false));
        Assert.False(order.Load(batches, LabRecipe.Ecstasy.Start(0), 0, () => 4, _ => Assert.Fail()));
        Assert.Equal(0, order.Store(batches, manual, 80, 20, () => 0, _ => Assert.Fail()));
        manual.OperatorOrder = Key();
        Assert.Equal(LabStep.Manual, order.Next(manual, 80, false));
        Assert.Equal(0, order.Store(batches, manual, 80, 20, () => 0, _ => Assert.Fail()));
        Assert.Same(manual, batches[order.Station]);
    }

    [Fact]
    public void NoReplayIfPlayerCollectedOrReplacedTheBatch()
    {
        var o = Order();
        var batches = new Dictionary<string, LabBatch>();
        int stock = 4;
        var paid = LabRecipe.Ecstasy.Start(0);
        Assert.True(o.Load(batches, paid, 0, () => stock, n => stock -= n));
        Assert.Equal(LabStep.Busy, o.Next(paid, 90, true));
        batches.Remove(o.Station);
        Assert.Equal(0, o.Store(batches, paid, 90, 30, () => 0, _ => Assert.Fail()));
        batches[o.Station] = LabRecipe.Ecstasy.Start(50);
        Assert.Equal(0, o.Store(batches, paid, 120, 30, () => 0, _ => Assert.Fail()));
    }

    [Fact]
    public void NativeCallbackFailuresCannotReissuePaidUnits()
    {
        var o = Order();
        var station = new Dictionary<string, LabBatch>();
        int stock = 6, shelf = 11;
        var paid = LabRecipe.Ecstasy.Start(0);
        Assert.True(o.Load(station, paid, 0, () => stock, n =>
        {
            stock -= n;
            throw new TargetInvocationException(new Exception());
        }));
        Assert.Equal(5, stock);
        Assert.Equal(0, o.Store(station, paid, 80, 5, () => shelf, _ => { }));
        Assert.Equal(1, o.Store(station, paid, 80, 5, () => shelf, _ =>
        {
            ++shelf;
            throw new TargetInvocationException(new Exception());
        }));
        Assert.Equal(3, paid.OutputCount());
        station = SaveLoad(station);
        paid = station[o.Station];
        Assert.Equal(2, o.Store(station, paid, 90, 2, () => shelf, n => shelf += n));
        Assert.Equal(1, o.Store(station, paid, 90, 10, () => shelf, n => shelf += n));
        Assert.Equal(15, shelf);
        Assert.Empty(station);
    }
}
