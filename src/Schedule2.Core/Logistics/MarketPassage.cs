using System;

namespace Schedule2.Core.Logistics
{
    public static class MarketPassage
    {
        public const float HalfWidth = 1.23f;
        public const float Height = 2.64f;
        public const float Length = 14f;
        public const float ReturnDepth = Length - 1.65f;

        public static bool Contains(float x, float y, float depth) =>
            Math.Abs(x) <= HalfWidth + .18f && y >= -.25f && y <= Height + .12f &&
            depth >= -.22f && depth <= Length + .12f;

        // The warehouse closes in the morning. The return hatch always works
        // for the owners, including a player still at the shops after closing.
        public static bool IsOpen(int hhmm) =>
            hhmm >= 0 && hhmm < 2400 && hhmm % 100 < 60 && (hhmm >= 1800 || hhmm < 600);

        public static bool CanTravel(bool owned, bool onFoot, bool returning, bool unlocked,
            int hhmm, bool ready, float distanceSquared, float cooldown) =>
            owned && onFoot && ready && cooldown <= 0f && distanceSquared <= 3.2f * 3.2f &&
            (returning || unlocked && IsOpen(hhmm));
    }
}
