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

        // The private route never consults the public door's clock. Keep the
        // return path available even if the rank is temporarily unavailable.
        public static bool CanTravel(bool owned, bool onFoot, bool returning, bool unlocked,
            bool ready, float distanceSquared, float cooldown) =>
            owned && onFoot && ready && cooldown <= 0f && distanceSquared >= 0 && distanceSquared <= 3.2f * 3.2f &&
            (returning || unlocked);

        // Walking away, respawning elsewhere or losing the bunker ends a visit.
        // Proximity alone must never give somebody arriving by street daytime access.
        public static bool ContinueVisit(bool arrivedByTunnel, bool owned, float distanceSquared) =>
            arrivedByTunnel && owned && distanceSquared >= 0 && distanceSquared <= 40f * 40f;
    }
}
