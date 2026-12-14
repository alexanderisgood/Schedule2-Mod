using System;
using System.Collections.Generic;
using System.Globalization;
using Schedule2.Core.Performance;

namespace Schedule2.Core.Coop
{
    // FishySteamworks removes the transport address before raising Stopped.
    // Remember it while the authenticated connection still owns the address.
    public sealed class GuestSessions
    {
        private readonly Dictionary<int, (object Owner, ulong Account)> _guests = new();

        public static bool SameConnection(object first, object second) =>
            ReferenceEquals(first, second) ||
            NativeMetadata.Read(first, "Pointer") is IntPtr pointer && pointer != IntPtr.Zero &&
            NativeMetadata.Read(second, "Pointer") is IntPtr other && pointer == other;

        public static bool IsRemote(object connection) =>
            NativeMetadata.Read(connection, "Authenticated") is true &&
            NativeMetadata.Read(connection, "IsLocalClient") is false &&
            NativeMetadata.Read(connection, "IsHost") is not true;

        // The Steam P2P transport returns decimal desktop user IDs. Ignore
        // non-Steam addresses, lobby IDs, anonymous IDs and the local account.
        private static bool Individual(ulong id) => (id >> 32) == 0x01100001 && (uint)id != 0;

        public bool Remember(int peer, object connection, string? address, ulong local)
        {
            if (peer < 0 || NativeMetadata.Read(connection, "ClientId") is not int id || id != peer ||
                !IsRemote(connection) || !Individual(local) || address?.Length != 17 ||
                !ulong.TryParse(address, NumberStyles.None, CultureInfo.InvariantCulture, out ulong guest) ||
                !Individual(guest) || guest == local) return false;

            _guests[peer] = (connection, guest);
            return true;
        }

        public ulong? Disconnected(int peer, object connection)
        {
            // FishNet reuses peer numbers and compares connections by number.
            // A late callback must never end the replacement's session.
            if (!_guests.TryGetValue(peer, out var entry) || !SameConnection(entry.Owner, connection))
                return null;
            _guests.Remove(peer);
            foreach (var other in _guests.Values)
                if (other.Account == entry.Account) return null;
            return entry.Account;
        }

        public IEnumerable<ulong> ServerStopped()
        {
            var accounts = new HashSet<ulong>();
            foreach (var guest in _guests.Values) accounts.Add(guest.Account);
            _guests.Clear();
            return accounts;
        }
    }
}
