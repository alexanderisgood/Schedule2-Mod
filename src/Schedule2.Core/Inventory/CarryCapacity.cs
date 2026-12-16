using System;
using Schedule2.Core.Performance;

namespace Schedule2.Core.Inventory
{
    public static class CarryCapacity
    {
        public const string BackpackId = "schedule2_backpack";
        public const int ExtraSlots = 8;
        public const float SpeedFactor = .85f;

        public static float Movement(float normal, bool worn) => worn ? normal * SpeedFactor : normal;

        public static bool IsCash(string? id) => string.Equals(id, "cash", StringComparison.OrdinalIgnoreCase);

        // IL2CPP can expose CashInstance through an ItemInstance wrapper. Cash
        // has a balance separate from Quantity, which GetCopy does not carry.
        // Leave unknown items to the game's own drag and transfer logic too.
        public static bool CanPack(object? item) => item != null && item.GetType().Name != "CashInstance" &&
            NativeMetadata.Read(item, "ID") is string { Length: > 0 } id && !IsCash(id);
    }

    // Capture the original capacity once per inventory. Reloads may replace the
    // native list, but must never turn an already expanded row into a new baseline.
    public sealed class DealerCapacity
    {
        public int Target { get; }

        public DealerCapacity(int configured, int dataCount, int actual)
        {
            int original = configured > 0 ? configured : dataCount > 0 ? dataCount : actual;
            Target = original > 0 && original <= int.MaxValue / 2 ? original * 2 : 0;
        }

        public void Fill(Func<int> count, Action bind)
        {
            int current = count();
            while (current >= 0 && current < Target)
            {
                bind();
                int next = count();
                if (next != current + 1)
                    throw new InvalidOperationException("Native slot registration did not append one slot.");
                current = next;
            }
        }
    }
}
