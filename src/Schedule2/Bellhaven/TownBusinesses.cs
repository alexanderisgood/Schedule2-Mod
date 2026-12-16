using System;
using System.Collections;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    // Register before the framework captures its templates. The native Business
    // owns the purchase, operation timer, save data and multiplayer replication.
    internal static class TownBusinesses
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
                Set(expansion, "Version", "2");
                var list = (IList)expansion.GetType().GetProperty("Properties")!.GetValue(expansion)!;
                void AddBusiness(string id, string code, string name, Lot lot)
                {
                    var business = New("PropertyDefinition");
                    Set(business, "Id", id);
                    Set(business, "Code", code);
                    Set(business, "Name", name);
                    Set(business, "Template", "laundromat");
                    Set(business, "SoldByRealtor", true);
                    if (code == PuffsCode && business.GetType().GetProperty("Exclude")?.GetValue(business) is IList exclude)
                    {
                        // Pure decoration from the donor building. Keep all
                        // networked doors, switches, lights, grids and POIs.
                        for (int i=0; i<12; i++)
                            exclude.Add("laundromat/Washing Machine" + (i==0 ? "" : $" ({i})"));
                        exclude.Add("laundromat/Laundromat Chair");
                        exclude.Add("laundromat/Laundromat Chair (1)");
                        exclude.Add("laundromat/Chair");
                        exclude.Add("Audio Source (Ambience_Laundromat_General_01, Ambient)");
                    }
                    // The native storefront faces local -X. Keep the game's price
                    // and capacity, including any economy mod adjustments.
                    var centre = Town.At(lot.At(0, -lot.Depth / 2));
                    Set(business, "Root", New("LocalPoint", centre, lot.Yaw + 90f));
                    list.Add(business);
                }
                AddBusiness("quay-laundry", LaundryCode, LaundryName, Laundry);
                AddBusiness("brynmore-puffs", PuffsCode, PuffsName, Puffs);
                Registered = api.GetMethod("Register")?.Invoke(null, new[] { expansion }) is true;
                if (!Registered) throw new InvalidOperationException("The Bellhaven businesses were rejected");
            }
            catch (Exception ex)
            {
                Town.Warn("Bellhaven businesses unavailable, retaining the cottages", ex);
            }
        }
    }
}
