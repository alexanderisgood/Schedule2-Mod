namespace Schedule2.Core.Inventory
{
    public static class CarryCapacity
    {
        public const string BackpackId = "schedule2_backpack";
        public const int ExtraSlots = 8;
        public const float SpeedFactor = .85f;

        public static int DealerSlots(int startingSlots, int populatedSlots) =>
            startingSlots > 0 && startingSlots <= int.MaxValue / 2 && populatedSlots == 0
                ? startingSlots * 2 : startingSlots;

        public static float Movement(float normal, bool worn) => worn ? normal * SpeedFactor : normal;
    }
}
