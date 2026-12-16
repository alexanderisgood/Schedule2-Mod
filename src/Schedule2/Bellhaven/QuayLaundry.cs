using System;
using System.Collections;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    // Register before the framework captures its templates. The native Business
    // owns the purchase, operation timer, save data and multiplayer replication.
    internal static class QuayLaundry
    {
        internal static bool Registered { get; private set; }

        internal static void Register()
        {
            if (Registered) return;
            try
            {
                var api = GameBridge.GetGameType("MapExpansions.MapExpansionsApi")
                    ?? throw new TypeLoadException("MapExpansions is unavailable");
                object New(string name, params object[] args) =>
                    Activator.CreateInstance(api.Assembly.GetType("MapExpansions." + name, true)!, args)!;
                void Set(object obj, string name, object value) => obj.GetType().GetProperty(name)!.SetValue(obj, value);

                var expansion = New("ExpansionDefinition");
                Set(expansion, "Id", "schedule2-bellhaven");
                Set(expansion, "DisplayName", "Bellhaven");
                Set(expansion, "Version", "1");
                var business = New("PropertyDefinition");
                Set(business, "Id", "quay-laundry");
                Set(business, "Code", LaundryCode);
                Set(business, "Name", LaundryName);
                Set(business, "Template", "laundromat");
                Set(business, "SoldByRealtor", true);
                // The native storefront faces local -X. Retain the original
                // price and capacity, including any economy mod adjustments.
                var centre = Town.At(Laundry.At(0, -Laundry.Depth / 2));
                Set(business, "Root", New("LocalPoint", centre, Laundry.Yaw + 90f));
                var list = (IList)expansion.GetType().GetProperty("Properties")!.GetValue(expansion)!;
                list.Add(business);
                Registered = api.GetMethod("Register")?.Invoke(null, new[] { expansion }) is true;
                if (!Registered) throw new InvalidOperationException("The laundry definition was rejected");
            }
            catch (Exception ex)
            {
                Town.Warn("High Tide Laundry unavailable, retaining the quay cottage", ex);
            }
        }
    }
}
