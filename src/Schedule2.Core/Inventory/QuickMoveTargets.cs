using System;
using System.Collections.Generic;
using Schedule2.Core.Performance;

namespace Schedule2.Core.Inventory
{
    public static class QuickMoveTargets
    {
        // The same native slot can be wrapped as a HotbarSlot in PlayerInventory
        // and as an ItemSlot in the menu. Different wrappers can have the same pointer.
        public static bool Same(object a, object b) =>
            ReferenceEquals(a, b) || a.Equals(b) ||
            NativeMetadata.Read(a, "Pointer") is IntPtr address && address != IntPtr.Zero &&
            NativeMetadata.Read(b, "Pointer") is IntPtr other && other == address;

        private static bool Includes(IReadOnlyList<object> list, object slot)
        {
            for (int i = 0; i < list.Count; i++)
                if (Same(list[i], slot)) return true;
            return false;
        }

        // The backpack is a separate row. GetQuickMoveSlots can return an
        // empty list for it even while the storage menu has slots bound.
        public static IReadOnlyList<object>? StorageRoute(object source, IReadOnlyList<object> storage,
            IReadOnlyList<object> bar, IReadOnlyList<object> pack, bool worn)
        {
            if (storage.Count == 0 || pack.Count == 0 || Includes(bar, source)) return null;
            foreach (var slot in storage)
                if (Includes(pack, slot) || Includes(bar, slot)) return null;
            if (Includes(pack, source)) return storage;
            if (!worn || !Includes(storage, source)) return null;
            // Put the load in the pack first. Keep the hotbar as overflow.
            var destinations = new List<object>(pack.Count + bar.Count);
            destinations.AddRange(pack);
            destinations.AddRange(bar);
            return destinations;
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
