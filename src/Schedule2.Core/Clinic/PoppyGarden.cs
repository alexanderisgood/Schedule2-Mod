using System;
using System.Collections.Generic;

namespace Schedule2.Core.Clinic
{
    public enum PoppySeed
    {
        Common,
        Earlybird,
        Longbloom
    }

    public sealed class PoppyGarden
    {
        public const int PlanterCount = 3;
        public const int SeedPrice = 20;
        public const int GrowMinutes = 12 * 60;
        public const int HarvestSize = 2;

        public Dictionary<int, int> ReadyAt { get; set; } = new Dictionary<int, int>();
        public Dictionary<int, PoppySeed> PlantedSeeds { get; set; } = new Dictionary<int, PoppySeed>();
        public static IReadOnlyList<PoppySeed> SeedVarieties { get; } =
            Array.AsReadOnly(new[] { PoppySeed.Common, PoppySeed.Earlybird, PoppySeed.Longbloom });

        public static (string Id, string Name, int Price, int Minutes, int Yield) SeedInfo(PoppySeed seed) => seed switch
        {
            PoppySeed.Earlybird => ("schedule2:poppy_earlybird_seed", "Earlybird Poppy Seeds", 32, 8 * 60, 2),
            PoppySeed.Longbloom => ("schedule2:poppy_longbloom_seed", "Longbloom Poppy Seeds", 45, 18 * 60, 4),
            _ => ("schedule2:poppy_seed", "Poppy Seeds", SeedPrice, GrowMinutes, HarvestSize)
        };

        public PoppySeed SeedAt(int planter) =>
            PlantedSeeds.TryGetValue(planter, out PoppySeed seed) ? seed : PoppySeed.Common;

        public bool TryPlant(int planter, int minute, Func<bool> takeSeed) =>
            TryPlant(planter, minute, PoppySeed.Common, takeSeed);

        public bool TryPlant(int planter, int minute, PoppySeed seed, Func<bool> takeSeed)
        {
            if (planter < 0 || planter >= PlanterCount || ReadyAt.ContainsKey(planter) ||
                !Enum.IsDefined(typeof(PoppySeed), seed) || !takeSeed()) return false;
            ReadyAt.Add(planter, minute + SeedInfo(seed).Minutes);
            PlantedSeeds[planter] = seed;
            return true;
        }

        public bool TryHarvest(int planter, int minute, Func<bool> giveFlowers)
        {
            if (!ReadyAt.TryGetValue(planter, out int ready) || minute < ready || !giveFlowers()) return false;
            ReadyAt.Remove(planter);
            PlantedSeeds.Remove(planter);
            return true;
        }
    }
}
