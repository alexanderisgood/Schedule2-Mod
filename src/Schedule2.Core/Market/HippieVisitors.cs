using System;
using Schedule2.Core.Effects;

namespace Schedule2.Core.Market
{
    public static class HippieVisitors
    {
        // The travelling group shares its voice with other NPCs. Match the
        // individual customers, including saves using first_last as their ID.
        public static bool Includes(string? customerId, string? fullName = null) =>
            Known(customerId) || Known(fullName);

        private static bool Known(string? value) => value?.Trim().Replace(" ", "").Replace("_", "")
            .Replace("-", "").ToLowerInvariant() is
                "amethystpidley" or "bodiehunt" or "charliemenson" or "dylanroberts" or
                "jaynelemons" or "krystalbird" or "rosewelsh" or "samanthaspears";

        // The shared MDMA compatibility type also covers unrelated products.
        public static bool Loves(string? productId) =>
            string.Equals(productId, ProductEffect.Lsd, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(productId, ProductEffect.Ecstasy, StringComparison.OrdinalIgnoreCase);
    }
}
