namespace Schedule2.Core.Logistics
{
    // Depth ranges from street (0) to B1 (1). Never turn a deck inside
    // the rectangular shaft, or open a landing while the deck is absent.
    public sealed class LiftPose
    {
        public float Depth, Yaw, Street, Garage;
        public bool Reserved;

        public bool Valid() => Depth is >= 0f and <= 1f && Yaw is >= 0f and < 360f &&
            Street is >= 0f and <= 1f && Garage is >= 0f and <= 1f &&
            (Depth == 1f || Yaw == 0f && Garage == 0f) && (Depth == 0f || Street == 0f) &&
            (Reserved || Street == 1f || Garage == 1f);
    }
}
