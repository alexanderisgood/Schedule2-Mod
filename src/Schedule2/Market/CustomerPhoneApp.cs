using System;
using System.Linq;
using S1API.Entities;
using S1API.PhoneApp;
using Schedule2.Clinic;
using Schedule2.Core.Market;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Market
{
    // Keep the directory inside its own vertical app. It never reparents or
    // overlays the horizontal Contacts map or the native Messages screen.
    public sealed class CustomerPhoneApp : PhoneApp
    {
        private const int PageSize = 6;
        private static readonly Color Ocean = new Color32(24, 82, 92, 255);
        private static readonly Color Sky = new Color32(183, 237, 225, 255);
        private static readonly Color Mist = new Color32(233, 242, 242, 255);
        private static readonly Color Quiet = new Color32(76, 98, 104, 255);
        private static readonly Color Accent = new Color32(19, 146, 125, 255);
        private static CustomerPhoneApp? _instance;
        private static Sprite? _icon;

        protected override string AppName => "Schedule2Customers";
        protected override string AppTitle => "Customers";
        protected override string IconLabel => "Customers";
        protected override string IconFileName => "";
        protected override EOrientation Orientation => EOrientation.Vertical;
        protected override Sprite IconSprite => _icon == null || _icon.texture == null ? _icon = CreateIcon() : _icon;

        private readonly Row[] _rows = new Row[PageSize];
        private RectTransform _panel = null!;
        private Text _title = null!, _subtitle = null!, _section = null!, _action = null!;
        private Text _page = null!, _empty = null!, _note = null!;
        private Button _top = null!, _prev = null!, _next = null!;
        private Image _portrait = null!;
        private CustomerContact[]? _index;
        private CustomerContact? _customer;
        private string[] _areas = Array.Empty<string>();
        private string _area = "";
        private int _listPage, _detailPage;
        private float _refresh, _since, _nextIndex;
        private bool _open;

        protected override void OnCreatedUI(GameObject container)
        {
            try
            {
                _panel = Box(container.transform, AppTitle, Mist, 0, 0, 1, 1);
                var banner = Box(_panel, "Header", Ocean, 0, .849f, 1, 1);
                _portrait = Portrait(banner, .045f, .16f, .225f, .84f);
                _title = Label(banner, "", 38, Color.white, .06f, .38f, .95f, .91f, true);
                _subtitle = Label(banner, "", 22, Sky, .06f, .12f, .95f, .45f);
                _section = Label(_panel, "", 24, Ocean, .055f, .75f, .584f, .847f, true);
                _top = Control(_panel, "Area or back", Top, .59f, .769f, .96f, .829f, out _action);
                var sheet = Box(_panel, "Records", Color.white, .04f, .19f, .96f, .75f);
                ClinicUI.Round(sheet.GetComponent<Image>());
                for (int i = 0; i < _rows.Length; i++) _rows[i] = new Row(sheet, i, Select);
                _empty = Label(sheet, "", 24, Quiet, .065f, .32f, .935f, .68f, center: true);
                _note = Label(_panel, "", 21, Quiet, .05f, .108f, .95f, .189f, center: true);
                _prev = Control(_panel, "Previous", () => Turn(-1), .04f, .025f, .356f, .105f, out _);
                _next = Control(_panel, "Next", () => Turn(1), .644f, .025f, .96f, .105f, out _);
                _page = Label(_panel, "", 23, Ocean, .36f, .025f, .64f, .105f, true, true);
                _instance = this;
            }
            catch (Exception error)
            {
                if (_panel != null) UnityEngine.Object.Destroy(_panel.gameObject);
                ClinicUI.ReportFailure("Building the Customers app", error);
            }
        }

        protected override void OnDestroyed()
        {
            if (ReferenceEquals(_instance, this)) _instance = null;
            base.OnDestroyed();
        }

        internal static void Reset()
        {
            if (_instance is not { } app) return;
            app._open = false;
            app._customer = null;
            app._index = null;
            app._areas = Array.Empty<string>();
            app._listPage = app._detailPage = 0;
            app._area = "";
        }

        internal static void Tick()
        {
            if (MarketMessages.PhoneClosed || _instance is not { } app || app._panel == null) return;
            if (!ClinicModule.Ready || !app.IsOpen())
            {
                if (app._open) Reset();
                return;
            }
            if (!app._open || Time.unscaledTime >= app._refresh) app.Refresh();
        }

        private void Select(CustomerContact contact)
        {
            _customer = contact;
            _detailPage = 0;
            _since = Time.unscaledTime;
            DependenceSync.Request(contact.Id);
            Refresh();
        }

        private void Top()
        {
            if (_customer != null) _customer = null;
            else
            {
                int next = Array.IndexOf(_areas, _area) + 1;
                _area = next < _areas.Length ? _areas[next] : "";
                _listPage = 0;
            }
            Refresh();
        }

        private void Turn(int direction)
        {
            if (_customer == null) _listPage += direction;
            else _detailPage += direction;
            Refresh();
        }

        private void Refresh()
        {
            bool opening = !_open;
            _open = true;
            if (opening) _since = Time.unscaledTime;
            _refresh = Time.unscaledTime + 1;
            try
            {
                if (_customer == null) ShowIndex(opening);
                else ShowCustomer(_customer);
            }
            catch (Exception error) { ClinicUI.ReportFailure("Reading customer records", error); }
        }

        private void Heading(string name, string note, Sprite? portrait)
        {
            bool show = portrait != null;
            _portrait.enabled = show;
            _portrait.sprite = portrait;
            _title.text = name;
            _subtitle.text = note;
            _title.rectTransform.anchorMin = new Vector2(show ? .255f : .055f, .38f);
            _subtitle.rectTransform.anchorMin = new Vector2(show ? .255f : .055f, .12f);
        }

        private void ShowIndex(bool opening)
        {
            // Build and paint only visible rows. An outstanding reply leaves the
            // previous directory in place until all parts have arrived.
            // Paging and area changes can reuse the directory until the next
            // scheduled poll. On the host each capture walks the NPC registry.
            var index = _index;
            if (opening || index == null || Time.unscaledTime >= _nextIndex)
            {
                index = DependenceSync.Contacts(opening);
                _nextIndex = _refresh;
            }
            else _refresh = _nextIndex;
            if (!ReferenceEquals(_index, index))
            {
                _index = index;
                _areas = index?.Select(c => c.Area).Where(a => a.Length != 0).Distinct()
                    .OrderBy(a => a, StringComparer.Ordinal).ToArray() ?? Array.Empty<string>();
                if (!_areas.Contains(_area)) _area = "";
            }
            var entries = _index ?? Array.Empty<CustomerContact>();
            if (_area.Length != 0) entries = entries.Where(c => c.Area == _area).ToArray();
            Heading(AppTitle, "Addiction by drug", null);
            _section.text = _index == null ? "Customer list" : entries.Length == 1 ? "1 customer" : $"{entries.Length} customers";
            _top.interactable = _areas.Length > 1;
            _action.text = _area.Length == 0 ? "All areas  ›" : _area + "  ›";
            _note.text = entries.Length == 0 ? "" : "Select a customer to view their history";
            int start = Page(ref _listPage, entries.Length, _index == null ? Waiting() : "No customers unlocked yet");
            for (int i = 0; i < PageSize && start + i < entries.Length; i++)
                _rows[i].Show(entries[start + i]);
        }

        private void ShowCustomer(CustomerContact customer)
        {
            var history = DependenceSync.Get(customer.Id);
            var readings = CustomerDirectory.Breakdown(history);
            Heading(customer.Name, customer.Area, Face(customer.Id));
            _section.text = "Addiction by drug";
            _top.interactable = true;
            _action.text = "‹  Customers";
            _note.text = history?.LastPurchase ?? "";
            int start = Page(ref _detailPage, readings.Length, history == null && !GameBridge.IsHost
                ? Waiting() : "No purchases recorded yet");
            for (int i = 0; i < PageSize && start + i < readings.Length; i++)
            {
                var (id, level, change) = readings[start + i];
                _rows[i].Show(BatchIdentity.Name(id), level, change);
            }
        }

        private string Waiting()
        {
            _refresh = Time.unscaledTime + .25f;
            return Time.unscaledTime - _since < 5 ? "Waiting for the host…" : "Still waiting for the host. Retrying…";
        }

        private int Page(ref int page, int count, string message)
        {
            int pages = Math.Max(1, (count + PageSize - 1) / PageSize);
            page = Math.Clamp(page, 0, pages - 1);
            _prev.interactable = page > 0;
            _next.interactable = page + 1 < pages;
            _page.text = count == 0 ? "" : $"{page + 1} / {pages}";
            _empty.text = count == 0 ? message : "";
            int start = page * PageSize;
            for (int i = 0; i < PageSize; i++) _rows[i].Root.gameObject.SetActive(start + i < count);
            return start;
        }

        private static Sprite? Face(string id)
        {
            try { return NPC.Get(id)?.Icon; }
            catch (Exception error) { ClinicUI.ReportFailure("Loading a customer portrait", error); return null; }
        }

        private sealed class Row
        {
            internal readonly RectTransform Root;
            private readonly Button _select;
            private readonly Text _name, _area, _drug, _value, _initial;
            private readonly RectTransform _track, _fill;
            private readonly Image _icon;
            private CustomerContact? _entry;

            internal Row(Transform parent, int index, Action<CustomerContact> select)
            {
                float top = 1 - index / (float)PageSize;
                Root = Box(parent, "Row", Color.clear, 0, top - 1f / PageSize, 1, top);
                _select = ClinicUI.Button("View customer", Root, "", 20, () =>
                {
                    if (_entry != null) select(_entry);
                }, out _, Color.white);
                var rect = _select.GetComponent<RectTransform>();
                Place(rect, .012f, .045f, .988f, .955f);
                _initial = Label(rect, "", 31, Accent, .02f, .06f, .18f, .94f, true, true);
                _icon = Portrait(rect, .02f, .06f, .18f, .94f);
                _name = Label(rect, "", 25, ClinicUI.Print, .21f, .39f, .91f, .94f, true);
                _area = Label(rect, "", 19, Quiet, .21f, .065f, .91f, .445f);
                Label(rect, "›", 36, Accent, .91f, 0, .985f, 1, true, true);
                _drug = Label(Root, "", 24, ClinicUI.Print, .045f, .33f, .7f, .92f, true);
                _value = Label(Root, "", 24, Ocean, .7f, .33f, .955f, .92f, true);
                _value.alignment = TextAnchor.MiddleRight;
                _track = Box(Root, "Level", Mist, .045f, .165f, .955f, .285f);
                _fill = Box(_track, "Amount", Accent, 0, 0, 1, 1);
                if (index > 0) Box(Root, "Rule", Mist, .04f, .98f, .96f, 1);
            }

            private void SetContact(CustomerContact? entry)
            {
                _entry = entry;
                _select.gameObject.SetActive(entry != null);
                _drug.gameObject.SetActive(entry == null);
                _value.gameObject.SetActive(entry == null);
                _track.gameObject.SetActive(entry == null);
            }

            internal void Show(CustomerContact entry)
            {
                SetContact(entry);
                _name.text = entry.Name;
                _area.text = entry.Area;
                _icon.sprite = Face(entry.Id);
                _icon.enabled = _icon.sprite != null;
                _initial.text = _icon.enabled ? "" : entry.Name.Substring(0, 1);
            }

            internal void Show(string name, double level, double change)
            {
                SetContact(null);
                _drug.text = name;
                _value.text = CustomerDirectory.Reading(level, change);
                _fill.anchorMax = new Vector2((float)level, 1);
            }
        }

        private static void Place(RectTransform rect, float x, float y, float end, float top) =>
            ClinicUI.Stretch(rect, new Vector2(x, y), new Vector2(end, top));

        private static RectTransform Box(Transform parent, string name, Color color, float x, float y, float end, float top)
        {
            var rect = ClinicUI.Panel(name, parent, color);
            Place(rect, x, y, end, top);
            return rect;
        }

        private static Image Portrait(Transform parent, float x, float y, float end, float top)
        {
            var image = Box(parent, "Portrait", Color.white, x, y, end, top).GetComponent<Image>();
            image.preserveAspect = true;
            return image;
        }

        private static Text Label(Transform parent, string text, int size, Color ink, float x, float y, float end,
            float top, bool bold = false, bool center = false)
        {
            var label = ClinicUI.Label("Text", parent, text, size, ink, center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
            label.supportRichText = false;
            if (bold) label.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(label, 15);
            Place(label.rectTransform, x, y, end, top);
            return label;
        }

        private static Button Control(Transform parent, string title, Action click, float x, float y,
            float end, float top, out Text text)
        {
            var button = ClinicUI.ClinicButton(title, parent, title, 22, click, out text, Ocean, Color.white);
            Place(button.GetComponent<RectTransform>(), x, y, end, top);
            return button;
        }

        private static Sprite CreateIcon()
        {
            const int size = 48;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = "Customers", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0, Mathf.Abs(x - 23.5f) - 15);
                float dy = Mathf.Max(0, Mathf.Abs(y - 23.5f) - 15);
                Color pixel = Ocean;
                if ((x - 17) * (x - 17) + (y - 30) * (y - 30) <= 46 ||
                    y >= 11 && (x - 17) * (x - 17) + (y - 11) * (y - 11) <= 110) pixel = Color.white;
                if (x >= 30 && x <= 40 && y >= 11 && y <= 33 && (y - 11) % 8 < 5) pixel = Sky;
                pixel.a = Mathf.Clamp01(8.5f - Mathf.Sqrt(dx * dx + dy * dy));
                texture.SetPixel(x, y, pixel);
            }
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        }
    }
}
