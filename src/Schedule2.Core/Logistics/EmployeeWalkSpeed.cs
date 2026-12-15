namespace Schedule2.Core.Logistics
{
    // Preserve each employee's own base pace, including custom employee types.
    public readonly struct EmployeeWalkSpeed
    {
        public readonly float Original, Applied;

        private EmployeeWalkSpeed(float original)
        {
            Original = original;
            Applied = original * 1.3f;
        }

        public static bool TryCreate(float original, out EmployeeWalkSpeed pace)
        {
            pace = new EmployeeWalkSpeed(original);
            return original > 0f && pace.Applied > original && !float.IsInfinity(pace.Applied);
        }

        // Keep a later change made by the game or another mod.
        public bool CanRestore(float current) => current == Applied;
    }
}
