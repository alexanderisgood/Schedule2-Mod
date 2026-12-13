using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Items;
using S1API.Products;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Products
{
    // Shared by the native Products screen and the Journal. Use the same
    // ordinary buttons as the Journal, including for long, multi-page recipes.
    internal sealed class RecipeBook
    {
        private readonly Transform _parent;
        private readonly Action _closed;
        private RectTransform? _sheet;
        private int _revision, _page, _indexPage;
        private string? _id;
        private IReadOnlyList<string> _lines = Array.Empty<string>();
        private (string Id, string Name, Sprite? Icon)[] _items = Array.Empty<(string, string, Sprite?)>();
        internal bool IsOpen => _sheet != null;

        internal RecipeBook(Transform parent, Action closed)
        {
            _parent = parent;
            _closed = closed;
        }

        internal void Close()
        {
            ProductRecipePanel.Remove(_sheet);
            _sheet = null;
            _id = null;
            _indexPage = 0;
            _items = Array.Empty<(string, string, Sprite?)>();
            _closed();
        }

        internal void Refresh()
        {
            if (IsOpen && _revision != ProductRecipes.Revision) Show(_id, _page);
        }

        internal void Show(string? id, int page = 0)
        {
            try
            {
                _id = string.IsNullOrWhiteSpace(id) ? null : id;
                if (_id == null)
                {
                    _items = ProductManager.DiscoveredProducts.Where(p => p != null && !string.IsNullOrEmpty(p.ID))
                        .GroupBy(p => p.ID, StringComparer.Ordinal).Select(group => group.First())
                        .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(p => (p.ID, p.Name, (Sprite?)p.Icon)).ToArray();
                }
                else _lines = ProductRecipes.Lines(_id);
                _revision = ProductRecipes.Revision;
                Page(page);
            }
            catch (Exception error) { Failed(error); }
        }

        private void Failed(Exception error)
        {
            Close();
            ClinicUI.ReportFailure("Opening a product recipe", error);
        }

        private void Page(int requested)
        {
            ProductRecipePanel.Remove(_sheet);
            _sheet = ClinicUI.Panel("Product recipes", _parent, ClinicUI.Paper, blocksRaycasts: true);
            ClinicUI.Stretch(_sheet, Vector2.zero, Vector2.one);
            var header = ClinicUI.Panel("Header", _sheet, ClinicUI.Teal);
            ClinicUI.Stretch(header, new Vector2(0, .83f), Vector2.one);
            Control(header, "Back", Close, .025f, .2f, .2f, .8f);
            bool index = _id == null;
            if (!index) Control(header, "All", () => Show(null, _indexPage), .805f, .2f, .975f, .8f);
            Label(header, index ? "Product recipes" : "Recipe", 18, ClinicUI.Accent, .23f, .54f, .78f, .95f);
            Label(header, index ? "Choose a product" : ItemManager.GetDefinition(_id!)?.Name ?? _id!,
                27, ClinicUI.Sheet, .23f, .04f, .78f, .56f);

            int count = index ? _items.Length : _lines.Count;
            int rows = index ? 5 : _sheet.rect.height < 560 ? 3 : 4;
            int pages = Math.Max(1, (count + rows - 1) / rows);
            _page = Math.Clamp(requested, 0, pages - 1);
            if (index) _indexPage = _page;
            var paper = ClinicUI.Panel("Rows", _sheet, ClinicUI.Sheet);
            ClinicUI.Stretch(paper, new Vector2(.032f, pages > 1 ? .16f : .035f), new Vector2(.968f, .8f));
            if (count == 0)
                Label(paper, index ? "No products discovered yet." : "No recipe recorded for this product.",
                    22, ClinicUI.Print, .05f, .25f, .95f, .75f);

            for (int n = 0; n < rows && _page * rows + n < count; n++)
            {
                int i = _page * rows + n;
                float top = 1 - n / (float)rows, bottom = top - 1f / rows;
                if (index)
                {
                    var item = _items[i];
                    var button = Control(paper, item.Name, () => Show(item.Id), 0, bottom, 1, top, true);
                    if (item.Icon != null)
                    {
                        var icon = ClinicUI.Panel("Product", button, Color.white);
                        ClinicUI.Stretch(icon, new Vector2(.015f, .1f), new Vector2(.135f, .9f));
                        var image = icon.GetComponent<Image>();
                        image.preserveAspect = true;
                        image.sprite = item.Icon;
                    }
                    Label(button, "›", 28, ClinicUI.Green, .9f, .05f, .99f, .95f);
                }
                else
                {
                    string text = _lines[i];
                    bool summary = text.StartsWith("Contents", StringComparison.Ordinal);
                    var row = ClinicUI.Panel("Step", paper, summary ? ClinicUI.Mint : Color.clear);
                    ClinicUI.Stretch(row, new Vector2(0, bottom), new Vector2(1, top));
                    if (!summary) Label(row, (i + 1).ToString("00"), 23, ClinicUI.Green, .01f, .1f, .12f, .9f);
                    var body = Label(row, text, 22, ClinicUI.Print, summary ? .04f : .13f, .04f, .96f, .96f);
                    body.alignment = TextAnchor.MiddleLeft;
                    body.fontStyle = FontStyle.Normal;
                    body.horizontalOverflow = HorizontalWrapMode.Wrap;
                }
                if (n == 0) continue;
                var rule = ClinicUI.Panel("Divider", paper, ClinicUI.Rule);
                ClinicUI.Stretch(rule, new Vector2(.015f, top), new Vector2(.985f, top));
                rule.sizeDelta = new Vector2(0, 1);
            }

            if (pages <= 1) return;
            if (_page > 0) Control(_sheet, "Previous", () => Page(_page - 1), .032f, .023f, .34f, .133f);
            if (_page + 1 < pages) Control(_sheet, "Next", () => Page(_page + 1), .66f, .023f, .968f, .133f);
            Label(_sheet, $"{_page + 1} / {pages}", 20, ClinicUI.Print, .35f, .023f, .65f, .133f);
        }

        private static Text Label(Transform parent, string text, int size, Color color,
            float x1, float y1, float x2, float y2)
        {
            var label = ClinicUI.Label("Recipe text", parent, text, size, color, TextAnchor.MiddleCenter);
            label.supportRichText = false;
            label.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(label, 13);
            ClinicUI.Stretch(label.rectTransform, new Vector2(x1, y1), new Vector2(x2, y2));
            return label;
        }

        private RectTransform Control(Transform parent, string title, Action click, float x1, float y1,
            float x2, float y2, bool product = false)
        {
            var button = ClinicUI.Button("Recipe " + title, parent, title, 21, () =>
            {
                if (!IsOpen) return;
                try { click(); }
                catch (Exception error) { Failed(error); }
            }, out var label, product ? ClinicUI.Sheet : ClinicUI.Green, product ? ClinicUI.Print : ClinicUI.Sheet);
            label.supportRichText = false;
            label.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(label, 13);
            if (product)
            {
                label.alignment = TextAnchor.MiddleLeft;
                ClinicUI.Stretch(label.rectTransform, new Vector2(.15f, .06f), new Vector2(.9f, .94f));
            }
            else ClinicUI.Round(button.GetComponent<Image>());
            var rect = button.GetComponent<RectTransform>();
            ClinicUI.Stretch(rect, new Vector2(x1, y1), new Vector2(x2, y2));
            return rect;
        }
    }
}
