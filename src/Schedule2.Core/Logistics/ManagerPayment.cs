using System;

namespace Schedule2.Core.Logistics
{
    public sealed class ManagerPayment
    {
        public string Reference { get; set; } = "";
        public float Amount { get; set; }

        // Only compare balances either side of the synchronous host call.
        // A later balance change could have come from a different purchase.
        public bool Debited(float before, float after) =>
            Amount > 0 && before >= Amount && after >= 0 && after < before &&
            Math.Abs(after - (before - Amount)) < .005f;

        public bool Matches(string reference, float unitPrice, float count) =>
            Amount > 0 && !float.IsInfinity(Amount) && !string.IsNullOrWhiteSpace(Reference) &&
            reference == Reference && count == 1 && unitPrice == -Amount;
    }
}
