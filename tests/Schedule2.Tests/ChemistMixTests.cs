using Schedule2.Core.Lab;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public sealed class ChemistMixTests
{
    private static readonly string Mixer = Guid.NewGuid().ToString();
    private static readonly string Packet = BatchTransfer.DescriptorId(BatchTransfer.UnpressedPrefix, "2cb-banana");
    private static readonly string Other = BatchTransfer.DescriptorId(BatchTransfer.UnpressedPrefix, "2cb-cuke");

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(false, true, true, true)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, true, false)]
    public void OnlyTheMachineCanUseItsOwnDepositProtectedOutput(bool locked, bool depositsBlocked,
        bool machineOwned, bool allowed) =>
        Assert.Equal(allowed, ChemistMix.OutputAvailable(locked, depositsBlocked, machineOwned));

    [Fact]
    public void AFullTwentyPairRunCanStartAtTheClipboardMinimum()
    {
        var offer = ChemistMix.Offer(Mixer, "2cb-banana-20", 20, 20, Packet, 20, null, 0);
        Assert.NotNull(offer);
        Assert.True(offer.Matches(ChemistMix.Offer(Mixer, "2cb-banana-20", 20, 20, Packet, 20, null, 0)));
        Assert.False(offer.Matches(null));
    }

    [Theory]
    [InlineData(20, 19, 19, false)]
    [InlineData(20, 10, 20, false)]
    [InlineData(10, 10, 20, true)]
    [InlineData(0, 0, 0, false)]
    [InlineData(0, 1, 1, true)]
    [InlineData(-1, 1, 1, false)]
    [InlineData(float.NaN, 20, 20, false)]
    [InlineData(1, 20, 40, false)]
    public void StartThresholdCountsInputsAndSpaceCountsOutputs(float minimum, int pairs, int units, bool expected)
    {
        var offer = ChemistMix.Offer(Mixer, "inputs", minimum, pairs, Packet, units, null, 0);
        Assert.Equal(expected, offer != null);
    }

    [Fact]
    public void RequireRoomForTheEntireMatchingPacket()
    {
        ChemistMix? With(string? id, int count) => ChemistMix.Offer(Mixer, "inputs", 1, 6, Packet, 6, id, count);
        Assert.NotNull(With(Packet, 14));
        Assert.Null(With(Packet, 15));
        Assert.Null(With(Other, 1));
        Assert.Null(With(null, 1));
        Assert.Null(With(Packet, 0));
        Assert.Null(With(Packet, -1));
    }

    [Fact]
    public void ChangingEitherInputTheStationOrItsOutputCancelsTheWalk()
    {
        var start = ChemistMix.Offer(Mixer, "inputs", 1, 6, Packet, 6, null, 0)!;
        Assert.False(start.Matches(ChemistMix.Offer(Guid.NewGuid().ToString(), "inputs", 1, 6, Packet, 6, null, 0)));
        Assert.False(start.Matches(ChemistMix.Offer(Mixer, "new grade", 1, 6, Packet, 6, null, 0)));
        Assert.False(start.Matches(ChemistMix.Offer(Mixer, "inputs", 1, 6, Other, 6, null, 0)));
        Assert.False(start.Matches(ChemistMix.Offer(Mixer, "inputs", 1, 6, Packet, 12, null, 0)));
    }

    [Fact]
    public void RejectAnUnplacedMixerOrANonPacketOutput()
    {
        Assert.Null(ChemistMix.Offer(Guid.Empty.ToString(), "inputs", 1, 1, Packet, 1, null, 0));
        Assert.Null(ChemistMix.Offer(Mixer, "", 1, 1, Packet, 1, null, 0));
        Assert.Null(ChemistMix.Offer(Mixer, "inputs", 1, 1, "cocaine", 1, null, 0));
        Assert.Null(ChemistMix.Offer(Mixer, "inputs", 1, 1, BatchTransfer.PressedId(Packet)!, 1, null, 0));
    }
}
