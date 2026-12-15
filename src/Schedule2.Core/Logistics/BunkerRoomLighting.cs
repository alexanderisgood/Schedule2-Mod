using System.Collections.Generic;

namespace Schedule2.Core.Logistics
{
    public static class BunkerRoomLighting
    {
        public const float Height = 3.48f;
        public const float Range = 7.5f;
        public const float InnerAngle = 154f;
        public const float OuterAngle = 168f;

        // Deck-local coordinates for both the visible strips and their light sources.
        // The partition at z = 2.70 separates the large workshop from the rear room.
        public static IEnumerable<(float X, float Z, float Intensity)> Fixtures()
        {
            for (int side = -1; side <= 1; side += 2)
            {
                yield return (side * 5f, -7.75f, 5.25f);
                yield return (side * 10f, -7.75f, 5.25f);
                yield return (side * 5f, -1.10f, 5.25f);
                yield return (side * 10f, -1.10f, 5.25f);
                yield return (side * 9.45f, 5.20f, 4.8f);
                yield return (side * 9.45f, 8.90f, 4.8f);
            }
        }
    }
}
