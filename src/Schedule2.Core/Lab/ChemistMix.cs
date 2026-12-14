using System;
using Schedule2.Core.Market;

namespace Schedule2.Core.Lab
{
    // A walk never owns stock. Rebuild the offer at the machine and only
    // start if the station, input stacks and preview still match.
    public sealed class ChemistMix
    {
        public string Station { get; }
        private readonly string _inputs, _packet;
        private readonly int _quantity;

        private ChemistMix(string station, string inputs, string packet, int quantity)
        {
            Station = station;
            _inputs = inputs;
            _packet = packet;
            _quantity = quantity;
        }

        // A machine may prevent manual deposits into its own output. A full
        // slot lock still reserves it, even for the machine that owns it.
        public static bool OutputAvailable(bool locked, bool depositsBlocked, bool machineOwned) =>
            !locked && (!depositsBlocked || machineOwned);

        public static ChemistMix? Offer(string station, string inputs, float threshold, int pairs,
            string packet, int quantity, string? stored, int count)
        {
            // The clipboard threshold counts matched inputs, even for a cut
            // that yields two units per pair. Never merge two different packets.
            if (!Guid.TryParse(station, out var id) || id == Guid.Empty || string.IsNullOrEmpty(inputs) ||
                !(threshold >= 0 && pairs >= threshold) || pairs < 1 || pairs > quantity ||
                BatchTransfer.PressedId(packet) == null || quantity > PowderBrick.StackLimit ||
                count < 0 || count > PowderBrick.StackLimit - quantity ||
                (count == 0 ? stored != null : stored != packet)) return null;
            return new ChemistMix(station, inputs, packet, quantity);
        }

        public bool Matches(ChemistMix? current) => current != null && current.Station == Station &&
            current._inputs == _inputs && current._packet == _packet && current._quantity == _quantity;
    }
}
