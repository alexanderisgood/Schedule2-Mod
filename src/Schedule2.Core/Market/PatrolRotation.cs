using System;
using System.Collections.Generic;

namespace Schedule2.Core.Market
{
    public static class PatrolRotation
    {
        // Fixed roster order on every peer. Skip uniformed officers who are
        // off shift and rotate the first pick by two after each night's sleep.
        public static int[] OnFoot(int day, IReadOnlyList<bool> available)
        {
            var slots = new List<int>(2);
            if (day < 0 || available.Count == 0) return slots.ToArray();
            int start = (int)((long)day * 2 % available.Count);
            int wanted = 1 + day % 2;
            for (int n = 0; n < available.Count && slots.Count < wanted; n++)
            {
                int index = (start + n) % available.Count;
                if (available[index]) slots.Add(index);
            }
            return slots.ToArray();
        }

        public static bool Due(int day, string id, IReadOnlyDictionary<string, int> days) =>
            day >= 0 && (!days.TryGetValue(id, out int lastDay) || lastDay < day);
    }
}
