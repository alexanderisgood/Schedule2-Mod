using System;

namespace Schedule2.Core.Bellhaven
{
    public static partial class BellhavenPlan
    {
        // Metres in world space. The town stays at its original save coordinates.
        public const float RoadStart = 146.5f, StartZ = -105, Portal = 160, Ridge = 282;
        public const float BridgeStart = 286, QuayX = X - 108, QuayZ = Z - 32;
        public const float RoadHalfWidth = 4.25f, Headroom = 4.2f;

        // Match the last Manor slab. Drop the kerbs to a flush crossing at
        // Netter’s Quay, with the same profile on the visual and physics mesh.
        public const float LaneEdge = 3f, RoadTile = 5f;
        public static float Kerb(float x) =>
            Math.Min(.07f + .02f * Math.Clamp((x - RoadStart) * 2, 0, 1),
                .09f * Math.Clamp((QuayX - x) / 4, 0, 1));
        public static float AsphaltV(float distance) => -distance / RoadTile;

        public static float RoadZ(float x)
        {
            float t = Math.Clamp((x - 200) / 65, 0, 1);
            return StartZ + (QuayZ - StartZ) * t * t * (3 - 2 * t);
        }

        // Linear grade with parabolic vertical curves. Pass below the existing
        // rock and perimeter footings, then come back to quay level before the sea.
        public static float RoadHeight(float x)
        {
            static float Ramp(float distance, float length, float ease)
            {
                float t = Math.Clamp(distance, 0, length);
                float remaining = length - t;
                float area = length - ease;
                if (t < ease) return t * t / (2 * ease * area);
                if (remaining < ease) return 1 - remaining * remaining / (2 * ease * area);
                return (t - ease * .5f) / area;
            }
            const float bottom = -3.6f, surface = 4.01f;
            return x < 191
                ? surface + (bottom - surface) * Ramp(x - RoadStart, 166 - RoadStart, 3)
                : bottom + (Y - bottom) * Ramp(x - 191, 54, 7);
        }

        public static bool OnRoad(float x, float z) =>
            x >= RoadStart && x <= QuayX && Math.Abs(z - RoadZ(x)) <= RoadHalfWidth;
    }
}
