using System;
using System.Collections.Generic;
using S1API.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.UI
{
    internal static class ClinicUI
    {
        internal static readonly Color Background = new Color(0.10f, 0.11f, 0.10f, 1f);
        internal static readonly Color Ink = new Color(0.96f, 0.95f, 0.91f);
        internal static readonly Color Accent = new Color(0.68f, 0.84f, 0.70f);
        internal static readonly Color Control = new Color(0.29f, 0.41f, 0.33f);
        internal static readonly Color Teal = new Color(0.11f, 0.27f, 0.25f);
        internal static readonly Color Paper = new Color(0.95f, 0.93f, 0.87f);
        internal static readonly Color Print = new Color(0.12f, 0.22f, 0.19f);
        internal static readonly Color SecondaryPrint = new Color(0.32f, 0.39f, 0.35f);
        internal static readonly Color Rule = new Color(0.80f, 0.82f, 0.75f);
        internal static readonly Color Amber = new Color(0.62f, 0.31f, 0.10f);
        internal static readonly Color Red = new Color(0.61f, 0.22f, 0.18f);
        internal static readonly Color Sheet = new Color32(255, 253, 243, 255);
        internal static readonly Color Mint = new Color32(211, 232, 213, 255);
        internal static readonly Color Green = new Color32(34, 104, 83, 255);

        private static readonly Log Logger = new Log("Schedule2.UI");
        private static readonly HashSet<string> ReportedErrors = new HashSet<string>();
        private static Font? _font;
        private static Sprite? _surface;
        private static bool _reportedFont;

        internal static RectTransform Panel(string name, Transform parent, Color color, bool blocksRaycasts = false)
        {
            RectTransform rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = blocksRaycasts;
            return rect;
        }

        internal static Text Label(string name, Transform parent, string content, int size, Color color,
            TextAnchor alignment = TextAnchor.UpperLeft)
        {
            Font font = GetFont();
            RectTransform rect = CreateRect(name, parent);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.alignment = alignment;
            label.color = color;
            label.raycastTarget = false;
            label.text = content;
            return label;
        }

        internal static Button Button(string name, Transform parent, string content, int fontSize, Action clicked, out Text label,
            Color? fill = null, Color? ink = null)
        {
            RectTransform rect = Panel(name, parent, fill ?? Control, blocksRaycasts: true);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            var tints = button.colors;
            tints.normalColor = Color.white;
            tints.highlightedColor = new Color(0.88f, 0.94f, 0.89f);
            tints.pressedColor = new Color(0.73f, 0.80f, 0.74f);
            tints.disabledColor = new Color(0.62f, 0.66f, 0.61f);
            button.colors = tints;
            label = Label("Label", rect, content, fontSize, ink ?? Ink, TextAnchor.MiddleCenter);
            Stretch(label.rectTransform, Vector2.zero, Vector2.one);
            label.rectTransform.offsetMin = new Vector2(8, 2);
            label.rectTransform.offsetMax = new Vector2(-8, -2);
            GameBridge.OnButtonClick(button, clicked);
            return button;
        }

        internal static void Fit(Text label, int minimum)
        {
            label.resizeTextForBestFit = true;
            label.resizeTextMaxSize = label.fontSize;
            label.resizeTextMinSize = minimum;
        }

        // Opt in only on the clinic screens. Other callers supply their own native button skins.
        internal static Button ClinicButton(string name, Transform parent, string content, int size,
            Action clicked, out Text label, Color? fill = null, Color? ink = null)
        {
            var button = Button(name, parent, content, size, clicked, out label, fill ?? Green, ink ?? Ink);
            Round(button.GetComponent<Image>());
            var colors = button.colors;
            colors.highlightedColor = new Color(.74f, .86f, .84f);
            colors.pressedColor = new Color(.58f, .69f, .65f);
            colors.disabledColor = new Color(.86f, .87f, .85f, .74f);
            colors.fadeDuration = .07f;
            button.colors = colors;
            label.fontStyle = FontStyle.Bold;
            Fit(label, size * 4 / 5);
            return button;
        }

        internal static void Round(Image image)
        {
            // A sliced white mask keeps the corner radius and the lower lip fixed at every width.
            if (_surface == null)
            {
                const int size = 16;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "Schedule 2 paper edge",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0, Mathf.Abs(x - 7.5f) - 3f);
                    float dy = Mathf.Max(0, Mathf.Abs(y - 7.5f) - 3f);
                    float shade = y < 2 ? .82f : 1f;
                    float alpha = Mathf.Clamp01(5.5f - Mathf.Sqrt(dx * dx + dy * dy));
                    texture.SetPixel(x, y, new Color(shade, shade, shade, alpha));
                }
                texture.Apply(false, true);
                _surface = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f),
                    100f, 0, SpriteMeshType.FullRect, new Vector4(6, 6, 6, 6));
            }
            image.sprite = _surface;
            image.type = Image.Type.Sliced;
        }

        internal static void Cross(Transform parent, Color color)
        {
            Stretch(Panel("Cross", parent, color), new Vector2(.32f, 0), new Vector2(.68f, 1));
            Stretch(Panel("Cross", parent, color), new Vector2(0, .32f), new Vector2(1, .68f));
        }

        internal static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        internal static void ReportFailure(string operation, Exception exception)
        {
            if (ReportedErrors.Add(operation))
                Logger.Warning($"{operation} failed: {exception.GetBaseException()}");
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var child = new GameObject(name) { layer = parent.gameObject.layer };
            var rect = child.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        internal static Font GetFont()
        {
            if (_font != null) return _font;

            // Unity 2022.2 renamed the built-in UGUI font. The old name supports older Mono installations.
            string name = "LegacyRuntime.ttf";
            try
            {
                _font = Resources.GetBuiltinResource<Font>(name);
            }
            catch (ArgumentException)
            {
                // Older Unity versions may throw for an unknown built-in resource.
            }

            if (_font == null)
            {
                name = "Arial.ttf";
                _font = Resources.GetBuiltinResource<Font>(name);
            }

            if (_font == null)
                throw new InvalidOperationException("Unity returned no built-in font for clinic text.");

            if (!_reportedFont)
            {
                _reportedFont = true;
                Logger.Msg($"Clinic UI loaded the Unity font {name}.");
            }
            return _font;
        }
    }
}
