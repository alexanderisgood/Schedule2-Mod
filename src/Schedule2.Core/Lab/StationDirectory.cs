using System;
using System.Collections.Generic;

namespace Schedule2.Core.Lab
{
    // A placed station keeps its GUID across saves. Its FishNet ID is valid
    // only for the current spawn and may later belong to unrelated furniture.
    public sealed class StationIdentityRecord
    {
        private static readonly string EmptyGuid = Guid.Empty.ToString("D");
        public string Station { get; set; } = "";
        public int NetId { get; set; } = -1;
        public string Equipment { get; set; } = "";

        public bool IsValid()
        {
            if (Station?.Length != 36 || !Guid.TryParseExact(Station, "D", out var guid) || guid == Guid.Empty)
                return false;
            if (Equipment != LabRecipe.BlotterStation && Equipment != LabRecipe.PillPress)
                return false;
            return NetId >= -1;
        }

        public bool Matches(string? guid, int netId)
        {
            if (NetId >= 0 && netId >= 0 && NetId != netId) return false;
            if (!string.IsNullOrEmpty(guid) && guid != EmptyGuid)
                return string.Equals(guid, Station, StringComparison.OrdinalIgnoreCase);
            return netId >= 0 && netId == NetId;
        }
    }

    public sealed class StationDirectory
    {
        public const string DonorClockId = "grandfatherclock";
        public const int DefaultChunkSize = 8;

        private readonly Dictionary<string, StationIdentityRecord> _byGuid = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, StationIdentityRecord> _byNetId = new();

        public int Count => _byGuid.Count;

        public IEnumerable<StationIdentityRecord> Entries => _byGuid.Values;

        public bool Record(StationIdentityRecord? entry)
        {
            if (entry == null || !entry.IsValid()) return false;
            var normalized = new StationIdentityRecord
            {
                Station = entry.Station,
                NetId = entry.NetId,
                Equipment = entry.Equipment
            };

            if (_byGuid.TryGetValue(normalized.Station, out var prior) && prior.NetId >= 0)
                _byNetId.Remove(prior.NetId);
            if (normalized.NetId >= 0 && _byNetId.TryGetValue(normalized.NetId, out var previousOwner))
                _byGuid.Remove(previousOwner.Station);

            _byGuid[normalized.Station] = normalized;
            if (normalized.NetId >= 0)
                _byNetId[normalized.NetId] = normalized;
            return true;
        }

        public bool TryMatch(string? guid, int netId, out StationIdentityRecord? matched)
        {
            if ((!string.IsNullOrEmpty(guid) && _byGuid.TryGetValue(guid!, out matched) ||
                 netId >= 0 && _byNetId.TryGetValue(netId, out matched)) && matched.Matches(guid, netId)) return true;
            matched = null;
            return false;
        }

        // Prompts can outlive a pickup. A late GUID or a replacement roster
        // must still identify the same station before a guest can use it.
        public bool Confirms(string station, string equipment, string? guid, int netId, string? itemId) =>
            TryMatch(guid, netId, out var entry) && entry != null && entry.Station == station &&
            entry.Equipment == equipment && IsCompatibleTargetItem(itemId, equipment);

        // A failed grid initialization can leave ItemInstance empty or still
        // pointing at the clock used as a donor by S1API.
        public static bool IsCompatibleTargetItem(string? itemId, string expectedEquipmentId)
        {
            if (string.IsNullOrEmpty(itemId)) return true;
            return string.Equals(itemId, DonorClockId, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(itemId, expectedEquipmentId, StringComparison.OrdinalIgnoreCase);
        }

        public static List<StationIdentityRecord[]> Chunk(
            IReadOnlyList<StationIdentityRecord> entries,
            int maxPerChunk = DefaultChunkSize)
        {
            var chunks = new List<StationIdentityRecord[]>();
            int size = Math.Min(DefaultChunkSize, Math.Max(1, maxPerChunk));
            var valid = new List<StationIdentityRecord>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null && entries[i].IsValid())
                    valid.Add(entries[i]);
            }
            for (int offset = 0; offset < valid.Count; offset += size)
            {
                int count = Math.Min(size, valid.Count - offset);
                var slice = new StationIdentityRecord[count];
                for (int j = 0; j < count; j++) slice[j] = valid[offset + j];
                chunks.Add(slice);
            }
            // An empty snapshot tells guests the last station was picked up.
            if (chunks.Count == 0) chunks.Add(Array.Empty<StationIdentityRecord>());
            return chunks;
        }
    }

    // Build a complete replacement off to the side. A late reply, a missing
    // page, or two stations claiming the same spawn cannot change the live map.
    public sealed class StationRoster
    {
        public const int MaxParts = 64;
        public const int MaxStations = MaxParts * StationDirectory.DefaultChunkSize;
        public Guid Ticket { get; } = Guid.NewGuid();
        private readonly StationDirectory _staged = new();
        private bool[]? _seen;
        private int _received;
        private bool _rejected;

        public StationDirectory? Receive(Guid ticket, int part, int parts, StationIdentityRecord[]? entries)
        {
            if (_rejected || ticket != Ticket || parts is < 1 or > MaxParts || part < 0 || part >= parts ||
                entries == null || entries.Length > StationDirectory.DefaultChunkSize ||
                entries.Length == 0 && parts != 1) return null;
            _seen ??= new bool[parts];
            if (_seen.Length != parts || _seen[part]) return null;
            _seen[part] = true;
            foreach (var entry in entries)
            {
                int before = _staged.Count;
                if (_staged.Record(entry) && _staged.Count == before + 1) continue;
                _rejected = true;
                return null;
            }
            return ++_received == parts ? _staged : null;
        }
    }
}
