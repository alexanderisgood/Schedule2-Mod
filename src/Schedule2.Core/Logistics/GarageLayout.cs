using System;

namespace Schedule2.Core.Logistics
{
    public static class GarageLayout
    {
        public const int BayCount = 8;
        public const float BayRadius = 12.2f;
        public const float LiftWidth = 5.20f;
        public const float LiftLength = 8.60f;
        public const float CallStationX = LiftWidth / 2f + .59f;
        public const float CallStationZ = LiftLength / 2f + .08f;

        public const float BaySpacing = 360f / BayCount;
        public const float TurntableRadius = 5.85f;

        public static float[] BayHeadings(float streetYaw, float passageYaw)
        {
            // Centre a gap on the corridor and keep the street-facing pair numbered 7 and 3.
            float phase = (streetYaw - passageYaw) / BaySpacing;
            float seventh = passageYaw + ((float)Math.Floor(phase) + .5f) * BaySpacing;
            var headings = new float[BayCount];
            for (int i = 0; i < BayCount; i++)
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
