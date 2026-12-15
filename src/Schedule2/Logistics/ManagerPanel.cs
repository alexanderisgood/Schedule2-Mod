using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Logistics;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;
using static Schedule2.Logistics.DispatchUI;
using static Schedule2.Logistics.DispatchNative;
using Object = UnityEngine.Object;

namespace Schedule2.Logistics
{
    internal sealed class ManagerPanel
    {
        private readonly RectTransform _root;
        private RectTransform? _page;
        private string _site = ManagerOrder.Bunker, _worker = "", _dock = "", _bay = "", _shop = "";
        private Dictionary<string, int> _cart = new();
        private Action? _live;

        internal ManagerPanel(Transform parent)
        {
            _root = Box(parent, "Managers", Color.clear, .035f, .025f, .965f, .77f);
            _root.gameObject.SetActive(false);
        }

        internal void Show(bool visible)
        {
            if (_root.gameObject.activeSelf == visible) return;
            _root.gameObject.SetActive(visible);
            if (visible) Sites();
            else _live = null;
        }

        internal void Refresh()
        {
            if (_live == null) return;
            var worker = ManagerService.Worker(ManagerService.Owned(_site));
            if (worker == null || ReadString(worker, "ID") != _worker) Sites();
            else _live.Invoke();
        }
        private ManagerOrder? Job(string dock) => ManagerSaveData.Orders?.FirstOrDefault(o =>
            o.Site == _site && o.Dock == dock);

        private string Status(ManagerOrder order)
        {
            if (order.PendingPayment is { } pending) return $"Checking bank · ${pending.Amount:N2}";
            bool paidVan = order.HasCargo || order.VanId.Length != 0;
            if (!paidVan && (!order.Enabled || order.Employee != _worker)) return "Paused";
            if (order.Status.Length != 0) return order.Status;
            return paidVan ? "Locating van" : "Scheduled";
        }

        private void Start(string title)
        {
            if (_page != null) { _page.gameObject.SetActive(false); Object.Destroy(_page.gameObject); }
            _live = null;
            _page = Box(_root, "Order editor", Color.clear, 0, 0, 1, 1);
            Label(_page, title, 25, Ink, .01f, .893f, .99f, .998f, true, TextAnchor.MiddleCenter);
        }

        private Text Note(string message, float low, float high)
        {
            var text = Label(_page!, message, 21, Ink, .02f, low, .98f, high, false, TextAnchor.MiddleCenter);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            return text;
        }

        private Button Button(string label, Action run, float x, float y, float right, float top, Color color)
        {
            var page = _page!;
            return Control(page, label, () =>
            {
                if (page == null || page != _page || !page.gameObject.activeInHierarchy || !DispatchModule.Ready) return;
                try { run(); }
                catch (Exception error)
                {
                    ClinicUI.ReportFailure("Managers", error);
                    Sites("Could not refresh. Check the roster and bank.");
                }
            }, x, y, right, top, color);
        }

        private void Sites(string message = "", bool confirm = false)
        {
            Start("Standing orders");
            if (!GameBridge.IsHost)
            {
                Note("The host hires Managers and approves spending. You can unload any Manager van.", .33f, .75f);
                return;
            }
            void Site(string code, string title, float x)
            {
                Button(title, () => { _site = code; Sites(); }, x, .781f, x + .483f, .885f,
                    _site == code ? Teal : Muted);
            }
            Site(ManagerOrder.Bunker, "Bunker", 0);
            Site(ManagerOrder.Docks, "Docks Warehouse", .517f);
            var property = ManagerService.Owned(_site);
            if (property == null) { Note("Buy this property to hire a Manager here.", .3f, .68f); return; }
            var worker = ManagerService.Worker(property);
            if (worker == null)
            {
                Note("Manager\n$20,000 from the bank to hire\n$1,500 per day from their locker", .47f, .74f);
                Note(message.Length == 0 ? "One Manager can keep every bay stocked. Orders use bank funds." : message, .22f, .47f);
                if (!confirm) Button("Hire Manager", () => Sites("", true), .12f, .059f, .88f, .189f, Teal);
                else
                {
                    Button("Cancel", () => Sites(), 0, .059f, .31f, .189f, Muted);
                    Button("Pay $20,000", () => Sites(ManagerService.Hire(_site)), .34f, .059f, 1, .189f, Teal);
                }
                return;
            }
            _worker = ReadString(worker, "ID");
            var title = Note("", .674f, .772f);
            var assign = Button("Assign locker", () => Lockers(), 0, .09f, .487f, .18f, Teal);
            var call = Button(_site == ManagerOrder.Bunker ? "Call to B1 lift" : "Call to entrance",
                () => Sites(ManagerService.CallManager(_site, _worker)), .513f, .09f, 1, .18f, Muted);
            var assigned = Note("", .09f, .18f);
            _live = () =>
            {
                var home = ManagerService.Home(worker);
                string status = home == null ? "No locker" :
                    GameBridge.GetMember(worker, "PaidForToday") is true ? "Paid today" : "Locker needs $1,500";
                title.text = ReadString(worker, "FullName", "Manager") + "  ·  " + status;
                assign.gameObject.SetActive(home == null);
                call.gameObject.SetActive(home == null);
                assigned.gameObject.SetActive(home != null);
                if (home != null) assigned.text = ManagerService.Floor(_site, home) + "Locker assigned · Change on clipboard";
            };
            var bays = ManagerService.Bays(_site).ToArray();
            for (int i = 0; i < bays.Length; i++)
            {
                var stop = bays[i];
                string name = stop.BayNumber > 0 ? stop.BayName : $"Dock {i+1} · {stop.BayName}";
                float x = i % 2 * .513f, top = .666f - i / 2 * .121f;
                var control = Button(name, () => { _dock = stop.Id; _bay = name; Review(); },
                    x, top - .109f, x + .487f, top, Teal);
                var text = control.GetComponentInChildren<Text>();
                _live += () =>
                {
                    var job = Job(stop.Id);
                    bool enabled = job != null && job.Enabled && job.Employee == _worker;
                    string status = job == null ? "+ Set order" : Status(job);
                    text.text = name + "\n" + status;
                    text.color = enabled || job?.HasCargo == true ? Color.white : Mist;
                    control.targetGraphic.color = enabled || job?.HasCargo == true ? Teal : Muted;
                };
            }
            Refresh();
            if (bays.Length == 0) Note("Waiting for the loading bays.", .3f, .6f);
            Note(message.Length > 0 ? message : "Select a bay to set or pause its order.", 0, .082f);
        }

        private void Lockers(int page = 0)
        {
            var options = ManagerService.FreeLockers(_site, _worker);
            Start("Assign locker · Nearest first");
            if (options.Length == 0)
                Note("No free lockers here. Place an unassigned locker at this property, then reopen this list.", .31f, .78f);
            page = Math.Min(page, Math.Max(0, (options.Length - 1) / 5));
            int i = 0;
            foreach (var option in options.Skip(page * 5).Take(5))
            {
                float top = .866f - i++ * .143f;
                Button(option.Label, () => Sites(ManagerService.AssignLocker(_site, _worker, option.Item)),
                    .02f, top - .123f, .98f, top, Teal);
            }
            Pager(page, options.Length, Lockers, () => Sites());
        }

        private void Review()
        {
            var order = Job(_dock);
            if (order == null || order.Employee != _worker || order.Cart.Count == 0) { Shops(); return; }
            _shop = order.Store;
            _cart = new Dictionary<string, int>(order.Cart);
            Start(_bay + "  ·  " + _shop);
            var items = ManagerSupply.Read(_shop).Listings;
            int capacity = ManagerVan.Capacity;
            var problem = ManagerOrder.Quote(_cart, items, capacity, out var price, out var slots);
            var names = _cart.Select(c => $"{c.Value} × {(items.TryGetValue(c.Key, out var item) ? item.Name : c.Key)}");
            Note(string.Join("  ·  ", names), .555f, .883f);
            string total = TotalText(capacity, slots, price);
            if (capacity > 0 && problem != null) total += "\n" + problem;
            Note(total, .45f, .55f);
            string Receipt() => order.LastPaid > 0 ? $"{Status(order)}\nLast paid from bank · ${order.LastPaid:N2}" : Status(order);
            var status = Note(Receipt(), .31f, .45f);
            _live = () => status.text = Receipt();
            WatchShop(items, capacity, Review);
            Button("Edit items", () => Edit(0), 0, .161f, .48f, .287f, Teal);
            Button("Change shop", () => Shops(), .51f, .161f, 1, .287f, Muted);
            Button("‹  Bays", () => Sites(), 0, .01f, .37f, .136f, Muted);
            Button(order.Enabled ? "Pause orders" : "Resume orders", () =>
            {
                if (!GameBridge.IsHost || Job(_dock) != order) return;
                if (order.Enabled) { order.Enabled = false; Sites(); }
                else Save();
            }, .4f, .01f, 1, .136f, order.Enabled ? Red : Teal).interactable =
                order.Enabled || (capacity > 0 && problem == null);
        }

        private void Shops(int page = 0)
        {
            Start(_bay + "  ·  Choose a shop");
            var shops = ManagerSupply.Stores();
            if (shops.Length == 0) Note("No unlocked delivery stock available.", .35f, .75f);
            int i = 0;
            foreach (var shop in shops.Skip(page * 5).Take(5))
            {
                float top = .866f - i++ * .143f;
                Button(shop, () =>
                {
                    _shop = shop;
                    _cart = new Dictionary<string, int>();
                    Edit(0);
                }, .02f, top - .123f, .98f, top, Teal);
            }
            Pager(page, shops.Length, Shops, () => Sites());
        }

        private void Pager(int page, int count, Action<int> turn, Action back)
        {
            Button("‹  Back", back, 0, .008f, .32f, .119f, Muted);
            Button("‹", () => turn(page - 1), .35f, .008f, .52f, .119f, Teal).interactable = page > 0;
            Label(_page!, $"{page+1} / {Math.Max(1,(count+4)/5)}", 20, Ink, .52f, .008f, .81f, .119f, true, TextAnchor.MiddleCenter);
            Button("›", () => turn(page + 1), .81f, .008f, 1, .119f, Teal).interactable = (page + 1) * 5 < count;
        }

        private string TotalText(int capacity, int slots, float price)
        {
            if (capacity < 1) return "Van unavailable";
            if (slots == 0 && _cart.Count != 0) return $"Van capacity · {capacity} slots";
            string cost = float.IsInfinity(price) ? "Check total" : $"Bank cost ${price:N2} per van";
            return $"{slots}/{capacity} slots  ·  {cost}";
        }

        private static bool Changed(Dictionary<string, ManagerOrder.Listing> items,
            Dictionary<string, ManagerOrder.Listing> current) =>
            items.Count != current.Count ||
            items.Any(row => !current.TryGetValue(row.Key, out var item) || !item.Equals(row.Value));

        private void WatchShop(Dictionary<string, ManagerOrder.Listing> items, int capacity, Action redraw)
        {
            // Another bay may buy the remaining stock while this page is open.
            float next = Time.unscaledTime + 2f;
            _live += () =>
            {
                if (Time.unscaledTime < next) return;
                next = Time.unscaledTime + 2f;
                if (ManagerVan.Capacity != capacity || Changed(items, ManagerSupply.Read(_shop).Listings)) redraw();
            };
        }

        private void Edit(int page)
        {
            Start(_bay + "  ·  " + _shop);
            var listings = ManagerSupply.Read(_shop).Listings;
            var items = _cart.Keys.Where(id => !listings.ContainsKey(id))
                .Concat(listings.Values.OrderBy(s => s.Name).Select(s => s.Id)).ToArray();
            page = Math.Min(page, Math.Max(0, (items.Length - 1) / 5));
            int capacity = ManagerVan.Capacity;
            var summary = Label(_page!, "", 21, Ink, 0, .817f, 1, .886f, true, TextAnchor.MiddleCenter);
            var hint = Label(_page!, "", 18, Muted, 0, .753f, 1, .817f, false, TextAnchor.MiddleCenter);
            var save = Button("Start recurring order", Save, .32f, .135f, 1f, .236f, Teal);
            var clear = Button("Clear", () => { _cart.Clear(); Edit(page); }, 0, .135f, .295f, .236f, Muted);
            var rows = new List<Action>();
            void Total()
            {
                var problem = ManagerOrder.Quote(_cart, listings, capacity, out var price, out int slots);
                save.interactable = problem == null && capacity > 0;
                clear.interactable = _cart.Count > 0;
                summary.text = TotalText(capacity, slots, price);
                hint.color = problem != null && _cart.Count > 0 ? Red : Muted;
                hint.text = capacity < 1 ? "Waiting for van capacity." : problem ??
                    "Charged on arrival. Repeats after unloading.";
                if (save.interactable && slots == capacity)
                    hint.text = _cart.Any(line => ManagerOrder.Addition(_cart, listings, capacity, line.Key, 1) > 0)
                        ? "All slots used. You can still fill partial stacks."
                        : "Van full. Remove items to make room.";
                foreach (var refresh in rows) refresh();
            }
            int i = 0;
            foreach (var id in items.Skip(page * 5).Take(5))
            {
                float top = .747f - i++ * .101f, y = top - .089f;
                if (!listings.TryGetValue(id, out var item) || (_cart.TryGetValue(id, out int count) && count < 1))
                {
                    Label(_page!, $"{_cart[id]} × {id}\nUnavailable", 19, Red, .01f, y, .64f, top, true);
                    Button("Remove", () => { _cart.Remove(id); Edit(page); }, .68f, y, 1, top, Red);
                    continue;
                }
                string stock = item.Stock == int.MaxValue ? "" : $" · {Math.Max(0, item.Stock)} in stock";
                Label(_page!, item.Name + $"\n${item.Price:N2}{stock}", 19, Ink, .01f, y, .417f, top, true);
                var quantity = Label(_page!, "", 20, Ink, .55f, y, .68f, top, true, TextAnchor.MiddleCenter);
                void Change(int delta)
                {
                    _cart.TryGetValue(id, out int current);
                    if (delta < 0)
                    {
                        if (current <= 1) _cart.Remove(id);
                        else _cart[id] = current - 1;
                    }
                    else
                    {
                        var live = ManagerSupply.Read(_shop).Listings;
                        int slots = ManagerVan.Capacity;
                        int added = ManagerOrder.Addition(_cart, live, slots, id, delta);
                        if (added > 0) _cart[id] = current + added;
                        if (slots != capacity || Changed(listings, live)) { Edit(page); return; }
                    }
                    Total();
                }
                int step = 0;
                var minus = Button("−", () => Change(-1), .425f, y, .55f, top, Muted);
                var plus = Button("+", () => Change(1), .68f, y, .803f, top, Teal);
                var stack = Button($"+{item.Limit}", () => Change(step), .821f, y, 1, top, Teal);
                var amount = stack.GetComponentInChildren<Text>();
                rows.Add(() =>
                {
                    _cart.TryGetValue(id, out int current);
                    step = ManagerOrder.Addition(_cart, listings, capacity, id, item.Limit);
                    quantity.text = current.ToString();
                    minus.interactable = current > 0;
                    plus.interactable = stack.interactable = step > 0;
                    plus.targetGraphic.color = stack.targetGraphic.color = step > 0 ? Teal : Muted;
                    amount.text = $"+{(step > 0 ? step : item.Limit)}";
                });
            }
            Total();
            WatchShop(listings, capacity, () => Edit(page));
            Pager(page, items.Length, Edit, () => Sites());
        }

        private void Save()
        {
            string result = ManagerService.Save(_site, _worker, _dock, _shop, _cart);
            if (result.Length == 0) Sites("Order saved. Repeats 30 game minutes after the van leaves.");
            else Sites(result);
        }
    }
}
