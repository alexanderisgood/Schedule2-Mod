using System;
using System.Collections.Generic;
using Schedule2.Core.Performance;

namespace Schedule2.Core.Inventory
{
    public static class QuickMoveTargets
    {
        // The same native slot can be wrapped as a HotbarSlot in PlayerInventory
        // and as an ItemSlot in the menu. Different wrappers can have the same pointer.
        private static bool Same(object a, object b) =>
            ReferenceEquals(a, b) || a.Equals(b) ||
            NativeMetadata.Read(a, "Pointer") is IntPtr address && address != IntPtr.Zero &&
            NativeMetadata.Read(b, "Pointer") is IntPtr other && other == address;

        private static bool Includes(IReadOnlyList<object> list, object slot)
        {
            for (int i = 0; i < list.Count; i++)
                if (Same(list[i], slot)) return true;
            return false;
        }

        // Only return a copy when the destination is the player's inventory and
        // needs changing. The game still handles all stack limits and transfers.
        public static List<object>? Expand(IReadOnlyList<object> targets, IReadOnlyList<object> bar,
            IReadOnlyList<object> pack)
        {
            bool player = false;
            for (int i = 0; i < bar.Count && !player; i++) player = Includes(targets, bar[i]);
            if (!player) return null;
            List<object>? copy = null;
            foreach (var slot in pack)
            {
                if (Includes(copy ?? targets, slot)) continue;
                (copy ??= new List<object>(targets)).Add(slot);
            }
            return copy;
        }
    }
}
