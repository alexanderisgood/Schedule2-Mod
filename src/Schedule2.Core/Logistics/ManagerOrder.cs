using System;
using System.Collections.Generic;
using System.Linq;

namespace Schedule2.Core.Logistics
{
    // There is one independent recurring order per physical loading dock.
    // Changing or stopping it must never change the cargo already paid for.
    public sealed class ManagerOrder
    {
        public const int HiringFee = 20000, DailyWage = 1500, LeadMinutes = 30;
        public const string Docks = "dockswarehouse", Bunker = "schedule2_sublevel";
        public const string IdPrefix = "schedule2_manager_";
        public string Site { get; set; } = "";
        public string Employee { get; set; } = "";
        public string Dock { get; set; } = "";
        public string Store { get; set; } = "";
        public Dictionary<string, int> Cart { get; set; } = new();
        public bool Enabled { get; set; }
        public int Due { get; set; }
        public string VanId { get; set; } = "";
        public string[] Cargo { get; set; } = Array.Empty<string>();
        // Only the clock survives an unload or reload. Recount the physical
        // stock on the host right before each purchase.
        public bool RefillScheduled { get; set; }
        internal readonly Dictionary<string, int> Missing = new();
        // Purchased additions stay separate from the accessible, saved trunk
        // until the bank confirms the debit and the new stock fits.
        public string[] RefillCargo { get; set; } = Array.Empty<string>();
        internal bool HasRefill => RefillCargo.Length != 0;
        // Keep an in-flight debit with its original cargo, even if the next
        // standing order is edited, paused or loaded from a save.
        public ManagerPayment? PendingPayment { get; set; }
        public float LastPaid { get; set; }
        internal string Status = "";
        // An editor can stay open while another player changes this bay. This
        // token belongs to the live configuration only, never to saved cargo.
        private string _revision = Guid.NewGuid().ToString("N");
        // A delivery can outlive its order. A new cart for that bay should
        // still be valid if the old van leaves while the cart is open.
        internal bool HasOrder => Cart.Count != 0;
        internal string Revision => HasOrder ? _revision : "";
        public bool HasCargo => Cargo.Any(value => !string.IsNullOrEmpty(value));

        public static bool Eligible(string code) => string.Equals(code, Bunker, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(code, Docks, StringComparison.OrdinalIgnoreCase);

        public static bool CanHire(string code, bool owned, bool hasManager, int staff, int capacity, float balance) =>
            Eligible(code) && owned && !hasManager && staff >= 0 && staff < capacity && balance >= HiringFee;

        public static ManagerOrder Configure(List<ManagerOrder> orders, string site, string employee,
            string dock, string store, Dictionary<string, int> cart, int now)
        {
            if (!Eligible(site) || !employee.StartsWith(IdPrefix, StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(dock) || string.IsNullOrWhiteSpace(store) || cart.Count == 0 ||
                cart.Any(line => string.IsNullOrWhiteSpace(line.Key) || line.Value <= 0))
                throw new ArgumentException("Incomplete standing order.");
            var job = orders.SingleOrDefault(o => o.Site == site && o.Dock == dock);
            if (job == null) orders.Add(job = new ManagerOrder { Site = site, Dock = dock });
            job.Employee = employee;
            job.Store = store;
            job.Cart = new Dictionary<string, int>(cart);
            job.Enabled = true;
            job._revision = Guid.NewGuid().ToString("N");
            job.Missing.Clear();
            job.RefillScheduled = false;
            job.Schedule(now);
            return job;
        }

        public void Pause()
        {
            Enabled = false;
            RefillScheduled = false;
            Missing.Clear();
            Status = "Paused";
            _revision = Guid.NewGuid().ToString("N");
        }

        public void Remove()
        {
            // Keep the dock, payment and trunk together until the last van departs.
            Pause();
            Employee = Store = Status = "";
            Cart.Clear();
            Due = 0;
        }

        private void Schedule(int now)
        {
            Due = now + LeadMinutes;
            Status = VanId.Length != 0 || HasCargo ? "" : $"Due in {LeadMinutes} min";
        }

        public int MinutesUntilDue(int now)
        {
            // Due is saved in the host's game-minute clock. An order is never
            // scheduled more than one lead time ahead. After a clock rollback
            // repair the saved deadline once, even if the bay is still busy.
            long remaining = (long)Due - now;
            if (remaining > LeadMinutes)
            {
                Due = now;
                return 0;
            }
            return remaining > 0 ? (int)remaining : 0;
        }

        // The first shortage starts one delivery window for the whole bay.
        // Further pickups change the quantities without pushing the deadline back.
        public int CountStock(IEnumerable<(string Id, int Quantity)> stock, int now)
        {
            Missing.Clear();
            if (Enabled && !HasRefill && PendingPayment == null)
                foreach (var line in Cart) Missing.Add(line.Key, line.Value);
            long count = 0;
            try
            {
                foreach (var (id, quantity) in stock)
                {
                    if (string.IsNullOrEmpty(id) || quantity <= 0)
                        throw new InvalidOperationException("Invalid van stock.");
                    count += quantity;
                    if (!Missing.TryGetValue(id, out int need)) continue;
                    if (quantity >= need) Missing.Remove(id);
                    else Missing[id] = need - quantity;
                }
            }
            catch
            {
                // A partial read must never produce a price or authorize a purchase.
                Missing.Clear();
                throw;
            }
            if (Missing.Count == 0) RefillScheduled = false;
            // Empty vans depart. Keep an existing deadline for the next van,
            // but never issue an in-place refill for a departing vehicle.
            else if (count == 0) Missing.Clear();
            else if (!RefillScheduled)
            {
                Due = now + LeadMinutes;
                RefillScheduled = true;
            }
            return (int)Math.Min(count, int.MaxValue);
        }

        private bool CanBuy(string employee, bool paid, bool blocked, int now) =>
            Eligible(Site) && Enabled && paid && !blocked && employee == Employee &&
            Employee.StartsWith(IdPrefix, StringComparison.Ordinal) && PendingPayment == null &&
            !HasRefill && HasOrder && MinutesUntilDue(now) == 0;

        public bool CanOrder(string employee, bool paid, bool blocked, int now) =>
            VanId.Length == 0 && !HasCargo && CanBuy(employee, paid, blocked, now);

        public bool CanRefill(string employee, bool paid, bool blocked, int now) =>
            VanId.Length != 0 && RefillScheduled && Missing.Count > 0 && CanBuy(employee, paid, blocked, now);

        internal void FinishRefill()
        {
            RefillCargo = Array.Empty<string>();
            RefillScheduled = false;
            Missing.Clear();
        }

        public void ConfirmPayment()
        {
            if (PendingPayment == null) return;
            LastPaid = PendingPayment.Amount;
            PendingPayment = null;
        }

        public void Depart(int now)
        {
            if (PendingPayment != null || HasCargo || HasRefill) throw new InvalidOperationException("There is still cargo in the van.");
            VanId = "";
            Cargo = Array.Empty<string>();
            if (HasOrder && !RefillScheduled) Schedule(now);
            RefillScheduled = false;
            Missing.Clear();
        }

        // Writable fields let the co-op menu deserialize the host's catalog.
        // Purchases always use a fresh copy from the host's actual shop.
        public struct Listing
        {
            public string Id, Name;
            public int Limit, Stock;
            public float Price;
            public Listing(string id, string name, int limit, int stock, float price)
            { Id = id; Name = name; Limit = limit; Stock = stock; Price = price; }
        }

        private static bool ValidListing(string id, Listing item) =>
            item.Id == id && item.Limit > 0 && item.Price > 0 && !float.IsInfinity(item.Price);

        // Each product owns its partial stack. Even with no free slots, that
        // product can still fill the last stack without displacing another line.
        public static int Addition(IReadOnlyDictionary<string, int> cart,
            IReadOnlyDictionary<string, Listing> available, int capacity, string id, int requested)
        {
            if (capacity < 1 || requested < 1 || !available.TryGetValue(id, out var item) ||
                !ValidListing(id, item)) return 0;
            int used = 0;
            if (cart.Count > 0 && Quote(cart, available, capacity, out _, out used) != null) return 0;
            cart.TryGetValue(id, out int current);
            if (current >= item.Stock) return 0;
            int partial = current % item.Limit;
            long space = (long)(capacity - used) * item.Limit + (partial == 0 ? 0 : item.Limit - partial);
            return (int)Math.Min(space, Math.Min(requested, item.Stock - current));
        }

        public static string? Quote(IReadOnlyDictionary<string, int> cart,
            IReadOnlyDictionary<string, Listing> available, int capacity, out float price, out int slots)
        {
            price = 0; slots = 0;
            if (cart.Count == 0) return "Add an item to the order.";
            string? problem = null;
            foreach (var line in cart)
            {
                if (!available.TryGetValue(line.Key, out var item) || !ValidListing(line.Key, item) || line.Value < 1)
                {
                    price = 0; slots = 0;
                    return "Item unavailable. Review the order.";
                }
                // Report complete totals for saved orders that now exceed stock
                // or van capacity so the editor can show what needs to change.
                if (line.Value > item.Stock) problem ??= $"Waiting for {item.Name} stock.";
                int needed = 1 + (line.Value - 1) / item.Limit;
                long total = (long)slots + needed;
                if (total > capacity) problem ??= "Order too large for one van.";
                slots = (int)Math.Min(total, int.MaxValue);
                price += line.Value * item.Price;
            }
            return problem ?? (float.IsInfinity(price) ? "Invalid order total." : null);
        }
    }
}
