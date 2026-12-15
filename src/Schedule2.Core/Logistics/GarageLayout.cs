using System;

namespace Schedule2.Core.Logistics
{
    public static class GarageLayout
    {
        // Bay numbers are persistent native dock IDs. Keep 01-08 on the original floor.
        public const int Floors = 3;
        public const int BaysPerFloor = 8;
        public const int BayCount = Floors * BaysPerFloor;
        public static int FloorForBay(int number) =>
            number is >= 1 and <= BayCount ? (number - 1) / BaysPerFloor + 1 : 0;
        public static int FirstBay(int floor) => (floor - 1) * BaysPerFloor + 1;
        public static string BayLabel(int number) => $"B{FloorForBay(number)} · Bay {number:00}";
        public static string Landing(int stop) => stop == 0 ? "Street" : $"B{stop}";
        public static float BelowFirst(int floor) => (floor - 1) * BunkerLayout.Rise;
        public static int NearestFloor(float belowFirst) =>
            Math.Clamp(1 + (int)Math.Round(belowFirst / BunkerLayout.Rise), 1, Floors);
        public static bool SameFloor(float heightDifference) =>
            Math.Abs(heightDifference) < BunkerLayout.Rise * .5f;
        public const float BayRadius = 12.2f;
        public const float LiftWidth = 5.20f;
        public const float LiftLength = 8.60f;
        public const float CallStationX = LiftWidth / 2f + .59f;
        public const float CallStationZ = LiftLength / 2f + .08f;

        public const float BaySpacing = 360f / BaysPerFloor;
        public const float TurntableRadius = 5.85f;
        // The market passage turns along the rear wall on B3. Continue straight
        // past it before angling the garage access towards the surveyed shaft.
        public const float MarketOffset = 1.78f;
        public const float BottomTurn = 3.60f;

        public static float[] BayHeadings(float streetYaw, float passageYaw)
        {
            // Centre a gap on the corridor and keep the street-facing pair numbered 7 and 3.
            float phase = (streetYaw - passageYaw) / BaySpacing;
            float seventh = passageYaw + ((float)Math.Floor(phase) + .5f) * BaySpacing;
            var headings = new float[BaysPerFloor];
            for (int i = 0; i < BaysPerFloor; i++)
                headings[i] = Normalize(seventh + (i - 6) * BaySpacing);
            return headings;
        }

        public static float Normalize(float angle) => (angle % 360f + 360f) % 360f;

        // The rear shutter points at the selected space so the van can back in
        // on the same heading as the native parking marker. The street end is +Z.
        public static float DockYaw(float streetYaw, float bayYaw, bool noseTowardsStreet) =>
            Normalize(bayYaw - streetYaw + (noseTowardsStreet ? 180f : 0f));

        public static float ShortTurn(float from, float to) => Normalize(to - from + 180f) - 180f;

        public static float TurnSeconds(float sweep) => Math.Max(.55f, Math.Abs(sweep) / 42f);
    }
}
