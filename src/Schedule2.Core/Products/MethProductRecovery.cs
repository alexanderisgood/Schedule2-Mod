using System;

namespace Schedule2.Core.Products
{
    public static class MethProductRecovery
    {
        public const string Id = "meth";

        public static bool IsBaseProduct(string? id) =>
            string.Equals(id, Id, StringComparison.OrdinalIgnoreCase);

        public static bool IsStock(string? id, int quantity, bool sameDefinition) =>
            sameDefinition && quantity > 0 && IsBaseProduct(id);

        // S1API's Blends & Cuts section has the same native drug type.
        public static bool IsCustomSection(string name) =>
            name.StartsWith("S1API_ProductKind_", StringComparison.Ordinal);

        // Native discovery can create the phone entry synchronously or queue
        // it for replication. Never insert a row ahead of confirmed discovery.
        public static bool EnsureDiscovered(bool host, Func<bool> discovered, Func<bool> hasEvidence, Action discover)
        {
            if (discovered()) return true;
            if (!host || !hasEvidence()) return false;
            discover();
            return discovered();
        }

        public static T? FindOrCreateRow<T>(Func<T?> find, Action create) where T : class
        {
            T? existing = find();
            if (existing != null) return existing;
            create();
            return find();
        }
    }
}
