using System;
using System.Collections.Generic;

namespace Schedule2.Core.Lab
{
    /// <summary>
    /// Host-authoritative identity record for a placed Schedule 2 lab station
    /// (Blotter Station or Pill Press), pairing its persistent station GUID with
    /// its FishNet NetworkObject.ObjectId so guests can restore the model and
    /// prompt even when early bunker GridItem initialization left GUID or
    /// ItemInstance unpopulated.
    /// </summary>
    public sealed class StationIdentityRecord
    {
        public string Station { get; set; } = "";
        public int NetId { get; set; } = -1;
        public string Equipment { get; set; } = "";

        public bool IsValid()
        {
            if (string.IsNullOrEmpty(Station) || !Guid.TryParseExact(Station, "D", out var guid) || guid == Guid.Empty)
                return false;
            if (Equipment != LabRecipe.BlotterStation && Equipment != LabRecipe.PillPress)
                return false;
            return NetId >= -1;
        }
    }

    /// <summary>
    /// Pure guest-side lookup table of host-confirmed lab station identities.
    /// Never guesses from prefab name, position, or appearance — only exact
    /// host-confirmed station GUIDs or FishNet NetworkObject IDs can match.
    /// </summary>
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

            if (_byGuid.TryGetValue(normalized.Station, out var prior) && prior.NetId >= 0 && prior.NetId != normalized.NetId)
                _byNetId.Remove(prior.NetId);

            _byGuid[normalized.Station] = normalized;
            if (normalized.NetId >= 0)
                _byNetId[normalized.NetId] = normalized;
            return true;
        }

        public bool TryMatch(string? guid, int netId, out StationIdentityRecord? matched)
        {
            if (!string.IsNullOrEmpty(guid) && _byGuid.TryGetValue(guid!, out matched))
                return true;
            if (netId >= 0 && _byNetId.TryGetValue(netId, out matched))
                return true;
            matched = null;
            return false;
        }

        public void Clear()
        {
            _byGuid.Clear();
            _byNetId.Clear();
        }

        /// <summary>
        /// Checks whether a guest object's ItemInstance ID is compatible with a
        /// host-confirmed station (either already carrying the station ID, carrying
        /// the grandfatherclock donor ID, or left null/empty when early bunker
        /// InitializeGridItem_Client failed before the floor grid was built).
        /// </summary>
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
            if (entries == null || entries.Count == 0) return chunks;
            int size = Math.Max(1, maxPerChunk);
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
            return chunks;
        }
    }
}
