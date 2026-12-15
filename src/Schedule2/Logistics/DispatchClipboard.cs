using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Schedule2.UI;
using Schedule2.Core.Logistics;
using S1API.Entities;
using S1API.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Logistics
{
    internal sealed class DispatchClipboard
    {
        private const string Employee = "ScheduleOne.Employees.Employee";
        private const string Management = "ScheduleOne.Management.ManagementInterface";
        private const string HandlerPanel = "ScheduleOne.UI.Management.PackagerConfigPanel";
        private const string PackagerBadge = "ScheduleOne.UI.Management.PackagerUIElement";
        private const string NativeText = "TMPro.TextMeshProUGUI";
        private static readonly Log Logger = new("Schedule2.Dispatch");
        private static readonly MethodInfo AddComponent = typeof(GameObject).GetMethods().Single(method =>
            method.Name == nameof(GameObject.AddComponent) && method.IsGenericMethodDefinition &&
            method.GetParameters().Length == 0);
        private static readonly Color Ink = new(.24f, .21f, .18f);
        private static readonly Color Muted = new(.37f, .33f, .28f);
        private static readonly Color Accent = new(.16f, .34f, .23f);
        private static readonly Color Warning = new(.56f, .24f, .12f);
        private static readonly Color Rule = new(.24f, .21f, .18f, .18f);
        private const int RowsPerPage = 4;
        private static DispatchClipboard? _instance;
        private static Component? _management;
        private static Component? _handlerPanel;
        private static Component? _lastPanel;
        private static LabClipboard? _lab;
        private readonly RectTransform _root;
        private readonly DispatchSaveData.DeliveryDriver? _driver;
        private readonly Component? _manager;
        private Component? _managerHome;
        private readonly Button? _buttonStyle;
        private readonly Graphic? _nativeLabel;
        private readonly List<GameObject> _hiddenRows = new();
        private RectTransform? _page;
        private Graphic? _status;
        private DispatchSaveData.Delivery? _shownJob;
        private Graphic? _loadCount;
        private int _shownRemaining;

        private DispatchClipboard(RectTransform root, DispatchSaveData.DeliveryDriver? driver, Component? manager,
            Button? style, Graphic? nativeLabel)
        {
            _root = root;
            _driver = driver;
            _manager = manager;
            _buttonStyle = style;
            _nativeLabel = nativeLabel;
        }

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            var management = GameBridge.GetGameType(Management);
            var labels = management == null ? null : AccessTools.Method(management, "UpdateMainLabels");
            if (labels != null)
                harmony.Patch(labels, postfix: new HarmonyMethod(typeof(DispatchClipboard), nameof(UpdateHeading)));
            var initialize = management == null ? null : AccessTools.Method(management, "InitializeConfigPanel");
            if (initialize != null)
                harmony.Patch(initialize, postfix: new HarmonyMethod(typeof(DispatchClipboard), nameof(CaptureManagement)));

            var canvas = GameBridge.GetGameType("ScheduleOne.UI.Management.ManagementWorldspaceCanvas");
            if (canvas != null) PotClipboard.Install(harmony, canvas);
            var prompt = canvas == null ? null : AccessTools.Method(canvas, "UpdateInputPrompt");
            if (prompt != null)
                harmony.Patch(prompt, postfix: new HarmonyMethod(typeof(DispatchClipboard), nameof(UpdatePrompt)));
        }

        private static void CaptureManagement(object __instance)
        {
            if (__instance is Component management) _management = management;
        }

        private static object? SingleSelection(object management)
        {
            using var selected = DispatchNative.Members(management, "Configurables").GetEnumerator();
            if (!selected.MoveNext()) return null;
            var candidate = selected.Current;
            return selected.MoveNext() ? null : candidate;
        }

        private static void Bind(Component management, Component panel, DispatchSaveData.DeliveryDriver? driver,
            Component? manager)
        {
            try
            {
                var routes = GameBridge.GetMember(panel, "RoutesUI") as Component;
                var nativeRect = routes != null ? routes.GetComponent<RectTransform>() : null;
                if (routes == null || nativeRect == null)
                {
                    Logger.Warning("The native clipboard panel has no Routes UI RectTransform.");
                    return;
                }
                var stations = GameBridge.GetMember(panel, "StationsUI") as Component;
                var nativeButton = GameBridge.ComponentsInHierarchy<Button>(routes.transform).FirstOrDefault();
                var nativeLabel = GameBridge.Hierarchy(routes.transform).Select(node =>
                    GameBridge.GetNativeComponent(node.gameObject, NativeText) as Graphic).FirstOrDefault(label => label != null);
                string role = manager != null ? "Manager" : "Delivery Driver";
                var root = Panel(nativeRect.parent, role + " assignments", Color.clear, 0f, 0f, 1f, 1f);
                var clipboard = new DispatchClipboard(root, driver, manager, nativeButton, nativeLabel);
                _instance = clipboard;
                root.SetSiblingIndex(nativeRect.GetSiblingIndex());
                var layout = root.gameObject.AddComponent<LayoutElement>();
                layout.minHeight = 285f;
                layout.preferredHeight = 335f;
                if (nativeRect.parent.GetComponent<LayoutGroup>() is { } group)
                {
                    // Layout groups rewrite anchors but may leave either dimension to the
                    // child. A stretched panel has zero sizeDelta on both axes.
                    float width = nativeRect.rect.width;
                    if (width <= 0f)
                        width = group.GetComponent<RectTransform>().rect.width - group.padding.horizontal;
                    if (width <= 0f) width = 400f;
                    root.anchorMin = root.anchorMax = Vector2.up;
                    root.sizeDelta = new Vector2(width, layout.preferredHeight);
                    layout.preferredWidth = width;
                    layout.flexibleWidth = 1f;
                }
                else
                {
                    root.anchorMin = nativeRect.anchorMin;
                    root.anchorMax = nativeRect.anchorMax;
                    root.offsetMin = nativeRect.offsetMin;
                    root.offsetMax = nativeRect.offsetMax;
                    var upper = stations != null ? stations.GetComponent<RectTransform>() : null;
                    if (upper != null && upper.parent == nativeRect.parent)
                        root.offsetMax = new Vector2(root.offsetMax.x, Mathf.Max(root.offsetMax.y, upper.offsetMax.y));
                    if (root.anchorMin.y == root.anchorMax.y && root.rect.height < layout.minHeight)
                        root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, layout.minHeight);
                }
                if (manager != null) clipboard.ShowManager();
                else clipboard.ShowDriver();
                clipboard.HideRow(routes.gameObject);
                if (stations != null) clipboard.HideRow(stations.gameObject);
                ReplaceHeading(management, role);
                Logger.Msg($"Opened the native {role} clipboard.");
            }
            catch (Exception error)
            {
                Clear();
                ClinicUI.ReportFailure("Employee clipboard", error);
            }
        }

        private static (DispatchSaveData.DeliveryDriver? Driver, Component? Manager) Selection(object management)
        {
            if (SingleSelection(management) is not { } candidate ||
                EmployeeComponent(candidate, Employee) is not { } worker) return default;
            string id = DispatchNative.ReadString(worker, "ID");
            if (id.Length == 0) return default;
            if (ManagerService.IsManager(id)) return (null, worker);
            return (DispatchSaveData.Drivers?.Find(d => d.Id == id), null);
        }

        private static Component? EmployeeComponent(object configurable, string employeeType)
        {
            object? employee = GameBridge.GetGameType(employeeType) is { } type ? DispatchNative.Cast(configurable, type) : null;
            if (employee == null && GameBridge.GetMember(configurable, "Transform") is Transform owner && owner != null)
                employee = GameBridge.GetNativeComponent(owner.gameObject, employeeType);
            return employee is Component npc && npc != null ? npc : null;
        }

        internal static string? EmployeeId(object configurable, string employeeType)
        {
            if (EmployeeComponent(configurable, employeeType) is not { } npc) return null;
            string id = DispatchNative.ReadString(npc, "ID");
            return string.IsNullOrEmpty(id) ? null : id;
        }

        private static string? CustomRole(object? candidate)
        {
            if (candidate == null || EmployeeId(candidate, Employee) is not { } id) return null;
            if (ManagerService.IsManager(id)) return "Manager";
            return DispatchSaveData.Drivers?.Exists(d => d.Id == id) == true ? "Delivery Driver" : null;
        }

        private static void UpdateHeading(object __instance)
        {
            try
            {
                CaptureManagement(__instance);
                if (CustomRole(SingleSelection(__instance)) is { } role) ReplaceHeading(__instance, role);
            }
            catch (Exception error) { ClinicUI.ReportFailure("Employee clipboard heading", error); }
        }

        private static void ReplaceHeading(object management, string role)
        {
            Transform? canvas = GameBridge.GetMember(management, "Canvas") switch
            {
                Component component => component.transform,
                GameObject gameObject => gameObject.transform,
                _ => (management as Component)?.transform
            };
            if (canvas != null) ReplaceLabel(canvas, "1x Handler", "1x " + role);
            if (GameBridge.GetMember(management, "EquippedClipboard") is Component clipboard && clipboard != null)
                ReplaceLabel(clipboard.transform, "1x Handler", "1x " + role);
        }

        private static void UpdatePrompt(object __instance)
        {
            try
            {
                if (!DispatchModule.Ready ||
                    GameBridge.GetMember(__instance, "_currentPromptMessage") is not string message ||
                    message != "Manage Handler") return;
                using var selected = DispatchNative.Members(__instance, "SelectedConfigurables").GetEnumerator();
                var candidate = selected.MoveNext() ? selected.Current : GameBridge.GetMember(__instance, "HoveredConfigurable");
                if (candidate == null || selected.MoveNext() || CustomRole(candidate) is not { } role) return;

                DispatchNative.Method(__instance, "SetCrosshairPromptMessage", 1)
                    ?.Invoke(__instance, new object[] { "Manage " + role });
                if (GameBridge.GetMember(candidate, "WorldspaceUI") is Component world && world != null &&
                    ReplaceLabel(world.transform, "Assigned Packaging Stations", role) &&
                    GameBridge.GetNativeComponent(world.gameObject, PackagerBadge) is { } badge)
                {
                    foreach (var station in DispatchNative.Members(badge, "StationRects").OfType<RectTransform>())
                        if (station != null) station.gameObject.SetActive(false);
                }
            }
            catch (Exception error) { ClinicUI.ReportFailure("Employee clipboard prompt", error); }
        }

        private static bool ReplaceLabel(Transform root, string original, string replacement)
        {
            bool changed = false;
            foreach (var node in GameBridge.Hierarchy(root))
            {
                var label = GameBridge.GetNativeComponent(node.gameObject, NativeText) as Component ??
                    node.GetComponent<Text>();
                if (label != null && Equals(GameBridge.GetMember(label, "text"), original))
                    changed |= DispatchNative.SetMember(label, "text", replacement);
            }
            return changed;
        }

        private void HideRow(GameObject row)
        {
            if (!row.activeSelf) return;
            _hiddenRows.Add(row);
            row.SetActive(false);
        }

        internal static void Clear()
        {
            _lab?.Clear();
            _lab = null;
            _handlerPanel = null;
            _lastPanel = null;
            Unbind();
        }

        private static void Unbind()
        {
            if (_instance is not { } current) return;
            _instance = null;
            if (current._root != null)
            {
                current._root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(current._root.gameObject);
            }
            foreach (var row in current._hiddenRows)
                if (row != null) row.SetActive(true);
        }

        internal static void Refresh()
        {
            try
            {
                if (!DispatchModule.Ready ||
                    DispatchNative.Manager(Management, ref _management) is not Component management || management == null ||
                    GameBridge.GetMember(management, "loadedPanel") is not Component loaded || loaded == null ||
                    !loaded.gameObject.activeInHierarchy)
                {
                    Clear();
                    return;
                }
                if (_lastPanel != loaded)
                {
                    Clear();
                    _lastPanel = loaded;
                    _handlerPanel = GameBridge.GetNativeComponent(loaded.gameObject, HandlerPanel) as Component;
                    if (_handlerPanel == null) _lab = LabClipboard.Find(management, loaded);
                }
                if (_lab != null) { _lab.Refresh(); return; }
                if (_handlerPanel == null)
                {
                    Unbind();
                    return;
                }
                // The game can reuse a Handler panel while changing its selection.
                var (driver, manager) = Selection(management);
                if (_instance?._driver != driver || _instance?._manager != manager ||
                    _instance != null && _instance._root == null)
                {
                    Unbind();
                    if (driver != null || manager != null) Bind(management, _handlerPanel, driver, manager);
                    return;
                }
                if (manager != null && _instance != null)
                {
                    if (_instance._managerHome != ManagerService.Home(manager)) _instance.ShowManager();
                    return;
                }
            }
            catch (Exception error)
            {
                Clear();
                ClinicUI.ReportFailure("Reading the employee clipboard selection", error);
                return;
            }
            if (_instance is not { } current || current._root == null || !current._root.gameObject.activeInHierarchy ||
                current._status == null || current._driver == null) return;
            if (current._shownJob != current._driver.Job)
            {
                current.ShowDriver();
                return;
            }
            if (current._shownJob is { } job && current._loadCount != null && job.Remaining != current._shownRemaining)
            {
                current._shownRemaining = job.Remaining;
                DispatchNative.SetMember(current._loadCount, "text", LoadCount(job));
            }
            if (!Equals(GameBridge.GetMember(current._status, "text"), current._driver.LastUpdate))
                DispatchNative.SetMember(current._status, "text", current._driver.LastUpdate);
        }

        private static string LoadCount(DispatchSaveData.Delivery job) => job.Remaining < job.Quantity
            ? $"{job.Remaining:N0} left\nof {job.Quantity:N0}" : $"×{job.Quantity:N0}";

        private void ShowManager(string message = "")
        {
            if (_manager == null || GameBridge.GetMember(_manager, "AssignedProperty") is not { } property) return;
            string code = DispatchNative.ReadString(property, "PropertyCode");
            string id = DispatchNative.ReadString(_manager, "ID");
            var page = Begin(DispatchNative.ReadString(_manager, "FullName", "Manager"), "Manager · $1,500 per day", null);
            _managerHome = ManagerService.Home(_manager);
            if (_managerHome == null && GameBridge.IsHost)
            {
                Button(page, "Assign locker", .06f, .55f, .94f, .74f, () =>
                {
                    var options = ManagerService.FreeLockers(code, id)
                        .Select(o => new Row(o.Label, "Assign to this Manager", _ =>
                            ShowManager(ManagerService.AssignLocker(code, id, o.Item)))).ToArray();
                    ShowList("Assign locker", "Free lockers, nearest first", options, () => ShowManager(),
                        empty: "Place a free locker at this property first.");
                }, primary: true);
            }
            else Label(page, _managerHome != null ? ManagerService.Floor(code, _managerHome) + "Locker assigned"
                : "Assign a locker in Dispatch → Managers.", 21, Ink, .06f, .55f, .94f, .74f, true);
            Label(page, message.Length > 0 ? message : "Leave daily wages in the locker.",
                18, Muted, .06f, .32f, .94f, .53f);
            Label(page, "Set bay orders in Phone → Dispatch → Managers.", 18, Ink, .06f, .06f, .94f, .30f);
        }

        private void ShowDriver()
        {
            if (_driver == null) return;
            var car = DispatchNative.AssignedVehicle(_driver.VehicleId);
            var page = Begin(DispatchModule.Name(_driver.Id), "", null);
            var job = _driver.Job;
            _shownJob = job;
            _loadCount = null;

            Label(page, "Vehicle", 20, Ink, .06f, .69f, .29f, .83f, true);
            Button(page, car != null ? VehicleName(car) : "Select vehicle", .31f, .69f, .94f, .83f,
                () => Vehicles(_driver), primary: car == null && job == null).interactable = GameBridge.IsHost && job == null;

            if (job != null)
            {
                // Match the cargo picker. A long product name should never push its
                // packaging or the rest of a partially unloaded order out of view.
                const string separator = " · ";
                int split = job.ItemName.IndexOf(separator, StringComparison.Ordinal);
                if (split > 0)
                {
                    Label(page, job.ItemName.Substring(0, split), 21, Ink, .06f, .558f, .665f, .676f, true);
                    Label(page, job.ItemName.Substring(split + separator.Length), 16, Muted, .06f, .48f, .665f, .558f);
                }
                else Label(page, job.ItemName, 21, Ink, .06f, .48f, .665f, .66f, true);
                _shownRemaining = job.Remaining;
                _loadCount = Label(page, LoadCount(job), 22, Accent, .67f, .48f, .94f, .66f, true, TextAnchor.MiddleRight);
            }
            else
                Label(page, car == null ? "Assign a vehicle first" : "No delivery assigned",
                    21, Ink, .06f, .48f, .94f, .66f, true);
            _status = Label(page, _driver.LastUpdate, 18, Muted, .06f, .23f, .94f, .48f);
            if (!GameBridge.IsHost)
            {
                Label(page, "The host manages deliveries.", 18, Muted, .06f, .05f, .94f, .20f, true);
                return;
            }
            if (job == null)
            {
                var previous = _driver.LastDelivery;
                Button(page, "Set delivery", .06f, .05f, previous == null ? .94f : .49f, .20f,
                    () => Pickup(_driver), primary: true).interactable = car != null;
                if (previous != null)
                    Button(page, "Repeat last", .51f, .05f, .94f, .20f, () =>
                        Review(_driver, previous.PickupId, previous.ItemId, previous.Variant, previous.DestinationId,
                            previous.DealerDelivery, ShowDriver, previous.Quantity)).interactable = car != null;
                return;
            }
            Button(page, "Cancel delivery", .06f, .05f, .94f, .20f, () =>
            {
                DispatchModule.Cancel(_driver);
                ShowDriver();
            }, ink: Warning);
        }

        private void Vehicles(DispatchSaveData.DeliveryDriver driver)
        {
            var origin = Player.Local?.Position ?? Vector3.zero;
            var entries = DispatchNative.Vehicles().OrderBy(car => (car.transform.position - origin).sqrMagnitude)
                .Select(car => new Row(VehicleName(car), VehicleDetail(car, origin), _ =>
                {
                    driver.LastUpdate = DispatchModule.AssignVehicle(driver, car);
                    ShowDriver();
                }, DispatchNative.ReadString(car, "GUID") == driver.VehicleId ? "Assigned" : "")).ToArray();
            ShowList("Vehicle", "Your vehicles, nearest first", entries, ShowDriver,
                empty: "Buy a van at Hyland Auto, then assign it here.");
        }

        private void Pickup(DispatchSaveData.DeliveryDriver driver, int pageIndex = 0)
        {
            ShowList("Pickup spot", "You or a Handler can load the vehicle here.", StopRows(driver,
                DispatchNative.LoadingStops(), (stop, page) => Stock(driver, stop, () => Pickup(driver, page))).ToArray(),
                ShowDriver, pageIndex, step: 1,
                empty: "You need a property with a loading spot.");
        }

        private void Stock(DispatchSaveData.DeliveryDriver driver, DispatchNative.Stop source, Action back, int pageIndex = 0)
        {
            var stock = DispatchNative.PropertyStock(source.Property);
            var van = DispatchNative.AssignedVehicle(driver.VehicleId);
            if (van != null && GameBridge.GetMember(van, "Storage") is { } trunk)
                stock = stock.Concat(DispatchNative.Stocks(trunk));
            var entries = stock.GroupBy(item => (item.Id, item.Variant))
                .OrderBy(group => group.First().Name)
                .Select(group =>
                {
                    var item = group.First();
                    int total = group.Sum(entry => entry.Quantity);
                    string detail = item.VariantName.Length > 0 ? item.VariantName : "In stock";
                    return new Row(item.ItemName, detail, page => Destination(driver, source, item,
                        () => Stock(driver, source, back, page)), $"×{total:N0}");
                }).ToArray();
            ShowList("Cargo", source.Name, entries, back, pageIndex, step: 2,
                empty: "Add stock at this property or in the van first.");
        }

        private void Destination(DispatchSaveData.DeliveryDriver driver, DispatchNative.Stop source,
            DispatchNative.Stock stock, Action back, int pageIndex = 0)
        {
            void ReturnTo(int page) => Destination(driver, source, stock, back, page);
            var entries = StopRows(driver, DispatchNative.LoadingStops().Where(stop => stop.Id != source.Id),
                (stop, page) => Review(driver, source.Id, stock.Id, stock.Variant, stop.Id, false,
                    () => ReturnTo(page))).ToList();
            if (DispatchNative.IsProduct(stock))
            {
                void Dealers(int page = 0)
                {
                    var dealers = DispatchNative.Dealers().Select(dealer => new Row(dealer.FullName, "Dealer",
                        index => Review(driver, source.Id, stock.Id, stock.Variant, dealer.ID, true,
                            () => Dealers(index)))).ToArray();
                    ShowList("Dealer", stock.Name, dealers, () => ReturnTo(0), page, step: 3,
                        empty: "No dealers are available.");
                }

                int count = DispatchNative.Dealers().Count();
                if (count > 0)
                    entries.Insert(0, new Row("Dealers", $"{count} available", _ => Dealers()));
            }
            ShowList("Drop-off", stock.Name, entries, back, pageIndex, step: 3,
                empty: "No other loading spots or eligible dealers are available.");
        }

        private static IEnumerable<Row> StopRows(DispatchSaveData.DeliveryDriver driver,
            IEnumerable<DispatchNative.Stop> stops, Action<DispatchNative.Stop, int> select) =>
            stops.OrderBy(stop => stop.Name).Select(stop => new Row(stop.Property.PropertyName, stop.BayName,
                page => select(stop, page), stop.IsBlocked(driver.VehicleId) ? "Occupied" : "", warning: true));

        // Enter this page from either the picker or the last completed run.
        // Resolve live objects again at confirmation. Stored orders contain IDs
        // only and can outlive a vehicle, trade slot, dealer or whole property.
        private void Review(DispatchSaveData.DeliveryDriver driver, string pickup, string itemId,
            string variant, string destination, bool dealer, Action back, int requested = 1, bool confirm = false)
        {
            if (driver.Job != null || !GameBridge.IsHost || string.IsNullOrEmpty(itemId)) { ShowDriver(); return; }
            void Wait(string message)
            {
                var empty = Begin("Check route", "", back);
                Label(empty, message, 20, Ink, .07f, .33f, .93f, .76f, alignment: TextAnchor.MiddleCenter);
                Button(empty, "Check again", .06f, .05f, .94f, .20f, () =>
                    Review(driver, pickup, itemId, variant, destination, dealer, back, requested), primary: true);
            }
            var stops = DispatchNative.LoadingStops(id => id == pickup || !dealer && id == destination).ToArray();
            var source = stops.FirstOrDefault(stop => stop.Id == pickup);
            string? name = dealer ? DispatchNative.Dealers().FirstOrDefault(d => d.ID == destination)?.FullName :
                stops.FirstOrDefault(stop => stop.Id == destination && stop.Id != pickup)?.Name;
            if (source == null || string.IsNullOrEmpty(name))
            {
                Wait("This route is no longer available. Choose a new pickup or drop-off.");
                return;
            }
            if (DispatchNative.AssignedVehicle(driver.VehicleId) is not { } vehicle ||
                GameBridge.GetMember(vehicle, "Storage") is not { } trunk)
            {
                Wait("The assigned vehicle is unavailable. Select another vehicle.");
                return;
            }
            DispatchNative.Stock? stock = null;
            int CountStock(IEnumerable<DispatchNative.Stock> rows)
            {
                int sum = 0;
                foreach (var row in rows)
                {
                    if (row.Variant != variant) continue;
                    stock ??= row;
                    sum = checked(sum + row.Quantity);
                }
                return sum;
            }
            int loaded = CountStock(DispatchNative.Stocks(trunk, requiredId: itemId));
            int total = loaded + CountStock(DispatchNative.PropertyStock(source.Property, itemId));
            if (stock == null || dealer && !DispatchNative.IsProduct(stock))
            {
                Wait($"No matching cargo. Check the product, quality and packaging at {source.Name} or in the van.");
                return;
            }
            int available = LoadPlan.Limit(total, loaded, DispatchNative.FreeSpace(trunk, stock));
            if (available < 1)
            {
                Wait($"No room for {stock.Name}. Clear space in the vehicle first.");
                return;
            }
            if (confirm && requested > 0 && requested <= available)
            {
                driver.LastUpdate = DispatchModule.Schedule(driver, source, stock, destination, dealer, requested);
                ShowDriver();
                return;
            }
            int count = Mathf.Clamp(requested, 1, available);
            var page = Begin("Confirm run", $"{source.Name} → {name}", back, step: 4);
            bool hasVariant = stock.VariantName.Length > 0;
            Label(page, stock.ItemName, 21, Ink, .06f, hasVariant ? .673f : .61f, .94f, .78f, true);
            if (hasVariant)
                Label(page, stock.VariantName, 17, Muted, .06f, .605f, .94f, .673f);
            var quantity = Label(page, "", 25, Ink, .26f, .47f, .74f, .60f, true, TextAnchor.MiddleCenter);
            var hint = Label(page, "", 16, requested > available ? Warning : Muted, .06f, .19f, .94f, .32f);
            int halfCount = Math.Max(1, available / 2);
            Button? minus = null, plus = null, half = null, all = null;
            minus = Button(page, "−", .06f, .47f, .25f, .60f, () => SetCount(count - 1));
            plus = Button(page, "+", .75f, .47f, .94f, .60f, () => SetCount(count + 1));
            half = Button(page, "Half", .06f, .33f, .485f, .45f, () => SetCount(halfCount));
            all = Button(page, "All", .515f, .33f, .94f, .45f, () => SetCount(available));
            SetCount(count);
            Button(page, "Dispatch driver", .06f, .04f, .94f, .18f, () =>
                Review(driver, pickup, itemId, variant, destination, dealer, back, count, confirm: true), primary: true);

            void SetCount(int value)
            {
                count = Mathf.Clamp(value, 1, available);
                DispatchNative.SetMember(quantity, "text", $"{count:N0} / {available:N0}");
                string limit = requested > available ? $"Only {available:N0} of {requested:N0} available. " :
                    available < total ? $"Van limit {available:N0}. " : "";
                string detail = loaded >= count ? $"{loaded:N0} aboard. Close the trunk to leave." :
                    loaded > 0 ? $"{loaded:N0} aboard. Load {count - loaded:N0} more, then close the trunk." :
                    $"Load {count:N0} and close the trunk to leave.";
                DispatchNative.SetMember(hint, "text", limit + detail);
                if (minus != null) minus.interactable = count > 1;
                if (plus != null) plus.interactable = count < available;
                if (half != null) half.interactable = count != halfCount;
                if (all != null) all.interactable = count != available;
            }
        }

        private void ShowList(string title, string subtitle, IReadOnlyList<Row> rows, Action? back, int pageIndex = 0,
            int step = 0, string? empty = null)
        {
            var page = Begin(title, subtitle, back, step);
            // Back rebuilds the previous list so inventory and occupied bays stay current.
            pageIndex = Mathf.Clamp(pageIndex, 0, Math.Max(0, (rows.Count - 1) / RowsPerPage));
            int offset = pageIndex * RowsPerPage;
            int length = Math.Min(RowsPerPage, rows.Count - offset);
            if (length == 0 && !string.IsNullOrEmpty(empty))
                Label(page, empty!, 20, Muted, .075f, .37f, .925f, .73f, alignment: TextAnchor.MiddleCenter);

            for (int index = 0; index < length; index++)
            {
                var row = rows[offset + index];
                float top = .78f - .16f * index;
                var button = Button(page, "", .06f, top - .148f, .94f, top, () => row.Select(pageIndex));
                var rect = button.GetComponent<RectTransform>();
                float edge = row.Tag.Length switch { 0 => .96f, <= 5 => .775f, _ => .695f };
                // Leave room for a second line of cargo text on narrow clipboards.
                float split = step == 2 && rect.rect.width < 320f ? .385f : .46f;
                Label(rect, row.Title, 21, Ink, .04f, split, edge, .97f, true);
                Label(rect, row.Detail, 17, Muted, .04f, .03f, .96f, split);
                if (row.Tag.Length > 0)
                    Label(rect, row.Tag, 18, row.Warning ? Warning : Accent, edge + .01f, split, .96f, .97f,
                        true, TextAnchor.MiddleRight);
            }

            if (rows.Count > RowsPerPage)
            {
                void ChangePage(int next) => ShowList(title, subtitle, rows, back, next, step, empty);
                Button(page, "Prev", .06f, .027f, .30f, .13f, () => ChangePage(pageIndex - 1)).interactable = pageIndex > 0;
                Button(page, "Next", .70f, .027f, .94f, .13f, () => ChangePage(pageIndex + 1)).interactable =
                    offset + length < rows.Count;
                Label(page, $"{offset + 1}–{offset + length} of {rows.Count}", 17, Muted, .31f, .027f, .69f, .13f,
                    alignment: TextAnchor.MiddleCenter);
            }
        }

        private RectTransform Begin(string title, string subtitle, Action? back, int step = 0)
        {
            if (_page != null)
            {
                _page.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(_page.gameObject);
            }
            _status = null;
            _page = Panel(_root, title, Color.clear, 0, 0, 1, 1);
            Label(_page, title, 24, Ink, back == null ? .06f : .31f, .895f, step == 0 ? .94f : .77f, .998f, true);
            if (back != null) Button(_page, "Back", .06f, .895f, .28f, .998f, back);
            if (step > 0) Label(_page, $"{step} / 4", 17, Muted, .78f, .895f, .94f, .998f, true, TextAnchor.MiddleRight);
            if (subtitle.Length > 0) Label(_page, subtitle, 17, Muted, .06f, .786f, .94f, .891f);
            else Panel(_page, "Rule", Rule, .06f, .865f, .94f, .871f);
            return _page;
        }

        private static RectTransform Panel(Transform parent, string name, Color color, float x, float y, float right, float top)
        {
            var rect = ClinicUI.Panel(name, parent, color);
            ClinicUI.Stretch(rect, new Vector2(x, y), new Vector2(right, top));
            return rect;
        }

        private Graphic Label(Transform parent, string content, int size, Color color, float x, float y, float right,
            float top, bool bold = false, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            Graphic label;
            if (_nativeLabel != null && GameBridge.GetMember(_nativeLabel, "font") is { } font)
            {
                var obj = new GameObject("Clipboard text") { layer = parent.gameObject.layer };
                var rect = obj.AddComponent<RectTransform>();
                rect.SetParent(parent, false);
                var text = (Graphic)AddComponent.MakeGenericMethod(_nativeLabel.GetType()).Invoke(obj, null)!;
                DispatchNative.SetMember(text, "font", font);
                if (GameBridge.GetMember(_nativeLabel, "fontSharedMaterial") is { } material)
                    DispatchNative.SetMember(text, "fontSharedMaterial", material);
                DispatchNative.SetMember(text, "enableAutoSizing", true);
                DispatchNative.SetMember(text, "richText", false);
                DispatchNative.SetMember(text, "fontSizeMin", Mathf.Max(12f, size * .58f));
                DispatchNative.SetMember(text, "fontSizeMax", (float)size);
                if (GameBridge.GetMember(text, "alignment") is Enum currentAlignment)
                    DispatchNative.SetMember(text, "alignment", Enum.Parse(currentAlignment.GetType(),
                        alignment == TextAnchor.MiddleCenter ? "Center" : alignment == TextAnchor.MiddleRight ? "Right" : "Left"));
                if (GameBridge.GetMember(text, "overflowMode") is Enum overflow &&
                    Enum.TryParse(overflow.GetType(), "Ellipsis", false, out var ellipsis))
                    DispatchNative.SetMember(text, "overflowMode", ellipsis!);
                if (bold && GameBridge.GetMember(text, "fontStyle") is Enum currentStyle)
                    DispatchNative.SetMember(text, "fontStyle", Enum.Parse(currentStyle.GetType(), "Bold"));
                text.color = color;
                text.raycastTarget = false;
                DispatchNative.SetMember(text, "text", content);
                label = text;
            }
            else
            {
                var text = ClinicUI.Label("Clipboard text", parent, content, size, color, alignment);
                text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
                text.supportRichText = false;
                ClinicUI.Fit(text, Math.Max(12, size * 3 / 5));
                label = text;
            }
            ClinicUI.Stretch(label.rectTransform, new Vector2(x, y), new Vector2(right, top));
            return label;
        }

        private Button Button(Transform parent, string content, float x, float y, float right, float top,
            Action action, bool primary = false, Color? ink = null)
        {
            var rect = ClinicUI.Panel(content.Length > 0 ? content : "Clipboard row", parent,
                primary ? Accent : new Color(Ink.r, Ink.g, Ink.b, .30f), blocksRaycasts: true);
            var button = rect.gameObject.AddComponent<Button>();
            var image = rect.GetComponent<Image>();
            button.targetGraphic = image;
            if (_buttonStyle?.targetGraphic is Image native)
            {
                image.sprite = native.sprite;
                image.type = native.type;
            }
            var colors = button.colors;
            colors.normalColor = primary ? Color.white : new Color(1, 1, 1, .37f);
            colors.highlightedColor = primary ? new Color(.83f, .90f, .82f) : new Color(.84f, 1, .84f, .75f);
            colors.pressedColor = primary ? new Color(.68f, .77f, .68f) : Color.white;
            colors.disabledColor = new Color(1, 1, 1, primary ? .65f : .13f);
            colors.fadeDuration = .07f;
            button.colors = colors;
            ClinicUI.Stretch(rect, new Vector2(x, y), new Vector2(right, top));
            if (content.Length > 0)
                Label(rect, content, rect.rect.width < 155 && content.Length > 9 ? 17 : primary ? 22 : 20,
                    ink ?? (primary ? Color.white : Ink),
                    .05f, 0f, .95f, 1f, primary, TextAnchor.MiddleCenter);
            GameBridge.OnButtonClick(button, () =>
            {
                if (_instance != this) return;
                // A click can land between selection changes and the next periodic refresh.
                if (_management == null) return;
                var (driver, manager) = Selection(_management);
                if (driver != _driver || manager != _manager) { Refresh(); return; }
                action();
            });
            return button;
        }

        private static string VehicleName(Component car) =>
            DispatchNative.ReadString(car, "VehicleName", DispatchNative.ReadString(car, "Name", "Vehicle"));

        private static string VehicleDetail(Component car, Vector3 origin)
        {
            string color = DispatchNative.ReadString(car, "OwnedColor");
            string label = color.Length > 0 ? color + " · " : "";
            return $"{label}{Vector3.Distance(origin, car.transform.position):0} m away";
        }

        private readonly struct Row
        {
            internal Row(string title, string detail, Action<int> select, string tag = "", bool warning = false)
            {
                Title = title;
                Detail = detail;
                Select = select;
                Tag = tag;
                Warning = warning;
            }
            internal string Title { get; }
            internal string Detail { get; }
            internal Action<int> Select { get; }
            internal string Tag { get; }
            internal bool Warning { get; }
        }
    }
}
