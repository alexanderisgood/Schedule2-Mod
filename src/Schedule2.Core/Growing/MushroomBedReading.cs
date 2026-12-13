namespace Schedule2.Core.Growing
{
    // The botanist uses a normalized watering threshold. GrowContainer's
    // SetMoistureAmount takes an absolute amount instead.
    public readonly struct MushroomBedReading
    {
        private readonly int _bed, _colony;
        private readonly float _moisture, _capacity;

        public MushroomBedReading(int bed, int colony, float moisture, float capacity)
        {
            _bed = bed;
            _colony = colony;
            _moisture = moisture;
            _capacity = capacity;
        }

        public bool NeedsMisting => _bed != 0 && _colony != 0 &&
            _moisture >= 0f && _moisture <= .30f && _capacity > 0f && !float.IsInfinity(_capacity);

        private bool SameColony(MushroomBedReading current) => NeedsMisting &&
            _bed == current._bed && _colony == current._colony &&
            _capacity == current._capacity;

        // Even a small change may be another player's spray or a native
        // moisture update. Don't round it away or overwrite it.
        public bool StillDryAndUnchanged(MushroomBedReading current) =>
            SameColony(current) && _moisture == current._moisture;

        public bool WasWatered(MushroomBedReading current) =>
            SameColony(current) && current._moisture > _moisture && current._moisture <= 1f;

        public float BotanistAmount(float roll) => _capacity * (.90f + .10f * roll);
    }
}
