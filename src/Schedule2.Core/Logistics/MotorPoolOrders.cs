using System;

namespace Schedule2.Core.Logistics
{
    // Indices belong to the native property, not to the visible bay numbers.
    public static class MotorPoolOrders
    {
        public static bool IsBay(int index, int first, int count) =>
            first >= 0 && count == GarageLayout.BayCount && index >= first && index - first < count;

        public static int Resolve(int requested, int first, int count, Func<int, bool> free)
        {
            if (first < 0 || count != GarageLayout.BayCount) return -1;
            // A real reservation stays where it was requested, including when it must wait.
            if (IsBay(requested, first, count)) return requested;
            for (int i = 0; i < count; i++)
            {
                int index = first + ((Math.Max(requested, 0) % count + i) % count);
                if (free(index)) return index;
            }
            return -1;
        }
    }
}
