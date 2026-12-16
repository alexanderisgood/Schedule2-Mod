using System;
using System.Collections.Generic;
using System.Linq;

namespace Schedule2.Core.Logistics
{
    public enum ManagerAction { View, Hire, Call, Lockers, Assign, Shops, Catalog, Save, Pause, Remove }

    // A client can propose a cart, never a price, payment, due time or van.
    public sealed class ManagerRequest
    {
        public ManagerAction Kind;
        public int GarageFloor = 1;
        public string Ticket = "", Site = "", Worker = "", Dock = "", Revision = "", Shop = "", Locker = "";
        public Dictionary<string, int> Cart = new();

        private static bool Token(string value) => Guid.TryParseExact(value, "N", out var id) && id != Guid.Empty;
        private static bool Key(string value) => value is { Length: > 0 and <= 128 } && !string.IsNullOrWhiteSpace(value);

        public bool Valid()
        {
            if (!Token(Ticket) || Site is not (ManagerOrder.Bunker or ManagerOrder.Docks) ||
                GarageFloor is < 1 or > GarageLayout.Floors || Site != ManagerOrder.Bunker && GarageFloor != 1 ||
                Cart == null || (Kind != ManagerAction.Save && Cart.Count != 0)) return false;
            if (Kind is ManagerAction.View or ManagerAction.Hire) return Worker == "";
            if (!Key(Worker) || !Worker.StartsWith(ManagerOrder.IdPrefix, StringComparison.Ordinal)) return false;
            if (Kind is ManagerAction.Call or ManagerAction.Lockers or ManagerAction.Shops) return true;
            if (Kind == ManagerAction.Assign) return Guid.TryParseExact(Locker, "D", out var id) && id != Guid.Empty;
            if (Kind == ManagerAction.Catalog) return Key(Shop);
            if (!Key(Dock)) return false;
            if (Kind is ManagerAction.Pause or ManagerAction.Remove) return Token(Revision);
            return Kind == ManagerAction.Save && (Revision == "" || Token(Revision)) && Key(Shop) &&
                Cart.Count is > 0 and <= 64 && Cart.All(line => Key(line.Key) && line.Value > 0);
        }

        public bool Matches(ManagerOrder? current) => current == null
            ? Kind == ManagerAction.Save && Revision == ""
            : current.Site == Site && current.Dock == Dock && current.Revision == Revision &&
              (Kind == ManagerAction.Save || current.HasOrder && current.Employee == Worker &&
                  (Kind == ManagerAction.Remove || Kind == ManagerAction.Pause && current.Enabled));
    }

    // Deliberately omit trunk contents and transaction references. A replacement
    // Manager may see an old van waiting, but does not inherit the old order.
    public sealed class ManagerBay
    {
        public string Dock = "", Name = "", Revision = "", Store = "", Status = "";
        public Dictionary<string, int> Cart = new();
        public Dictionary<string, int>? Refill;
        public bool Enabled, HasVan;
        public float LastPaid;

        public static ManagerBay Capture(string dock, string name, string worker, ManagerOrder? order)
        {
            var bay = new ManagerBay { Dock = dock, Name = name, Status = "+ Set order" };
            if (order == null) return bay;
            bay.Revision = order.Revision;
            bay.HasVan = order.HasCargo || order.HasRefill || order.VanId.Length != 0;
            if (!order.HasOrder && !bay.HasVan && order.PendingPayment == null) return bay;
            if (order.Employee == worker)
            {
                bay.Enabled = order.Enabled;
                bay.Store = order.Store;
                bay.Cart = new Dictionary<string, int>(order.Cart);
                if (order.Enabled && order.RefillScheduled && order.Missing.Count != 0 &&
                    !order.HasRefill && order.PendingPayment == null)
                    bay.Refill = new Dictionary<string, int>(order.Missing);
                bay.LastPaid = order.LastPaid;
            }
            bay.Status = order.PendingPayment is { } pending ? $"Checking bank · ${pending.Amount:N2}" :
                !bay.HasVan && !bay.Enabled ? "Paused" : order.Status.Length != 0 ? order.Status :
                bay.HasVan ? "Locating van" : "Scheduled";
            return bay;
        }
    }
}
