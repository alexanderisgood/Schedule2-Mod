using System;

namespace Schedule2.Core.Logistics
{
    public static class BunkerLayout
    {
        public const int Employees = 40;
        public const float Rise = 4.10f;
        public const float FreightX = 3.54f;
        public const float FreightZ = 13.04f;
        // Just to the right of the B1 service lift, clear of the centre lane.
        public const float ManagerX = 1.20f, ManagerZ = -7.42f;

        public static int WaitingLevel(int slot, bool manager, float? lockerHeight)
        {
            int fallback = manager ? 2 : IdlePoint(slot).Level;
            return lockerHeight.HasValue ? LockerLevel(lockerHeight.Value, fallback) : fallback;
        }

        // Use the two sides of the central hall so waiting workers never occupy a rack.
        // B1 has the service shaft at the south end. Only B2 and B3 have space beyond
        // the south doors. The centre lane, room thresholds and stair approaches stay clear.
        public static (int Level, float X, float Z, float Yaw) IdlePoint(int index)
        {
            if (index < 0 || index >= Employees) throw new ArgumentOutOfRangeException(nameof(index));
            int level = index < 10 ? 2 : index < 26 ? 1 : 0;
            int place = (index - (level == 2 ? 0 : level == 1 ? 10 : 26)) / 2;
            int side = index % 2 == 0 ? -1 : 1;
            float z = place < 5 ? -4.38f + place * 1.10f : -8.20f - (place - 5) * 1.10f;
            return (level, side * 1.45f, z, side * -90f);
        }

        // Locker models are anchored on the floor but can expose a child above it.
        public static int LockerLevel(float height, int fallback)
        {
            if (!(height >= -.20f && height < 3 * Rise - .20f)) return fallback;
            return (int)Math.Floor((height + .20f) / Rise);
        }

        // These boxes surround only the original B3 services in the authored shell.
        // Require all three vertices before removing a triangle to preserve walls and slabs.
        public static bool LegacyServiceVertex(float x, float y, float z) =>
            y is >= -.01f and <= 3.87f &&
            (x is >= -12.10f and <= -6.37f && z is >= 10.01f and <= 10.71f ||
             x is >= 7.77f and <= 10.95f && z is >= 10.44f and <= 11.39f);

        // Half-metre tile centres in the original floor coordinate system. Keep existing
        // furniture addresses, including the legacy tiles across the ends of the doors.
        public static bool CanBuild(int level, float x, float z)
        {
            float side = Math.Abs(x);
            if (level < 0 || level > 2 || side < 2.45f || side > 12.55f ||
                z < -11.05f || z > 11.05f) return false;

            if (z <= .65f)
                return side >= 3.25f || Math.Abs(z + 6.21f) >= 1.6f;

            // Across the front rooms, stop at the actual stair approach, then the
            // partition. The underside of the staircase is never a build surface.
            if (z < 2.3f) return side >= 4.35f;
            if (side >= 6.25f)
            {
                if (z < 3.1f) return false;
                // Keep a way through the first door, even when both rooms are full.
                return side >= 7.25f || z < 6.75f || z > 7.75f;
            }

            // Stair rails end at 4.05 m. Three columns fit beside them. Leave the
            // cross-passage to the rooms and the rear landing clear on both sides.
            return side >= 4.35f && side < 5.75f && z < 6.75f;
        }
    }
}
