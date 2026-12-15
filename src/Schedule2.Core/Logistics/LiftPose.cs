using System;

namespace Schedule2.Core.Logistics
{
    // Depth is a stop coordinate. The street is 0, B1 is 1, B2 is 2 and B3 is 3.
    // Only the first shaft span varies with terrain. Intermediate floors stay closed.
    public sealed class LiftPose
    {
        public float Depth, Yaw, Street, Garage;
        public bool Reserved, Driver;

        public int Landing() => Depth == (int)Depth ? (int)Depth : -1;

        public bool Valid() => Depth is >= 0f and <= GarageLayout.Floors && Yaw is >= 0f and < 360f &&
            Street is >= 0f and <= 1f && Garage is >= 0f and <= 1f &&
            (Landing() > 0 || Yaw == 0f && Garage == 0f) && (Depth == 0f || Street == 0f) &&
            (Reserved || !Driver && (Street == 1f || Garage == 1f));

        public static float Encode(float height, float first) => Math.Clamp(height >= first ?
            height / first : 1f + (first - height) / BunkerLayout.Rise, 0f, GarageLayout.Floors);
        public float Height(float first) => Depth <= 1f ? first * Depth : first - (Depth - 1f) * BunkerLayout.Rise;

        public sealed class Button
        {
            public int From = -1, To = -1;
            public bool Inside;
            public bool Valid(int current) => From == current && From != To &&
                From is >= 0 and <= GarageLayout.Floors && To is >= 0 and <= GarageLayout.Floors;
        }
    }
}
