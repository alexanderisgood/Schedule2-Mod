using System;
using System.Linq;
using S1API.PhoneApp;
using Schedule2.Core.Logistics;
using Schedule2.UI;
using Schedule2.Properties;
using UnityEngine;
using UnityEngine.UI;
using static Schedule2.Logistics.DispatchUI;

namespace Schedule2.Logistics
{
    public sealed class DispatchPhoneApp : PhoneApp
    {
        private const int Rows = 5, CrewRows = 4;
        private enum Screen { Drivers, Pool, Crew, Managers }
        private ManagerPanel? _managers;
        private static DispatchPhoneApp? _instance;
        private static Sprite? _icon;
        protected override string AppName => "Schedule2Dispatch";
        protected override string AppTitle => "Dispatch";
        protected override string IconLabel => "Dispatch";
        protected override string IconFileName => "";
        protected override EOrientation Orientation => EOrientation.Vertical;
        protected override Sprite IconSprite => _icon == null || _icon.texture == null ? _icon = MakeIcon() : _icon;

        private RectTransform _root = null!, _list = null!, _pool = null!, _trip = null!, _underline = null!;
        private readonly DriverRow[] _drivers = new DriverRow[Rows];
        private readonly BayTile[] _bays = new BayTile[GarageLayout.BaysPerFloor];
        private readonly Button[] _floors = new Button[GarageLayout.Floors];
        private int _poolFloor = 1;
        private Text _summary = null!, _empty = null!, _pages = null!, _lift = null!, _driver = null!,
            _vehicle = null!, _from = null!, _to = null!, _cargo = null!, _info = null!, _amount = null!;
        private Button _prev = null!, _next = null!;
        private RectTransform _fill = null!;
        private DispatchBoard? _data;
        private string? _selected;
        private Screen _view;
        private bool _open, _issues;
        private int _crewPage;
        private RectTransform _crew = null!;
        private readonly StaffRow[] _staff = new StaffRow[CrewRows];
        private Button _before = null!, _after = null!;
        private Text _capacity = null!, _filter = null!, _staffPages = null!;
        private int _page;
        private float _refresh;
        private LabJobEditor? _lab;

        protected override void OnCreatedUI(GameObject container)
        {
            try
            {
                _root = Box(container.transform, "Dispatch", Mist, 0, 0, 1, 1);
                var head = Box(_root, "Header", Ink, 0, .795f, 1, 1);
                Label(head, "Dispatch", 38, Color.white, .055f, .48f, .52f, .94f, true);
                _summary = Label(head, "", 19, Yellow, .53f, .48f, .945f, .94f, true, TextAnchor.MiddleRight);
                Control(head, "Drivers", () => Tab(Screen.Drivers), 0, .04f, .25f, .48f, Ink);
                Control(head, "Motor pool", () => Tab(Screen.Pool), .25f, .04f, .5f, .48f, Ink);
                Control(head, "Crew", () => Tab(Screen.Crew), .5f, .04f, .75f, .48f, Ink);
                Control(head, "Managers", () => Tab(Screen.Managers), .75f, .04f, 1f, .48f, Ink);
                _underline = Box(head, "Selected tab", Yellow, .04f, 0, .46f, .035f);

                _list = Box(_root, "Drivers", Color.clear, .04f, .018f, .96f, .772f);
                for (int i = 0; i < Rows; i++) _drivers[i] = new DriverRow(_list, i, Select);
                _prev = Control(_list, "Previous", () => Turn(-1), 0, 0, .35f, .098f, Teal);
                _next = Control(_list, "Next", () => Turn(1), .65f, 0, 1, .098f, Teal);
                _pages = Label(_list, "", 22, Ink, .36f, 0, .64f, .098f, true, TextAnchor.MiddleCenter);

                _pool = Box(_root, "Motor pool", Color.clear, .035f, .02f, .965f, .775f);
                _lift = Label(_pool, "", 23, Ink, .01f, .91f, .99f, .998f, true, TextAnchor.MiddleCenter);
                for (int i = 0; i < _floors.Length; i++)
                {
                    int floor = i + 1;
                    float x = i * .34f;
                    _floors[i] = Control(_pool, $"B{floor}", () => { _poolFloor = floor; Draw(); },
                        x, .811f, x + .32f, .90f, Muted);
                }
                for (int i = 0; i < _bays.Length; i++) _bays[i] = new BayTile(_pool, i);
                BuildTrip();
                BuildCrew();
                _empty = Label(_root, "", 24, Muted, .1f, .17f, .9f, .65f, false, TextAnchor.MiddleCenter);
                _empty.horizontalOverflow = HorizontalWrapMode.Wrap;
                _managers = new ManagerPanel(_root);
                _instance = this;
            }
            catch (Exception ex)
            {
                if (_root != null) UnityEngine.Object.Destroy(_root.gameObject);
                ClinicUI.ReportFailure("Building Dispatch", ex);
            }
        }

        private void BuildCrew()
        {
            _crew = Box(_root, "Crew", Color.clear, .04f, .018f, .96f, .78f);
            _capacity = Label(_crew, "", 21, Ink, .008f, .895f, .55f, .992f, true);
            var filter = ClinicUI.ClinicButton("Filter crew", _crew, "Needs help", 20,
                () => { _issues = !_issues; _crewPage = 0; Draw(); }, out _filter, Teal, Color.white);
            Place(filter.GetComponent<RectTransform>(), .56f, .9f, 1, .982f);
            for (int i = 0; i < CrewRows; i++) _staff[i] = new StaffRow(_crew, i, OpenLab);
            _before = Control(_crew, "Previous", () => { _crewPage--; Draw(); }, 0, 0, .35f, .091f, Teal);
            _after = Control(_crew, "Next", () => { _crewPage++; Draw(); }, .65f, 0, 1, .091f, Teal);
            _staffPages = Label(_crew, "", 22, Ink, .36f, 0, .64f, .091f, true, TextAnchor.MiddleCenter);
        }

        private void OpenLab(string id)
        {
            bool Selected() => ReferenceEquals(_instance, this) && _view == Screen.Crew && IsOpen();
            if (!Selected()) return;
            CloseLab();
            _crew.gameObject.SetActive(false);
            _empty.text = "";
            _summary.text = "Lab jobs";
            _lab = new LabJobEditor(_root, id, Selected, () => Tab(Screen.Crew));
            _lab.ShowJobs();
        }

        private void CloseLab()
        {
            _lab?.Close();
            _lab = null;
        }

        private void DrawCrew(DispatchBoard board)
        {
            var staff = board.Crew;
            int issues = staff.Count(m => m.NeedsHelp());
            _summary.text = issues == 0 ? $"{staff.Length} staff" : issues == 1 ? "1 needs help" : $"{issues} need help";
            _capacity.text = board.Lift.Length == 0 ? $"All sites · {staff.Length}" :
                $"Bunker · {staff.Count(m => m.Bunker)} / {BunkerProperty.EmployeeCapacity}";
            _filter.text = _issues ? "All staff" : "Needs help";
            if (_issues) staff = staff.Where(m => m.NeedsHelp()).ToArray();
            int pages = Math.Max(1, (staff.Length + CrewRows - 1) / CrewRows);
            _crewPage = Math.Clamp(_crewPage, 0, pages - 1);
            _before.interactable = _crewPage > 0;
            _after.interactable = _crewPage + 1 < pages;
            _staffPages.text = staff.Length == 0 ? "" : $"{_crewPage + 1} / {pages}";
            if (staff.Length == 0) _empty.text = _issues ? "No issues reported." : "Hire employees through Manny to see your crew here.";
            for (int i = 0; i < CrewRows; i++)
            {
                int index = _crewPage * CrewRows + i;
                _staff[i].Show(index < staff.Length ? staff[index] : null);
            }
        }

        private sealed class StaffRow
        {
            private readonly RectTransform _root;
            private readonly Text _name, _status, _site, _note;
            private readonly Button _button;
            private string? _key;
            internal StaffRow(Transform parent, int index, Action<string> manage)
            {
                float top = .877f - index * .192f;
                _root = Box(parent, "Employee", Color.white, 0, top - .178f, 1, top);
                ClinicUI.Round(_root.GetComponent<Image>());
                _button = _root.gameObject.AddComponent<Button>();
                _button.targetGraphic = _root.GetComponent<Image>();
                GameBridge.OnButtonClick(_button, () => { if (_key != null) manage(_key); });
                _name = Label(_root, "", 24, Ink, .04f, .635f, .65f, .976f, true);
                _status = Label(_root, "", 19, Teal, .65f, .635f, .96f, .976f, true, TextAnchor.MiddleRight);
                _site = Label(_root, "", 19, Muted, .04f, .424f, .96f, .673f);
                _note = Label(_root, "", 18, Ink, .04f, .02f, .96f, .42f);
                _note.horizontalOverflow = HorizontalWrapMode.Wrap;
            }

            internal void Show(DispatchBoard.Staff? person)
            {
                _root.gameObject.SetActive(person != null);
                if (person == null) return;
                _key = person.ChemistId;
                _button.enabled = _button.targetGraphic.raycastTarget = !string.IsNullOrEmpty(_key);
                _name.text = person.Name;
                _site.text = $"{person.Role}  ·  {person.Site}" + (_button.enabled ? "    Lab jobs ›" : "");
                _site.color = _button.enabled ? Teal : Muted;
                _status.text = person.Unpaid ? "Unpaid" : person.Issue ? "Needs help" : "On staff";
                _status.color = person.NeedsHelp() ? Red : Teal;
                _note.text = person.Note;
            }
        }

        private void BuildTrip()
        {
            _trip = Box(_root, "Run", Color.clear, .04f, .02f, .96f, .775f);
            _driver = Label(_trip, "", 29, Ink, .02f, .90f, .98f, 1, true);
            _vehicle = Label(_trip, "", 21, Muted, .02f, .837f, .98f, .912f);
            var route = Box(_trip, "Route", Color.white, 0, .299f, 1, .806f);
            ClinicUI.Round(route.GetComponent<Image>());
            Label(route, "PICKUP", 17, Muted, .05f, .855f, .96f, .99f, true);
            _from = Label(route, "", 22, Ink, .05f, .694f, .95f, .86f, true);
            Label(route, "DROP-OFF", 17, Muted, .05f, .56f, .96f, .70f, true);
            _to = Label(route, "", 22, Ink, .05f, .41f, .95f, .575f, true);
            Box(route, "Divider", Mist, .05f, .387f, .95f, .397f);
            _cargo = Label(route, "", 22, Ink, .05f, .221f, .95f, .375f, true);
            _amount = Label(route, "", 19, Teal, .05f, .092f, .95f, .23f, true);
            var track = Box(route, "Cargo", Mist, .05f, .052f, .95f, .088f);
            _fill = Box(track, "Progress", Teal, 0, 0, 0, 1);
            _info = Label(_trip, "", 22, Ink, .025f, .113f, .975f, .29f);
            _info.horizontalOverflow = HorizontalWrapMode.Wrap;
            Control(_trip, "‹  All drivers", () => Tab(Screen.Drivers), 0, 0, 1, .102f, Teal);
        }

        protected override void OnDestroyed()
        {
            CloseLab();
            _managers?.Show(false);
            if (ReferenceEquals(_instance, this)) _instance = null;
            base.OnDestroyed();
        }

        internal static void Reset()
        {
            if (_instance is not { } app) return;
            app.CloseLab();
            app._managers?.Show(false);
            app._open = app._issues = false;
            app._crewPage = 0;
            app._view = Screen.Drivers;
            app._selected = null;
            app._data = null;
            app._page = 0;
            app._refresh = 0;
        }

        internal static void Tick()
        {
            if (_instance is not { } app) return;
            bool closed = Market.MarketMessages.PhoneClosed;
            if (closed && !app._open && app._lab == null) return;
            if (!closed && (Time.unscaledTime < app._refresh || app._root == null)) return;
            try
            {
                if (closed || !DispatchModule.Ready || !app.IsOpen())
                {
                    if (app._open || app._lab != null)
                    {
                        app.CloseLab();
                        app._managers?.Show(false);
                        app._open = false;
                        app._refresh = 0;
                    }
                    return;
                }
                app._refresh = Time.unscaledTime + .4f;
                if (app._lab != null) { app._lab.Refresh(); return; }
                if (app._open && app._view == Screen.Managers) { app._managers?.Refresh(); return; }
                var data = DispatchFeed.View();
                if (!app._open || !ReferenceEquals(data, app._data))
                {
                    bool redraw = !app._open || app.Changed(data);
                    app._data = data;
                    if (redraw) app.Draw();
                    app._open = true;
                }
            }
            catch (Exception ex)
            {
                app._open = false;
                app._refresh = Time.unscaledTime + 3;
                ClinicUI.ReportFailure("Reading Dispatch", ex);
            }
        }

        // The snapshot can change on another tab. Keep it for the next click
        // without rewriting unchanged Unity controls on the current tab.
        private bool Changed(DispatchBoard? next)
        {
            if (_data == null || next == null) return true;
            if (_view == Screen.Pool)
                return _data.Lift != next.Lift || !Same(_data.Bays, next.Bays, static (a, b) =>
                    a.Number == b.Number && a.Name == b.Name && a.State == b.State &&
                    a.Driver == b.Driver && a.Vehicle == b.Vehicle);
            if (_view == Screen.Crew)
                return (_data.Lift.Length == 0) != (next.Lift.Length == 0) ||
                    !Same(_data.Crew, next.Crew, static (a, b) =>
                        a.Name == b.Name && a.Role == b.Role && a.Site == b.Site && a.Note == b.Note &&
                        a.Issue == b.Issue && a.Unpaid == b.Unpaid && a.Bunker == b.Bunker &&
                        a.ChemistId == b.ChemistId);
            return !Same(_data.Drivers, next.Drivers, static (a, b) =>
                a.Key == b.Key && a.Driver == b.Driver && a.Vehicle == b.Vehicle && a.Stage == b.Stage &&
                a.Pickup == b.Pickup && a.Drop == b.Drop && a.Cargo == b.Cargo && a.Status == b.Status &&
                a.Quantity == b.Quantity && a.Aboard == b.Aboard && a.Delivered == b.Delivered);
        }

        private static bool Same<T>(T[] previous, T[] next, Func<T, T, bool> equal)
        {
            if (previous.Length != next.Length) return false;
            for (int i = 0; i < next.Length; i++)
                if (!equal(previous[i], next[i])) return false;
            return true;
        }

        private void Tab(Screen view) { CloseLab(); _view = view; _selected = null; Draw(); }
        private void Turn(int delta) { _page += delta; Draw(); }
        private void Select(string key) { _selected = key; Draw(); }

        private void Draw()
        {
            if (_lab != null && _view == Screen.Crew)
            {
                _lab.Refresh();
                return;
            }
            CloseLab();
            bool garage = _view == Screen.Pool;
            bool driversTab = _view == Screen.Drivers;
            float left = (int)_view * .25f;
            Place(_underline, left + .015f, 0, left + .235f, .035f);
            _crew.gameObject.SetActive(_view == Screen.Crew && _data != null);
            // Leave visible controls active across a refresh so a pointer-down
            // just before a co-op update can still release on the same button.
            var selected = driversTab && _selected != null && _data != null
                ? Array.Find(_data.Drivers, d => d.Key == _selected) : null;
            _pool.gameObject.SetActive(garage && _data?.Bays.Length > 0);
            _list.gameObject.SetActive(driversTab && selected == null && _data?.Drivers.Length > 0);
            _trip.gameObject.SetActive(selected != null);
            _empty.text = "";
            _managers?.Show(_view == Screen.Managers);
            if (_view == Screen.Managers) { _summary.text = "Purchasing"; return; }
            if (_data == null)
            {
                _summary.text = "";
                _empty.text = "Waiting for dispatch…";
                return;
            }
            if (_view == Screen.Crew) { DrawCrew(_data); return; }
            if (garage)
            {
                var bays = _data.Bays;
                _summary.text = bays.Length == 0 ? "" : $"{bays.Count(b => b.State == BayState.Free)} of {bays.Length} free";
                if (bays.Length == 0) { _empty.text = "The motor pool opens when you own the Sublevel Bunker."; return; }
                _lift.text = "Vehicle lift  ·  " + _data.Lift;
                for (int i = 0; i < _floors.Length; i++)
                    _floors[i].targetGraphic.color = i + 1 == _poolFloor ? Teal : Muted;
                int first = GarageLayout.FirstBay(_poolFloor);
                for (int i = 0; i < _bays.Length; i++) _bays[i].Show(Array.Find(bays, b => b.Number == first + i));
                return;
            }
            var drivers = _data.Drivers;
            _summary.text = $"{drivers.Count(d => d.Quantity > 0)} of {drivers.Length} on a run";
            if (drivers.Length == 0) { _empty.text = "Hire a Delivery Driver through Manny, then assign a vehicle and route on the clipboard."; return; }
            if (selected != null)
            {
                ShowTrip(selected);
                return;
            }
            _selected = null;
            int pages = (drivers.Length + Rows - 1) / Rows;
            _page = Math.Clamp(_page, 0, pages - 1);
            for (int i = 0; i < Rows; i++)
            {
                int index = _page * Rows + i;
                _drivers[i].Show(index < drivers.Length ? drivers[index] : null);
            }
            _prev.interactable = _page > 0;
            _next.interactable = _page + 1 < pages;
            _pages.text = $"{_page + 1} / {pages}";
        }

        private void ShowTrip(DispatchBoard.Run run)
        {
            _driver.text = run.Driver;
            _vehicle.text = $"{run.Caption()}  ·  " + (run.Vehicle.Length == 0 ? "No vehicle assigned" : run.Vehicle);
            _from.text = run.Pickup.Length == 0 ? "—" : run.Pickup;
            _to.text = run.Drop.Length == 0 ? "—" : run.Drop;
            _cargo.text = run.Quantity > 0 ? run.Cargo : "No active delivery";
            _amount.text = run.Quantity > 0 ? $"{run.Aboard} aboard   ·   {run.Delivered} of {run.Quantity} delivered" : "";
            float progress = run.Quantity > 0 ? (float)run.Progress() / run.Quantity : 0;
            _fill.anchorMax = new Vector2(progress, 1);
            _info.text = run.Status.Length != 0 ? run.Status : "Use the clipboard to set a delivery.";
        }

        private sealed class DriverRow
        {
            private readonly RectTransform _root;
            private readonly Text _name, _stage, _detail;
            private string _key = "";
            internal DriverRow(Transform parent, int index, Action<string> click)
            {
                float top = 1 - index * .176f;
                var button = ClinicUI.ClinicButton("Driver", parent, "", 20, () => click(_key), out _, Color.white);
                _root = button.GetComponent<RectTransform>();
                Place(_root, 0, top - .158f, 1, top);
                _name = Label(_root, "", 25, Ink, .045f, .455f, .62f, .94f, true);
                _stage = Label(_root, "", 20, Teal, .63f, .455f, .955f, .94f, true, TextAnchor.MiddleRight);
                _detail = Label(_root, "", 20, Muted, .045f, .06f, .96f, .49f);
            }

            internal void Show(DispatchBoard.Run? run)
            {
                _root.gameObject.SetActive(run != null);
                if (run == null) return;
                _key = run.Key;
                _name.text = run.Driver;
                _stage.text = run.Caption();
                _stage.color = run.Stage is RunStage.Wages or RunStage.MissingVehicle ? Red : Teal;
                _detail.text = run.Quantity == 0 ? (run.Vehicle.Length == 0 ? "Assign a vehicle" : run.Vehicle) :
                    $"{run.Progress()}/{run.Quantity}  ·  {(run.AtDrop ? "Delivered" : "Aboard")}  ·  " +
                    (run.Stage is RunStage.Load or RunStage.Pickup ? run.Pickup : run.Drop);
            }
        }

        private sealed class BayTile
        {
            private readonly RectTransform _root;
            private readonly Text _tag, _title, _detail;
            private readonly Image _bar;

            internal BayTile(Transform parent, int index)
            {
                float top = .795f - index / 2 * .199f;
                float left = index % 2 == 0 ? 0 : .513f;
                _root = Box(parent, "Bay", Color.white, left, top - .18f, left + .487f, top);
                ClinicUI.Round(_root.GetComponent<Image>());
                _bar = Box(_root, "Signal", Teal, .045f, .665f, .084f, .895f).GetComponent<Image>();
                _tag = Label(_root, "", 19, Teal, .115f, .62f, .97f, .96f, true);
                _title = Label(_root, "", 23, Ink, .045f, .306f, .96f, .657f, true);
                _detail = Label(_root, "", 18, Muted, .045f, .04f, .96f, .335f);
            }

            internal void Show(DispatchBoard.Bay? bay)
            {
                _root.gameObject.SetActive(bay != null);
                if (bay == null) return;
                _tag.text = $"B{GarageLayout.FloorForBay(bay.Number)} · {bay.Number:00}  /  {bay.Caption()}";
                _tag.color = _bar.color = bay.State switch
                {
                    BayState.Free => Teal, BayState.Parked => Muted, BayState.Blocked => Red,
                    BayState.Inbound => new Color32(45, 95, 163, 255), _ => new Color32(142, 86, 6, 255)
                };
                _title.text = bay.Name.Length > 0 ? bay.Name : $"Bay {bay.Number:00}";
                _detail.text = bay.Driver.Length > 0 ? bay.Driver : bay.Vehicle.Length > 0 ? bay.Vehicle :
                    bay.State == BayState.Free ? "Available" : "Occupied";
            }
        }

        private static Sprite MakeIcon()
        {
            const int n = 64;
            var texture = new Texture2D(n, n, TextureFormat.RGBA32, false)
                { name = "Dispatch", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = Mathf.Max(0, Mathf.Abs(x - 31.5f) - 20);
                float dy = Mathf.Max(0, Mathf.Abs(y - 31.5f) - 20);
                Color c = Ink;
                if (x >= 14 && x <= 39 && y >= 24 && y <= 46) c = Yellow;
                if (x >= 11 && x <= 55 && y >= 20 && y <= 22 ||
                    x >= 41 && x <= 54 && y >= 23 && y <= 39 && x + y <= 88) c = Color.white;
                if (x >= 44 && y >= 30 && y <= 36 && x + y <= 84 && x <= 51) c = Ink;
                if (x >= 7 && x <= 23 && (y >= 30 && y <= 32 || y >= 37 && y <= 39)) c = Color.white;
                int wheelX = x < 32 ? 21 : 46;
                float d = Mathf.Sqrt((x - wheelX) * (x - wheelX) + (y - 19) * (y - 19));
                if (d < 7) c = d > 5.1f || d < 2.4f ? Ink : Color.white;
                c.a = Mathf.Clamp01(11.5f - Mathf.Sqrt(dx * dx + dy * dy));
                texture.SetPixel(x, y, c);
            }
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
        }
    }
}
