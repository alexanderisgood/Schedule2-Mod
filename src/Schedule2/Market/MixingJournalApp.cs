using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Items;
using S1API.PhoneApp;
using S1API.Products;
using Schedule2.Clinic;
using Schedule2.Core.Market;
using Schedule2.Products;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;
using Entry = Schedule2.Core.Market.MixingJournal.Entry;

namespace Schedule2.Market
{
    public sealed class MixingJournalApp : PhoneApp
    {
        private const int PageSize = 5;
        private static readonly Color Cover = new Color32(48, 49, 79, 255);
        private static readonly Color Ribbon = new Color32(255, 189, 91, 255);
        private static readonly Color Muted = new Color32(95, 94, 108, 255);
        private static readonly Dictionary<string, float?> Inputs = new(StringComparer.Ordinal);
        private static readonly HashSet<string> Pressed = new(StringComparer.Ordinal);
        private static MixingJournalApp? _instance;
        private static Sprite? _icon;
        private readonly Row[] _rows = new Row[PageSize];
        private RecipeBook? _recipes;
        private RectTransform _list = null!, _detail = null!, _progress = null!;
        private Button _signatures = null!, _blends = null!, _previous = null!, _next = null!;
        private Text _count = null!, _pageLabel = null!, _hint = null!, _empty = null!;
        private Text _name = null!, _kind = null!, _formula = null!, _compatibility = null!;
        private Text _price = null!, _inputs = null!, _profit = null!, _note = null!;
        private Text _sender = null!, _review = null!;
        private Image _art = null!;
        private bool _all;
        private int _page;
        private string? _selected;
        private float _refreshAt;

        protected override string AppName => "Schedule2MixingJournal";
        protected override string AppTitle => "Mixing Journal";
        protected override string IconLabel => "Journal";
        protected override string IconFileName => "";
        protected override EOrientation Orientation => EOrientation.Vertical;
        protected override Sprite IconSprite => _icon == null || _icon.texture == null ? _icon = CreateIcon() : _icon;

        // The host and guest both read the original recipe, before discovery.
        // Never use registration itself as proof that a product was finished.
        internal static void Remember(string id, float? inputValue, bool pressed)
        {
            Inputs[id] = inputValue;
            if (pressed) Pressed.Add(id);
        }

        internal static void Reset()
        {
            Inputs.Clear();
            Pressed.Clear();
            if (_instance == null) return;
            Hide();
            _instance._selected = null;
            _instance._all = false;
            _instance._page = 0;
        }

        internal static void Hide()
        {
            if (_instance == null) return;
            if (_instance._recipes is { IsOpen: true }) _instance._recipes.Close();
            _instance._refreshAt = 0;
        }

        private static float? InputValue(string id)
        {
            if (Inputs.TryGetValue(id, out var value)) return value;
            // S1API can reuse a previously registered definition across saves.
            try
            {
                if (GameBridge.IsHost && BatchTransfer.IsBatchId(id) && BatchJoin.Descriptor(id) is { } json)
                {
                    var data = CoopLink.Read<BatchProducts.BatchDescriptor>(json);
                    value = data?.InputValue;
                    if (data?.FromPress == true) Pressed.Add(id);
                }
            }
            catch (Exception error) { ClinicUI.ReportFailure("Reading saved input values", error); }
            return Inputs[id] = value;
        }

        protected override void OnCreatedUI(GameObject container)
        {
            RectTransform? panel = null;
            try
            {
                panel = Box(container.transform, "Mixing Journal", ClinicUI.Paper, 0, 0, 1, 1);
                var header = Box(panel, "Cover", Cover, 0, .86f, 1, 1);
                Label(header, AppTitle, 35, ClinicUI.Sheet, .05f, .06f, .73f, .99f, bold: true);
                _count = Label(header, "", 24, Ribbon, .73f, .4f, .95f, .94f, TextAnchor.MiddleRight, true);
                Label(header, "signatures", 16, ClinicUI.Sheet, .73f, .125f, .95f, .455f, TextAnchor.MiddleRight);
                _progress = Box(header, "Signature progress", Ribbon, 0, 0, 0, .065f);
                _list = Box(panel, "Index", Color.clear, 0, 0, 1, .86f);
                _detail = Box(panel, "Recipe", Color.clear, 0, 0, 1, .86f);
                _recipes = new RecipeBook(panel, () =>
                {
                    _list.gameObject.SetActive(_selected == null);
                    _detail.gameObject.SetActive(_selected != null);
                    _refreshAt = 0;
                });
                BuildIndex();
                BuildDetail();
                _detail.gameObject.SetActive(false);
                _instance = this;
            }
            catch (Exception error)
            {
                if (panel != null) UnityEngine.Object.Destroy(panel.gameObject);
                ClinicUI.ReportFailure(AppTitle, error);
            }
        }

        protected override void OnDestroyed()
        {
            if (ReferenceEquals(_instance, this)) _instance = null;
            base.OnDestroyed();
        }

        internal static void Tick()
        {
            if (MarketMessages.PhoneClosed || _instance is not { } app || !ClinicModule.Ready || app._list == null) return;
            if (!app.IsOpen())
            {
                Hide();
                return;
            }
            if (app._recipes is { IsOpen: true }) { app._recipes.Refresh(); return; }
            if (Time.unscaledTime >= app._refreshAt) app.Refresh();
        }

        private void Browse(bool all, int page)
        {
            _selected = null;
            _all = all;
            _page = page;
            Refresh();
        }

        private void OpenRecipe(string id)
        {
            _selected = id;
            GroupSync.Request(opening: true);
            Refresh();
        }

        private void ShowSteps(string? product)
        {
            if (_recipes == null) return;
            // Suspend the index including its own Next/Previous buttons. Native
            // navigation must only be able to select controls on the top page.
            _list.gameObject.SetActive(false);
            _detail.gameObject.SetActive(false);
            _recipes.Show(product);
        }

        private void Refresh()
        {
            _refreshAt = Time.unscaledTime + 1.5f;
            try
            {
                if (MarketSaveData.Compositions is not { } records) return;
                // Follow BatchCatalog's shared list. A later native property
                // mix inherits its parent's composition, not a new recipe.
                var discovered = ProductManager.DiscoveredProducts
                    .Where(p => p != null && BatchTransfer.IsBatchId(p.ID) && records.ContainsKey(p.ID))
                    .Select(p => (p.ID, p.Name, p.MarketValue > 0 ? p.MarketValue : p.BasePrice));
                var book = new MixingJournal(discovered, records, InputValue, Pressed.Contains);
                int found = book.Found;
                _count.text = $"{found} / {book.Signatures.Count}";
                _progress.anchorMax = new Vector2(found / (float)Math.Max(1, book.Signatures.Count), .065f);
                var selected = _selected == null ? null : book.Blends.FirstOrDefault(entry => entry.Id == _selected);
                _detail.gameObject.SetActive(selected != null);
                _list.gameObject.SetActive(selected == null);
                if (selected == null)
                {
                    _selected = null;
                    ShowIndex(book);
                }
                else ShowRecipe(selected);
            }
            catch (Exception error) { ClinicUI.ReportFailure("Refreshing the Mixing Journal", error); }
        }

        private void BuildIndex()
        {
            _signatures = Control(_list, "Signatures", () => Browse(false, 0), .04f, .88f, .34f, .977f);
            _blends = Control(_list, "All blends", () => Browse(true, 0), .35f, .88f, .65f, .977f);
            Control(_list, "Recipes", () => ShowSteps(null), .66f, .88f, .96f, .977f);
            var sheet = Box(_list, "Recipe index", ClinicUI.Sheet, .04f, .215f, .96f, .856f, true);
            for (int i = 0; i < PageSize; i++) _rows[i] = new Row(sheet, i, OpenRecipe);
            _empty = Label(sheet, "Reading recipes…", 24, Muted,
                .08f, .19f, .92f, .81f, TextAnchor.MiddleCenter);
            _hint = Label(_list, "", 18, Muted, .04f, .123f, .96f, .21f, TextAnchor.MiddleCenter);
            _previous = Control(_list, "Previous", () => Browse(_all, _page - 1), .04f, .022f, .355f, .117f);
            _next = Control(_list, "Next", () => Browse(_all, _page + 1), .645f, .022f, .96f, .117f);
            _pageLabel = Label(_list, "", 21, Cover, .36f, .022f, .64f, .117f, TextAnchor.MiddleCenter, true);
        }

        private void ShowIndex(MixingJournal book)
        {
            Tab(_signatures, !_all);
            Tab(_blends, _all);
            IReadOnlyList<Entry?> items = _all ? book.Blends : book.Signatures;
            int pages = Math.Max(1, (items.Count + PageSize - 1) / PageSize);
            _page = Math.Clamp(_page, 0, pages - 1);
            _empty.text = "Finish a blend at a Mixing Station to add it here.";
            _empty.enabled = items.Count == 0;
            for (int i = 0; i < PageSize; i++)
            {
                int index = _page * PageSize + i;
                _rows[i].Show(items, index, _all);
            }
            _previous.gameObject.SetActive(pages > 1);
            _next.gameObject.SetActive(pages > 1);
            _previous.interactable = _page > 0;
            _next.interactable = _page + 1 < pages;
            _pageLabel.text = pages > 1 ? $"{_page + 1} / {pages}" : "";
            _hint.text = items.Count == 0 ? "" :
                !items.Skip(_page * PageSize).Take(PageSize).Any(entry => entry != null)
                    ? "Try two different products at a Mixing Station." :
                "Tap a blend for prices and customer feedback.";

            static void Tab(Button tab, bool active)
            {
                tab.targetGraphic.color = active ? Cover : ClinicUI.Sheet;
                tab.GetComponentInChildren<Text>().color = active ? ClinicUI.Sheet : Cover;
            }
        }

        private sealed class Row
        {
            private readonly Button _button;
            private readonly Text _number, _title, _ingredients, _rating, _price;
            private readonly Image _art;
            private Entry? _entry;

            internal Row(Transform parent, int index, Action<string> open)
            {
                _button = ClinicUI.Button("Recipe", parent, "", 23,
                    () => { if (_entry != null) open(_entry.Id); }, out _title, ClinicUI.Sheet, Cover);
                var tints = _button.colors;
                tints.disabledColor = new Color(.955f, .955f, .96f);
                _button.colors = tints;
                var row = _button.GetComponent<RectTransform>();
                float top = 1 - index / (float)PageSize;
                ClinicUI.Stretch(row, new Vector2(.01f, top - 1f / PageSize), new Vector2(.99f, top));
                if (index > 0) Box(row, "Rule", ClinicUI.Rule, .025f, .98f, .975f, 1);
                _number = Label(row, "", 20, Muted, .01f, .12f, .14f, .88f, TextAnchor.MiddleCenter, true);
                _art = Box(row, "Product", Color.white, .015f, .12f, .135f, .88f).GetComponent<Image>();
                _art.preserveAspect = true;
                _title.supportRichText = false;
                _title.fontStyle = FontStyle.Bold;
                _title.alignment = TextAnchor.MiddleLeft;
                ClinicUI.Fit(_title, 15);
                _ingredients = Label(row, "", 18, Muted, .155f, .05f, .73f, .48f);
                _rating = Label(row, "", 18, Cover, .735f, .47f, .97f, .96f, TextAnchor.MiddleRight, true);
                _price = Label(row, "", 19, Muted, .74f, .05f, .97f, .48f, TextAnchor.MiddleRight);
                _button.gameObject.SetActive(false);
            }

            internal void Show(IReadOnlyList<Entry?> items, int index, bool all)
            {
                _button.gameObject.SetActive(index < items.Count);
                if (index >= items.Count) return;
                _entry = items[index];
                _button.interactable = _entry != null;
                _button.targetGraphic.raycastTarget = _entry != null;
                _number.text = $"{index + 1:00}";
                _art.sprite = _entry == null ? null : ProductIcon(_entry);
                _art.enabled = _art.sprite != null;
                _number.enabled = !_art.enabled;
                ClinicUI.Stretch(_title.rectTransform, new Vector2(.155f, _entry == null ? .05f : .47f),
                    new Vector2(.73f, .96f));
                _title.text = _entry == null ? "???" : all ? _entry.Name : _entry.Signature;
                _title.color = _entry == null ? Muted : Cover;
                if (_entry == null)
                {
                    _ingredients.text = _rating.text = _price.text = "";
                    return;
                }
                var parts = _entry.Composition.Substances.OrderByDescending(pair => pair.Value)
                    .Select(pair => BatchIdentity.Name(pair.Key)).ToArray();
                _ingredients.text = string.Join(" + ", parts.Take(2)) + (parts.Length > 2 ? $" +{parts.Length - 2}" : "");
                _rating.text = _entry.Compatibility.ToString();
                _rating.color = RatingColor(_entry.Compatibility);
                _price.text = Money(_entry.Price);
            }
        }

        private void BuildDetail()
        {
            Control(_detail, "Back", () => Browse(_all, _page), .04f, .88f, .23f, .977f);
            Control(_detail, "Show Recipe", () => ShowSteps(_selected), .25f, .88f, .59f, .977f);
            _compatibility = Label(_detail, "", 20, Cover, .605f, .88f, .96f, .977f, TextAnchor.MiddleRight, true);
            var recipe = Box(_detail, "Composition", ClinicUI.Sheet, .04f, .61f, .96f, .856f, true);
            _art = Box(recipe, "Product", Color.white, .03f, .41f, .21f, .93f).GetComponent<Image>();
            _art.preserveAspect = true;
            _name = Label(recipe, "", 29, Cover, .235f, .59f, .965f, .97f, bold: true);
            _kind = Label(recipe, "", 18, Muted, .235f, .39f, .965f, .61f);
            _formula = Label(recipe, "", 20, Cover, .04f, .045f, .96f, .385f);

            var prices = Box(_detail, "Unit prices", ClinicUI.Sheet, .04f, .29f, .96f, .588f, true);
            _price = Amount("Market value per unit", .74f);
            _inputs = Amount("Input value", .52f);
            Box(prices, "Rule", ClinicUI.Rule, .04f, .475f, .96f, .485f);
            _profit = Amount("Est. profit per batch", .225f);
            _note = Label(prices, "", 17, Muted, .04f, .025f, .96f, .215f);

            var chat = Box(_detail, "Customer feedback", ClinicUI.Mint, .04f, .022f, .96f, .268f, true);
            _sender = Label(chat, "", 20, ClinicUI.Green, .045f, .66f, .955f, .96f, bold: true);
            _review = Label(chat, "", 21, ClinicUI.Print, .045f, .06f, .955f, .65f);

            Text Amount(string label, float bottom)
            {
                Label(prices, label, 21, Cover, .04f, bottom, .655f, bottom + .22f);
                return Label(prices, "", 22, Cover, .66f, bottom, .96f, bottom + .22f, TextAnchor.MiddleRight, true);
            }
        }

        private void ShowRecipe(Entry entry)
        {
            _compatibility.text = $"Compatibility  {entry.Compatibility}";
            _compatibility.color = RatingColor(entry.Compatibility);
            _art.sprite = ProductIcon(entry);
            _art.enabled = _art.sprite != null;
            _name.text = entry.Signature ?? entry.Name;
            _kind.text = entry.Signature == null ? "Custom blend" :
                entry.Signature == entry.Name ? "Signature blend" : $"Sold as {entry.Name}";
            _formula.text = BatchIdentity.Describe(entry.Composition);
            _price.text = Money(entry.Price);
            _inputs.text = entry.InputValue is float value ? Money(value) : "Unknown";
            _profit.text = entry.ProfitPerBatch is float amount ? (amount < 0 ? "−" : "") + Money(Math.Abs(amount)) : "—";
            _profit.color = entry.ProfitPerBatch switch { < 0 => ClinicUI.Red, > 0 => ClinicUI.Green, _ => Cover };
            _note.text = entry.InputValue.HasValue
                ? $"{entry.Yield} units at market value, less input value."
                : "No input values were recorded for this blend.";

            // The Journal only needs the same public reviews shown in Messages.
            // A full host feed would also recount stock for every listed product.
            bool host = GameBridge.IsHost;
            var local = host ? CustomerMarket.Group : null;
            var remote = host ? null : GroupSync.View;
            bool? joined = host ? local?.Joined : remote?.Joined;
            var latest = local is { Joined: true }
                ? local.Reviews().Take(12).FirstOrDefault(review => review.ProductId == entry.Id)
                : remote?.Reviews.FirstOrDefault(review => review.ProductId == entry.Id);
            _sender.text = latest == null ? "Customer feedback" : $"Latest review  ·  {latest.Sender}";
            _review.text = latest?.Text ?? (joined == null ? "Checking the customer group…" :
                joined == true ? "No recent group reviews for this blend." :
                host ? "Start a customer group in Messages to hear from buyers." :
                "Reviews appear here when the host starts a customer group.");
        }

        private static string Money(float amount) => FormattableString.Invariant($"${amount:0}");

        private static Sprite? ProductIcon(Entry entry) =>
            (entry.Signature == null ? null : HybridArt.Icon(entry.Signature)) ?? ItemManager.GetDefinition(entry.Id)?.Icon;

        private static Color RatingColor(BlendCompatibility rating) => rating switch
        {
            BlendCompatibility.Poor => ClinicUI.Red,
            BlendCompatibility.Neutral => Muted,
            BlendCompatibility.Excellent => new Color32(97, 60, 149, 255),
            BlendCompatibility.Legendary => ClinicUI.Amber,
            _ => ClinicUI.Green
        };

        private static RectTransform Box(Transform parent, string name, Color fill, float left, float bottom,
            float right, float top, bool round = false)
        {
            var rect = ClinicUI.Panel(name, parent, fill);
            ClinicUI.Stretch(rect, new Vector2(left, bottom), new Vector2(right, top));
            if (round) ClinicUI.Round(rect.GetComponent<Image>());
            return rect;
        }

        private static Text Label(Transform parent, string content, int size, Color color, float left, float bottom,
            float right, float top, TextAnchor alignment = TextAnchor.MiddleLeft, bool bold = false)
        {
            var text = ClinicUI.Label("Journal text", parent, content, size, color, alignment);
            text.supportRichText = false;
            if (bold) text.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(text, Math.Min(15, size * 3 / 4));
            ClinicUI.Stretch(text.rectTransform, new Vector2(left, bottom), new Vector2(right, top));
            return text;
        }

        private static Button Control(Transform parent, string title, Action select, float left, float bottom,
            float right, float top)
        {
            var button = ClinicUI.Button(title, parent, title, 22, select, out Text label, Cover, ClinicUI.Sheet);
            ClinicUI.Round(button.GetComponent<Image>());
            label.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(label, 15);
            ClinicUI.Stretch(button.GetComponent<RectTransform>(), new Vector2(left, bottom), new Vector2(right, top));
            return button;
        }

        private static Sprite CreateIcon()
        {
            const int size = 48;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Mixing Journal", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0, Mathf.Abs(x - 23.5f) - 15);
                float dy = Mathf.Max(0, Mathf.Abs(y - 23.5f) - 15);
                Color pixel = Cover;
                // Ivory notebook with a stitched spine and a notched gold bookmark.
                if (x is >= 11 and <= 36 && y is >= 9 and <= 38) pixel = ClinicUI.Sheet;
                if (x is >= 9 and <= 16 && y is (>= 14 and <= 16) or (>= 22 and <= 24) or (>= 30 and <= 32))
                    pixel = Ribbon;
                if (x is >= 21 and <= 31 && y is (>= 25 and <= 27) or (>= 31 and <= 33)) pixel = Cover;
                if (x is >= 25 and <= 31 && y <= 20 && y >= 9 - Math.Abs(28 - x)) pixel = Ribbon;
                pixel.a = Mathf.Clamp01(8.5f - Mathf.Sqrt(dx * dx + dy * dy));
                texture.SetPixel(x, y, pixel);
            }
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        }
    }
}
