using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Logistics;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;
using static Schedule2.Logistics.DispatchUI;
using Schedule2.Core.Market;
using Object = UnityEngine.Object;

namespace Schedule2.Logistics
{
    internal sealed class ManagerPanel
    {
        private readonly RectTransform _root;
        private RectTransform? _page;
        private string _site = ManagerOrder.Bunker, _worker = "", _dock = "", _bay = "", _shop = "";
        private Dictionary<string, int> _cart = new();
        private ManagerMenu _menu = new();
        private int _garageFloor = 1;
        private string _revision = "", _waiting = "";
        private float _timeout, _nextRefresh;
        private Action? _live;

        internal ManagerPanel(Transform parent)
        {
            _root = Box(parent, "Managers", Color.clear, .035f, .025f, .965f, .77f);
            _root.gameObject.SetActive(false);
        }

        internal void Show(bool visible)
        {
            if (_root != null && _root.gameObject.activeSelf == visible) return;
            if (_root != null) _root.gameObject.SetActive(visible);
            else if (visible) return;
            if (visible) Sites();
            else
            {
                Cancel();
                _live = null;
                _menu = new ManagerMenu();
                _cart.Clear();
            }
        }

        internal void Refresh()
        {
            if (_waiting.Length != 0)
            {
                if (Time.unscaledTime >= _timeout)
                    Failure("No reply from the host. Check the current orders before retrying.");
                return;
            }
            if (_live == null || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 2f;
            _live();
        }

        private void Cancel()
        {
            if (_waiting.Length != 0) ManagerLink.Cancel(_waiting);
            _waiting = "";
        }

        private void Failure(string reason)
        {
            Start("Standing orders");
            Note(reason, .33f, .75f);
            Button("Reload Managers", Sites, .1f, .09f, .9f, .22f, Teal);
        }

        // One live request per page. A foreground action supersedes a pending
        // refresh. Never replay a purchase or overwrite an unsaved cart on timeout.
        private void Fetch(ManagerRequest request, Action apply, bool refresh = false)
        {
            Cancel();
            request.Site = _site;
            request.GarageFloor = _site == ManagerOrder.Bunker ? _garageFloor : 1;
            if (request.Kind is not (ManagerAction.View or ManagerAction.Hire)) request.Worker = _worker;
            if (!refresh && !GameBridge.IsHost)
            {
                Start("Standing orders");
                Note("Checking with the host…", .33f, .75f);
            }
            var transfer = new GroupTransfer();
            _waiting = transfer.Ticket;
            _timeout = Time.unscaledTime + 8f;
            ManagerLink.Send(request, transfer, reply =>
            {
                if (_waiting != transfer.Ticket) return;
                _waiting = "";
                if (_root == null || !_root.gameObject.activeInHierarchy) return;
                if (!string.IsNullOrEmpty(reply.Error)) { Failure(reply.Error); return; }
                if (reply.Site != _site) { Failure("Property changed. Reload Managers."); return; }
                try
                {
                    _menu = reply;
                    if (request.Kind is ManagerAction.Catalog or ManagerAction.Shops &&
                        (_worker != reply.Worker || Job(_dock)?.Revision != _revision))
                    {
                        DrawSites("Bay changed. Check the current order before editing.");
                        return;
                    }
                    if (request.Kind == ManagerAction.Lockers && (_worker != reply.Worker || reply.Assigned))
                    {
                        DrawSites("Manager or locker changed.");
                        return;
                    }
                    apply();
                }
                catch (Exception error)
                {
                    ClinicUI.ReportFailure("Reading Managers", error);
                    Failure("Unable to display orders. Check the roster and try again.");
                }
            });
        }

        private ManagerBay? Job(string dock) => _menu.Bays.FirstOrDefault(b => b.Dock == dock);

        private void Start(string title)
        {
            Cancel();
            _nextRefresh = Time.unscaledTime + 2f;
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
                    Failure("Could not refresh. Check the roster and bank.");
                }
            }, x, y, right, top, color);
        }

        private void Sites() => Submit(new ManagerRequest { Kind = ManagerAction.View });
        private void Submit(ManagerRequest request) => Fetch(request, () => DrawSites(_menu.Message));

        private void DrawSites(string message = "", bool confirm = false)
        {
            Start("Standing orders");
            void Site(string code, string title, float x)
            {
                Button(title, () => { _site = code; Sites(); }, x, .781f, x + .483f, .885f,
                    _site == code ? Teal : Muted);
            }
            Site(ManagerOrder.Bunker, "Bunker", 0);
            Site(ManagerOrder.Docks, "Docks Warehouse", .517f);
            _worker = _menu.Worker;
            var shown = _menu;
            Action? update = null;
            _live = () => Fetch(new ManagerRequest { Kind = ManagerAction.View }, () =>
            {
                // Preserve buttons across ordinary status changes so an update
                // between pointer-down and pointer-up never swallows a click.
                if (_menu.Owned != shown.Owned || _menu.Worker != shown.Worker ||
                    !_menu.Bays.Select(b => (b.Dock, b.Name)).SequenceEqual(shown.Bays.Select(b => (b.Dock, b.Name))))
                    DrawSites();
                else update?.Invoke();
            }, refresh: true);
            if (!_menu.Owned) { Note("Buy this property to hire a Manager here.", .3f, .68f); return; }
            if (_worker.Length == 0)
            {
                Note("Manager\n$20,000 from the bank to hire\n$1,500 per day from their locker", .47f, .74f);
                Note(message.Length == 0 ? "One Manager can keep every bay stocked. Orders use bank funds." : message, .22f, .47f);
                if (!confirm) Button("Hire Manager", () => DrawSites("", true), .12f, .059f, .88f, .189f, Teal);
                else
                {
                    Button("Cancel", Sites, 0, .059f, .31f, .189f, Muted);
                    Button("Pay $20,000", () => Submit(new ManagerRequest { Kind = ManagerAction.Hire }),
                        .34f, .059f, 1, .189f, Teal);
                }
                return;
            }
            var title = Note("", .674f, .772f);
            var assign = Button("Assign locker", () => Fetch(new ManagerRequest { Kind = ManagerAction.Lockers },
                () => Lockers(0)), 0, .09f, .487f, .18f, Teal);
            var call = Button(_site == ManagerOrder.Bunker ? "Call to B1 lift" : "Call to entrance",
                () => Submit(new ManagerRequest { Kind = ManagerAction.Call }), .513f, .09f, 1, .18f, Muted);
            var assigned = Note("", .09f, .18f);
            update = () =>
            {
                string status = !_menu.Assigned ? "No locker" : _menu.Paid ? "Paid today" : "Locker needs $1,500";
                title.text = _menu.Name + "  ·  " + status;
                assign.gameObject.SetActive(!_menu.Assigned);
                call.gameObject.SetActive(!_menu.Assigned);
                assigned.gameObject.SetActive(_menu.Assigned);
                if (_menu.Assigned) assigned.text = _menu.Floor + "Locker assigned · Change on clipboard";
            };
            bool bunker = _site == ManagerOrder.Bunker;
            if (bunker)
                for (int i = 0; i < GarageLayout.Floors; i++)
                {
                    int floor = i + 1;
                    float x = i * .34f;
                    Button($"B{floor}", () => { _garageFloor = floor; Sites(); },
                        x, .588f, x + .32f, .665f, floor == _garageFloor ? Teal : Muted);
                }
            for (int i = 0; i < shown.Bays.Length; i++)
            {
                string dock = shown.Bays[i].Dock, name = shown.Bays[i].Name;
                float x = i % 2 * .513f, height = bunker ? .098f : .121f;
                float top = (bunker ? .58f : .666f) - i / 2 * height;
                var control = Button(name, () => Review(dock), x, top - height + .009f, x + .487f, top, Teal);
                var text = control.GetComponentInChildren<Text>();
                update += () =>
                {
                    var job = Job(dock)!;
                    text.text = name + "\n" + job.Status;
                    text.color = job.Enabled || job.HasVan ? Color.white : Mist;
                    control.targetGraphic.color = job.Enabled || job.HasVan ? Teal : Muted;
                };
            }
            update();
            if (shown.Bays.Length == 0) Note("Waiting for the loading bays.", .3f, .6f);
            Note(message.Length > 0 ? message : "Tap a bay to set, pause or remove an order.", 0, .082f);
        }

        private void Lockers(int page)
        {
            var options = _menu.Lockers;
            Start("Assign locker · Nearest first");
            if (options.Length == 0)
                Note("No free lockers here. Place an unassigned locker at this property, then reopen this list.", .31f, .78f);
            page = Math.Min(page, Math.Max(0, (options.Length - 1) / 5));
            int i = 0;
            foreach (var option in options.Skip(page * 5).Take(5))
            {
                float top = .866f - i++ * .143f;
                Button(option.Label, () => Submit(new ManagerRequest { Kind = ManagerAction.Assign, Locker = option.Id }),
                    .02f, top - .123f, .98f, top, Teal);
            }
            Pager(page, options.Length, Lockers, Sites);
        }

        private void Review(string dock)
        {
            var order = Job(dock);
            if (order == null) { Sites(); return; }
            _dock = dock;
            _bay = order.Name;
            _revision = order.Revision;
            if (order.Cart.Count == 0) { Shops(); return; }
            _shop = order.Store;
            _cart = new Dictionary<string, int>(order.Cart);
            Catalog(DrawReview);
        }

        private void Catalog(Action draw, bool refresh = false) =>
            Fetch(new ManagerRequest { Kind = ManagerAction.Catalog, Shop = _shop }, draw, refresh);

        private void DrawReview()
        {
            var order = Job(_dock)!;
            Start(_bay + "  ·  " + _shop);
            var items = _menu.Listings;
            int capacity = _menu.Capacity;
            var problem = ManagerOrder.Quote(_cart, items, capacity, out var price, out var slots);
            var names = _cart.Select(c => $"{c.Value} × {(items.TryGetValue(c.Key, out var item) ? item.Name : c.Key)}");
            Note(string.Join("  ·  ", names), .555f, .883f);
            var total = Note("", .45f, .55f);
            var status = Note("", .31f, .45f);
            void RefreshReceipt()
            {
                var bay = Job(_dock)!;
                if (bay.Refill is { Count: > 0 } missing && capacity > 0)
                {
                    var wait = ManagerOrder.Quote(missing, items, capacity, out var refillPrice, out _);
                    total.text = wait ?? $"Next refill · {missing.Values.Sum(n => (long)n)} units · ${refillPrice:N2}";
                }
                else
                {
                    total.text = TotalText(capacity, slots, price);
                    if (capacity > 0 && problem != null && (!bay.Enabled || !bay.HasVan))
                        total.text += "\n" + problem;
                }
                status.text = bay.LastPaid > 0 ? $"{bay.Status}\nLast paid from bank · ${bay.LastPaid:N2}" : bay.Status;
            }
            RefreshReceipt();
            WatchShop(items, capacity, DrawReview, RefreshReceipt);
            Button("Edit items", () => Edit(0), 0, .212f, .485f, .302f, Teal);
            Button("Change shop", Shops, .515f, .212f, 1, .302f, Muted);
            Button(order.Enabled ? "Pause orders" : "Resume orders", () =>
            {
                if (order.Enabled) Submit(new ManagerRequest { Kind = ManagerAction.Pause, Dock = _dock, Revision = _revision });
                else Save();
            }, 0, .111f, .485f, .201f, order.Enabled ? Muted : Teal).interactable =
                order.Enabled || (capacity > 0 && problem == null);
            Button("Remove order", ConfirmRemoval, .515f, .111f, 1, .201f, Red);
            Button("‹  Bays", Sites, 0, .01f, 1, .1f, Muted);
        }

        private void ConfirmRemoval()
        {
            Start("Remove order?");
            Note(_bay + "  ·  " + _shop, .74f, .88f);
            Note("This clears the saved order and stops future purchases for this bay.", .57f, .73f);
            Note("You can still unload paid stock. Any payment already underway will finish.", .38f, .56f);
            // Keep confirmation away from the first tap in case of a double-click.
            Button("Cancel", DrawReview, 0, .22f, .42f, .35f, Muted);
            Button("Confirm removal", () => Submit(new ManagerRequest
            {
                Kind = ManagerAction.Remove, Dock = _dock, Revision = _revision
            }), .45f, .22f, 1, .35f, Red);
        }

        private void Shops() => Fetch(new ManagerRequest { Kind = ManagerAction.Shops }, () => DrawShops(0));

        private void DrawShops(int page)
        {
            Start(_bay + "  ·  Choose a shop");
            var shops = _menu.Shops;
            if (shops.Length == 0) Note("No unlocked delivery stock available.", .35f, .75f);
            int i = 0;
            foreach (var shop in shops.Skip(page * 5).Take(5))
            {
                float top = .866f - i++ * .143f;
                Button(shop, () =>
                {
                    _shop = shop;
                    _cart = new Dictionary<string, int>();
                    Catalog(() => Edit(0));
                }, .02f, top - .123f, .98f, top, Teal);
            }
            Pager(page, shops.Length, DrawShops, Sites);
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
            string cost = float.IsInfinity(price) ? "Check total" : $"Full order ${price:N2}";
            return $"{slots}/{capacity} slots  ·  {cost}";
        }

        private static bool Changed(Dictionary<string, ManagerOrder.Listing> items,
            Dictionary<string, ManagerOrder.Listing> current) =>
            items.Count != current.Count ||
            items.Any(row => !current.TryGetValue(row.Key, out var item) || !item.Equals(row.Value));

        private void WatchShop(Dictionary<string, ManagerOrder.Listing> items, int capacity, Action redraw, Action? update = null)
        {
            _live = () => Catalog(() =>
            {
                if (_menu.Capacity != capacity || Changed(items, _menu.Listings)) redraw();
                else update?.Invoke();
            }, refresh: true);
        }

        private void Edit(int page)
        {
            Start(_bay + "  ·  " + _shop);
            var listings = _menu.Listings;
            var items = _cart.Keys.Where(id => !listings.ContainsKey(id))
                .Concat(listings.Values.OrderBy(s => s.Name).Select(s => s.Id)).ToArray();
            page = Math.Min(page, Math.Max(0, (items.Length - 1) / 5));
            int capacity = _menu.Capacity;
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
                    "Only missing items are bought on refill.";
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
                        var live = GameBridge.IsHost ? ManagerSupply.Read(_shop).Listings : _menu.Listings;
                        int slots = GameBridge.IsHost ? ManagerVan.Capacity : _menu.Capacity;
                        int added = ManagerOrder.Addition(_cart, live, slots, id, delta);
                        if (added > 0) _cart[id] = current + added;
                        if (slots != capacity || Changed(listings, live))
                        {
                            _menu.Listings = live;
                            _menu.Capacity = slots;
                            Edit(page);
                            return;
                        }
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

        private void Save() => Submit(new ManagerRequest
        {
            Kind = ManagerAction.Save, Dock = _dock, Revision = _revision, Shop = _shop,
            Cart = new Dictionary<string, int>(_cart)
        });
    }
}
