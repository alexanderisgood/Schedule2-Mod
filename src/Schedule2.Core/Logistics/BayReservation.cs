namespace Schedule2.Core.Logistics
{
    public static class BayReservation
    {
        // The dock detector can keep a reference after the van has left on the lift.
        public static bool HasLeft(float distanceSquared) =>
            distanceSquared > 4.5f * 4.5f && !float.IsInfinity(distanceSquared);

        // Only a live vehicle that has demonstrably left can explain a stale in-use flag.
        public static bool Occupied(bool inUse, bool assignedOrParked, float? detectedDistanceSquared) =>
            assignedOrParked || (detectedDistanceSquared.HasValue ? !HasLeft(detectedDistanceSquared.Value) : inUse);

        // The departing vehicle itself keeps the pickup blocked until it clears the bay.
        public static bool ForDriver(string dock, string pickup, string destination, bool pickedUp, bool dealerDelivery) =>
            (!pickedUp && pickup == dock) || (!dealerDelivery && destination == dock);
    }
}
