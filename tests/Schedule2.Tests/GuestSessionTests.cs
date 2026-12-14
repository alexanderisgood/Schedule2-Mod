using System;
using System.Globalization;
using Schedule2.Core.Coop;
using Xunit;

namespace Schedule2.Tests;

public class GuestSessionTests
{
    private const ulong Host = (0x01100001UL << 32) + 11;
    private const ulong Guest = Host + 1;
    private static string Address(ulong id = Guest) => id.ToString(CultureInfo.InvariantCulture);
    private readonly GuestSessions _sessions = new();

    private sealed class Peer(int number, long pointer = 0)
    {
        public int ClientId { get; } = number;
        public IntPtr Pointer { get; } = new(pointer);
        public bool Authenticated { get; set; } = true;
        public bool IsLocalClient { get; set; }
        public bool IsHost { get; set; }
        public override bool Equals(object? obj) => obj is Peer peer && peer.ClientId == ClientId;
        public override int GetHashCode() => ClientId;
    }

    [Fact]
    public void AnAcceptedGuestCanLeaveBeforePlayerSpawnAndReconnect()
    {
        var first = new Peer(1);
        Assert.True(_sessions.Remember(1, first, Address(), Host));
        first.Authenticated = false;
        Assert.Equal(Guest, _sessions.Disconnected(1, first));
        Assert.Null(_sessions.Disconnected(1, first));
        var next = new Peer(2);
        Assert.True(_sessions.Remember(2, next, Address(), Host));
        Assert.Equal(Guest, _sessions.Disconnected(2, next));
        Assert.Empty(_sessions.ServerStopped());
    }

    [Fact]
    public void FailedRetriesCannotCloseTheOriginalConnection()
    {
        var active = new Peer(1);
        Assert.True(_sessions.Remember(1, active, Address(), Host));
        for (int i = 0; i < 3; i++)
        {
            var rejected = new Peer(2) { Authenticated = false };
            Assert.False(_sessions.Remember(2, rejected, Address(), Host));
            Assert.Null(_sessions.Disconnected(2, rejected));
        }
        Assert.Equal(Guest, _sessions.Disconnected(1, active));
    }

    [Fact]
    public void AReusedClientIdDoesNotMakeAnOldStopMatch()
    {
        var first = new Peer(1);
        var replacement = new Peer(1);
        Assert.True(_sessions.Remember(1, first, Address(), Host));
        Assert.True(_sessions.Remember(1, replacement, Address(Guest + 1), Host));
        Assert.Null(_sessions.Disconnected(1, first));
        Assert.Equal(Guest + 1, _sessions.Disconnected(1, replacement));
    }

    [Fact]
    public void DifferentWrappersOfTheSameNativeConnectionMatch()
    {
        Assert.True(_sessions.Remember(1, new Peer(1, 700), Address(), Host));
        Assert.Null(_sessions.Disconnected(1, new Peer(1, 701)));
        Assert.Equal(Guest, _sessions.Disconnected(1, new Peer(1, 700)));
    }

    [Fact]
    public void SimultaneousOwnersDoNotEndEachOthersSession()
    {
        var a = new Peer(1);
        var b = new Peer(2);
        Assert.True(_sessions.Remember(1, a, Address(), Host));
        Assert.True(_sessions.Remember(2, b, Address(), Host));
        Assert.Null(_sessions.Disconnected(1, a));
        Assert.Equal(Guest, _sessions.Disconnected(2, b));
    }

    [Fact]
    public void ServerStopDrainsEachOutstandingAccountOnce()
    {
        var first = new Peer(1);
        Assert.True(_sessions.Remember(1, first, Address(), Host));
        Assert.True(_sessions.Remember(1, first, Address(), Host));
        Assert.True(_sessions.Remember(2, new Peer(2), Address(Guest + 1), Host));
        Assert.True(_sessions.Remember(3, new Peer(3), Address(Guest + 1), Host));
        Assert.Equal(new[] { Guest, Guest + 1 }, _sessions.ServerStopped().Order());
        Assert.Null(_sessions.Disconnected(1, first));
        Assert.Empty(_sessions.ServerStopped());
    }

    [Fact]
    public void HostLocalAndUnverifiedPeersAreIgnored()
    {
        Assert.False(_sessions.Remember(0, new Peer(0) { IsLocalClient = true }, Address(), Host));
        Assert.False(_sessions.Remember(0, new Peer(0) { IsHost = true }, Address(), Host));
        Assert.False(_sessions.Remember(1, new Peer(1), Address(Host), Host));
        Assert.False(_sessions.Remember(1, new Peer(1), Address(), 0));
        Assert.False(_sessions.Remember(1, new Peer(2), Address(), Host));
        Assert.False(_sessions.Remember(-1, new Peer(-1), Address(), Host));
        Assert.False(_sessions.Remember(1, new { ClientId = 1, Authenticated = true }, Address(), Host));
        Assert.Empty(_sessions.ServerStopped());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("127.0.0.1:7777")]
    [InlineData("76561197960265728")]
    [InlineData("7656119796026572x")]
    [InlineData("12345678901234567")]
    [InlineData(" 76561197960265740")]
    public void InvalidOrUnknownTransportAddressesDoNotCreateSessions(string? address)
    {
        Assert.False(_sessions.Remember(1, new Peer(1), address, Host));
        Assert.Empty(_sessions.ServerStopped());
    }
}
