using System;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Minigame
{
    public static class ReflexBluffLogic
    {
        public static int FeintCount(OpioidTier tier, Random random) => tier switch
        {
            OpioidTier.Codeine => 0,
            OpioidTier.Percs => 1,
            OpioidTier.Morphine => random.Next(1, 3),
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        public static double WindowWidth(OpioidTier tier) => tier switch
        {
            OpioidTier.Codeine => 0.24,
            OpioidTier.Percs => 0.16,
            OpioidTier.Morphine => 0.11,
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        public static bool Hit(double cursor, double center, double width) =>
            Math.Abs(cursor - center) <= width / 2;
    }
}
