using System;
using System.Linq;
using S1API.Items;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Products
{
    internal sealed partial class ProductRecipePanel
    {
        private void Build()
        {
            _root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            ClinicUI.Stretch(_root, Vector2.zero, Vector2.one);
            _nativeId = SelectedId();
            _launcher = Control(_root, "Show Recipe", Open);
            PositionLauncher();
        }

        private void PositionLauncher()
        {
            // Keep the launcher clear of native controls such as the favourite
            // and listing toggles. Both phone orientations use local app space.
            var size = new Vector2(Mathf.Min(162, _root.rect.width * .36f), Mathf.Min(48, _root.rect.height * .1f));
            var limits = (_root.rect.size - size) / 2 - new Vector2(12, 12);
            var controls = GameBridge.Hierarchy(_root.parent)
                .Where(t => t.gameObject.activeInHierarchy && !t.IsChildOf(_root) &&
                    (t.GetComponent<Selectable>() != null || t.GetComponent<Text>() != null))
                .Select(t => RectTransformUtility.CalculateRelativeRectTransformBounds(_root, t)).ToArray();
            var positions = new[] { limits, new Vector2(limits.x, -limits.y), new Vector2(0, limits.y),
                new Vector2(-limits.x, limits.y), new Vector2(0, -limits.y), -limits };
            _launcher.sizeDelta = size;
            _launcher.anchoredPosition = positions.OrderBy(p => controls.Count(c =>
                Mathf.Abs(p.x - c.center.x) < c.extents.x + size.x / 2 &&
                Mathf.Abs(p.y - c.center.y) < c.extents.y + size.y / 2)).First();
        }

        private void Show(string? id, float offset = 0)
        {
            Remove(_sheet);
            _launcher.gameObject.SetActive(false);
            _shownId = id;
            _sheet = ClinicUI.Panel("Product recipe", _root, ClinicUI.Paper, blocksRaycasts: true);
            ClinicUI.Stretch(_sheet, Vector2.zero, Vector2.one);
            var header = ClinicUI.Panel("Header", _sheet, ClinicUI.Teal);
            ClinicUI.Stretch(header, new Vector2(0, .83f), Vector2.one);
            var back = Control(header, "Back", Close);
            ClinicUI.Stretch(back, new Vector2(.025f, .2f), new Vector2(.2f, .8f));
            if (id != null)
            {
                var all = Control(header, "All", () => Show(null));
                ClinicUI.Stretch(all, new Vector2(.805f, .2f), new Vector2(.975f, .8f));
            }
            var title = Label(header, id == null ? "Product recipes" : "Recipe", 19, ClinicUI.Accent, true);
            ClinicUI.Stretch(title.rectTransform, new Vector2(.23f, .53f), new Vector2(.78f, .94f));
            var name = Label(header, id == null ? "Choose a product" : ItemManager.GetDefinition(id)?.Name ?? id,
                28, ClinicUI.Sheet, true);
            ClinicUI.Stretch(name.rectTransform, new Vector2(.23f, .05f), new Vector2(.78f, .55f));

            var viewport = ClinicUI.Panel("Steps", _sheet, ClinicUI.Sheet, blocksRaycasts: true);
            ClinicUI.Stretch(viewport, new Vector2(.028f, .035f), new Vector2(.936f, .795f));
            viewport.gameObject.AddComponent<Mask>();
            _scroll = viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 42;
            var content = ClinicUI.Panel("Rows", viewport, Color.clear);
            PinTop(content, 0);
            _scroll.content = content;
            float height = 0;
            if (id == null)
            {
                foreach (var item in Products().OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
                {
                    var row = Control(content, item.Name, () => Show(item.Id), ClinicUI.Sheet);
                    PinTop(row, height);
                    row.sizeDelta = new Vector2(0, 66);
                    var label = row.GetComponentInChildren<Text>();
                    label.color = ClinicUI.Green;
                    label.alignment = TextAnchor.MiddleLeft;
                    ClinicUI.Stretch(label.rectTransform, new Vector2(.15f, .05f), new Vector2(.96f, .95f));
                    if (item.Icon != null)
                    {
                        var icon = ClinicUI.Panel("Product", row, Color.white);
                        ClinicUI.Stretch(icon, new Vector2(.015f, .08f), new Vector2(.13f, .92f));
                        var image = icon.GetComponent<Image>();
                        image.preserveAspect = true;
                        image.sprite = item.Icon;
                    }
                    height += 68;
                }
                if (height == 0) height = Row(content, 0, "No products discovered yet.");
            }
            else
            {
                var lines = ProductRecipes.Lines(id);
                for (int i = 0; i < lines.Count; i++)
                {
                    bool summary = i == lines.Count - 1 && lines[i].StartsWith("Contents", StringComparison.Ordinal);
                    height += Row(content, height, lines[i], summary ? null : i + 1);
                }
                if (height == 0) height = Row(content, 0, "No recipe recorded for this product.");
            }
            _revision = ProductRecipes.Revision;
            content.sizeDelta = new Vector2(0, height);
            content.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, Mathf.Max(0, height - viewport.rect.height)));
            if (height <= viewport.rect.height) return;

            var track = ClinicUI.Panel("Scroll", _sheet, ClinicUI.Rule, blocksRaycasts: true);
            ClinicUI.Stretch(track, new Vector2(.95f, .035f), new Vector2(.974f, .795f));
            var bar = track.gameObject.AddComponent<Scrollbar>();
            var handle = ClinicUI.Panel("Thumb", track, ClinicUI.Green, blocksRaycasts: true);
            ClinicUI.Stretch(handle, Vector2.zero, Vector2.one);
            bar.handleRect = handle;
            bar.targetGraphic = handle.GetComponent<Image>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            _scroll.verticalScrollbar = bar;
        }

        private static float Row(RectTransform parent, float offset, string text, int? number = null)
        {
            var row = ClinicUI.Panel("Recipe row", parent, number.HasValue ? ClinicUI.Sheet : ClinicUI.Mint);
            PinTop(row, offset);
            if (offset > 0)
            {
                var rule = ClinicUI.Panel("Divider", row, ClinicUI.Rule);
                PinTop(rule, 0);
                rule.sizeDelta = new Vector2(0, 1);
            }
            if (number.HasValue)
            {
                var index = Label(row, number.Value.ToString("00"), 22, ClinicUI.Green, true);
                index.alignment = TextAnchor.MiddleCenter;
                ClinicUI.Stretch(index.rectTransform, new Vector2(.015f, 0), new Vector2(.115f, 1));
            }
            var body = Label(row, text, 22, ClinicUI.Print, false);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            ClinicUI.Stretch(body.rectTransform, new Vector2(number.HasValue ? .13f : .04f, 0), new Vector2(.96f, 1));
            float height = Mathf.Max(62, Mathf.Ceil(body.preferredHeight) + 26);
            row.sizeDelta = new Vector2(0, height);
            return height;
        }

        private static void PinTop(RectTransform rect, float offset)
        {
            ClinicUI.Stretch(rect, new Vector2(0, 1), Vector2.one);
            rect.pivot = new Vector2(.5f, 1);
            rect.anchoredPosition = new Vector2(0, -offset);
        }

        private static Text Label(Transform parent, string text, int size, Color color, bool bold)
        {
            var label = ClinicUI.Label("Recipe text", parent, text, size, color, TextAnchor.MiddleLeft);
            label.supportRichText = false;
            if (bold)
            {
                label.fontStyle = FontStyle.Bold;
                ClinicUI.Fit(label, 14);
            }
            return label;
        }

        private RectTransform Control(Transform parent, string title, Action click, Color? color = null)
        {
            var button = ClinicUI.Button("Recipe " + title, parent, title, 21, () =>
            {
                if (_current != this) return;
                try { click(); }
                catch (Exception error)
                {
                    Close();
                    ClinicUI.ReportFailure("Opening a product recipe", error);
                }
            }, out var label, color ?? ClinicUI.Green, ClinicUI.Sheet);
            ClinicUI.Round(button.GetComponent<Image>());
            label.supportRichText = false;
            label.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(label, 14);
            return button.GetComponent<RectTransform>();
        }
    }
}
