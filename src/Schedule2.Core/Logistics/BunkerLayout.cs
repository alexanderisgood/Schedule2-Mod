using System;

namespace Schedule2.Core.Logistics
{
    public static class BunkerLayout
    {
        public const int Employees = 40;
        public const float Rise = 4.10f;
        public const float FreightX = 3.54f;
        public const float FreightZ = 13.04f;

        // Fourteen staff on B1, fourteen on B2 and twelve on B3. All points
        // are in the two reserved pockets on each side, outside the build grid.
        public static (int Level, float X, float Z, float Yaw) IdlePoint(int index)
        {
            if (index < 0 || index >= Employees) throw new ArgumentOutOfRangeException(nameof(index));
            int level = 2 - index / 14;
            int perSide = level == 0 ? 6 : 7;
            int side = index % 14 < perSide ? -1 : 1;
            int place = (index % 14) % perSide;
            float x = place < 4 ? 3.95f + place * 1.05f :
                level == 0 ? 8f + (place - 4) * 1.45f : 7.64f + (place - 4) * 1.03f;
            float yaw = place switch { 0 => 108, 1 => -60, 2 => 55, 3 => -111, 4 => 83, 5 => -104, _ => 140 };
            return (level, side * x, place < 4 ? -8.95f : 8.95f, side * yaw);
        }

        // Coordinates are centres of half-metre tiles relative to the existing floor origin.
        // Never withdraw a tile from the original grids, even by a doorway on an older save.
        public static bool CanBuild(int level, float x, float z)
        {
            float side = Math.Abs(x);
            if (side >= 3.25f && side <= 12f && z >= -7.1f && z <= .65f ||
                side >= 6.25f && side <= 12f && z >= 4.1f && z <= 6.6f) return true;
            if (side < 2.45f || side > 12.55f || z < -11.05f || z > 11.05f) return false;

            if (side > 12.2f && (Math.Abs(z + 7.1f) < 1.04f || Math.Abs(z - 6.9f) < 1.04f)) return false;
            if (z <= .65f)
            {
                if (side < 3.25f && Math.Abs(z + 6.21f) < 1.6f) return false;
                // Leave the two crew waiting areas accessible from the entrance.
                return !(z >= -9.6f && z <= -8.35f && side >= 3.35f && side <= 7.65f);
            }
            if (side < 6.25f) return false; // stairs and turnaround
            if (z < 2.3f) return level == 0 || z < 1.4f || side < 6.8f || side > 10.8f;
            if (z < 3.1f) return false; // rear partition
            if (side < 7.3f && z > 5.2f && z < 10.9f) return false;
            if (side >= 7.4f && side <= 10.1f && z >= 8.3f && z <= 9.6f) return false;
            // Locker bank, wash trough and plant services at the rear.
            return z <= 9.85f || level == 1 && side < 9.05f;
        }
    }
}
