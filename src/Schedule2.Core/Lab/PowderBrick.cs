using System;
using Schedule2.Core.Market;

namespace Schedule2.Core.Lab
{
    // A brick is one package of the same batch the Pill Press would produce.
    // Never round up a short stack or combine different recipes.
    public sealed class PowderBrick
    {
        public const int StackLimit = 20;
        public string Packet { get; }
        public string Product { get; }
        public int Capacity { get; }
        public int FirstLeft { get; }
        public int SecondLeft { get; }
        public int First { get; }
        public int Second { get; }
        public string Fingerprint => BatchTransfer.DescriptorId("",
            FormattableString.Invariant($"{Packet}:{First}:{Second}:{Capacity}"));

        // The product of a press goes into its dedicated tray. Its manual
        // deposit filter is independent of occupancy and reservations.
        public static bool CanUseTray(bool occupied, bool reserved, bool depositBlocked, bool pressOwned) =>
            !occupied && !reserved && (!depositBlocked || pressOwned);

        private PowderBrick(string packet, string product, int first, int second, int capacity)
        {
            Packet = packet;
            Product = product;
            Capacity = capacity;
            FirstLeft = Math.Max(0, first - capacity);
            SecondLeft = second - Math.Max(0, capacity - first);
            First = first;
            Second = second;
        }

        public static PowderBrick? Plan(string? firstId, int first, string? secondId, int second, int capacity)
        {
            if (first is < 0 or > StackLimit || second is < 0 or > StackLimit ||
                capacity < 1 || first + second < capacity ||
                (first == 0) != (firstId == null) || (second == 0) != (secondId == null) ||
                firstId != null && secondId != null && firstId != secondId) return null;
            string? id = firstId ?? secondId;
            return id != null && BatchTransfer.PressedId(id) is { } product
                ? new PowderBrick(id, product, first, second, capacity) : null;
        }
    }
}
