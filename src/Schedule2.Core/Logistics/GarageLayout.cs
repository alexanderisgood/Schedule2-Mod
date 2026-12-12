using System;
using System.Linq;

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

        // At the back, 15 degrees keeps the 3.8 m space clear of both jambs.
        // At the front, the painted edges need 22.5 degrees between bay centres.
        private const float DoorClearance = 15f;
        private const float BaySeparation = 22.5f;
        // Allow a small parking offset in a lift-facing bay shifted past a jamb.
        public const float DirectApproachAngle = DoorClearance + 1.5f;

        public static float[] BayHeadings(float streetYaw, float passageYaw)
        {
            // Preserve dock numbers, including the two facing the lift.
            var headings = new[] { 22.5f, 67.5f, streetYaw + 180f, 157.5f, 202.5f, 247.5f, streetYaw, 337.5f };
            float Offset(int i) => (headings[i] - passageYaw + 540f) % 360f - 180f;

            // Work outwards from each jamb. Only move a space when the passage
            // or a neighbouring space would otherwise overlap it.
            float left = DoorClearance, right = DoorClearance;
            foreach (int i in Enumerable.Range(0, BayCount).OrderBy(i => Math.Abs(Offset(i))))
            {
                float angle = Offset(i);
                float distance = Math.Abs(angle);
                float needed = angle < 0 ? left : right;
                if (distance < needed)
                {
                    distance = needed;
                    headings[i] = passageYaw + (angle < 0 ? -distance : distance);
                }
                if (angle < 0) left = distance + BaySeparation;
                else right = distance + BaySeparation;
            }
            return headings;
        }
    }
}
