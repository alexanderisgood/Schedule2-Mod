using System;
using S1API.Logging;
using S1API.Products;
using Schedule2.Logistics;

namespace Schedule2.Products
{
    internal static class NativeProductPrices
    {
        private static readonly Log Logger = new Log("Schedule2.Prices");
        private static bool _warned;

        // Run when definitions are registered and again after the native save loads.
        // A definition can outlive a scene, but the manager and its prices cannot.
        internal static void Apply(CustomProductDefinition product, float value, float maximum, float? legacyDefault = null)
        {
            if (!float.IsFinite(value) || !float.IsFinite(maximum) || maximum < ProductManager.MinPrice) return;
            maximum = Math.Min(maximum, ProductManager.MaxPrice);
            value = Math.Clamp(value, ProductManager.MinPrice, maximum);

            try
            {
                if (GameBridge.NativeProduct(product) is not { } native) return;
                float previous = product.BasePrice;
                if (previous != value && !DispatchNative.SetMember(native, "BasePrice", value))
                    throw new MissingMemberException(native.GetType().FullName, "BasePrice");
                if (product.BasePurchasePrice != value) product.BasePurchasePrice = value;
                if (product.MarketValue != value && !DispatchNative.SetMember(native, "MarketValue", value))
                    throw new MissingMemberException(native.GetType().FullName, "MarketValue");

                // S1API seeds this dictionary independently on each peer. Repair the
                // local entry only, without sending any price-change RPC from a guest.
                var manager = GameBridge.NativeSingleton("ScheduleOne.Product.ProductManager");
                if (manager == null || GameBridge.GetMember(manager, "ProductPrices") is not { } prices) return;
                RepairListing(prices, native, value, maximum, legacyDefault ?? previous);
            }
            catch (Exception error)
            {
                if (_warned) return;
                _warned = true;
                Logger.Warning($"Could not refresh native product prices. {error.GetBaseException().Message}");
            }
        }

        private static void RepairListing(object prices, object native, float value, float maximum, float previous)
        {
            // IL2CPP's Dictionary<ProductDefinition, float> doesn't implement CLR IDictionary.
            var type = prices.GetType();
            var key = new[] { native.GetType() };
            var contains = type.GetMethod("ContainsKey", key) ?? throw new MissingMethodException(type.FullName, "ContainsKey");
            var item = type.GetProperty("Item", typeof(float), key) ?? throw new MissingMemberException(type.FullName, "Item");
            var args = new[] { native };
            if (contains.Invoke(prices, args) is true)
            {
                float listed = (float)item.GetValue(prices, args)!;
                if (listed == value || (listed >= ProductManager.MinPrice && listed <= maximum && listed != previous))
                    return;
            }
            item.SetValue(prices, value, args);
        }
    }
}
