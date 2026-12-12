using System;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Minigame
{
    public static class ScriptForgeryLogic
    {
        public static double WindowWidth(int suspicion, OpioidTier tier) =>
            Math.Max(0.08, 0.28 - 0.002 * suspicion - 0.05 * ((int)tier - 1));
    }
}
