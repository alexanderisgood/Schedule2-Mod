using System;

namespace Schedule2.Core.Lab
{
    // Time belongs to one operation, even when the input was already mixed.
    // Save the last remaining time as well as the deadline so a change in the
    // game clock cannot add time to a batch that has already started.
    public static class MixerClock
    {
        public static int Duration(int pairs, int minutesPerPair) =>
            Math.Clamp(pairs, 1, PowderBrick.StackLimit) * Math.Clamp(minutesPerPair, 1, 5);

        public static int Remaining(int now, int deadline, int maxMinutes, int? previous)
        {
            int limit = Math.Clamp(previous ?? maxMinutes, 0, maxMinutes);
            return (int)Math.Clamp((long)deadline - now, 0L, limit);
        }

        public static int Deadline(int now, int remaining) =>
            (int)Math.Min(int.MaxValue, (long)now + remaining);
    }
}
