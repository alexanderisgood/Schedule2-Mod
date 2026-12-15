using System;

namespace Schedule2.Core.Coop
{
    // A queued request can outlive the FishNet connection that sent it. Retain
    // the actual connection until dispatch, even before a Player has spawned.
    public readonly struct CoopMessage
    {
        private readonly object _connection;
        public int? Peer { get; }
        public string Text { get; }

        public CoopMessage(int? peer, object connection, string text)
        {
            Peer = peer;
            _connection = connection;
            Text = text;
        }

        public bool IsCurrent(bool host, Func<int?, object?> resolve) =>
            host == Peer.HasValue && resolve(Peer) is { } live &&
            GuestSessions.SameConnection(_connection, live);
    }
}
