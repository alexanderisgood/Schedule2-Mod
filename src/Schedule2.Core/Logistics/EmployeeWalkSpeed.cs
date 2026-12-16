namespace Schedule2.Core.Logistics
{
    // Preserve each employee's own base pace, including custom employee types.
    public readonly struct EmployeeWalkSpeed
    {
        public readonly float Original, Applied;

        private EmployeeWalkSpeed(float original, bool handler)
        {
            Original = original;
            Applied = original * (handler ? 1.5f : 1.3f);
        }

        public static bool TryCreate(float original, out EmployeeWalkSpeed pace, bool handler = false)
        {
            pace = new EmployeeWalkSpeed(original, handler);
            return original > 0f && pace.Applied > original && !float.IsInfinity(pace.Applied);
        }

        // Keep a later change made by the game or another mod.
        public bool CanRestore(float current) => current == Applied;
    }
}
