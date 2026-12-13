using System;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Clinic
{
    // Trust belongs to the clinic. Only bottles signed for this patient count against their limit.
    public readonly struct CodeineAllowance
    {
        private const int TrustStep = 25;
        private const int BottlesPerStep = 4;
        public const int Maximum = 16;

        public CodeineAllowance(int trust, int issued)
        {
            Limit = Math.Min(Maximum, (1 + Math.Clamp(trust, 0, 100) / TrustStep) * BottlesPerStep);
            Remaining = Limit - Math.Clamp(issued, 0, Limit);
        }

        public int Limit { get; }
        public int Remaining { get; }
        public int? NextTrust => Limit < Maximum ? Limit / BottlesPerStep * TrustStep : null;
        public int NextLimit => Math.Min(Limit + BottlesPerStep, Maximum);
        public ClinicYieldSpec Offer => new(Math.Min(Limit / 2, Remaining), Remaining);
    }
}
