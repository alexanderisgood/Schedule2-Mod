using System;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Logistics
{
    internal static class DispatchUI
    {
        internal static readonly Color Ink = new Color32(28, 50, 54, 255);
        internal static readonly Color Teal = new Color32(18, 106, 109, 255);
        internal static readonly Color Yellow = new Color32(255, 196, 76, 255);
        internal static readonly Color Mist = new Color32(231, 239, 238, 255);
        internal static readonly Color Muted = new Color32(73, 97, 99, 255);
        internal static readonly Color Red = new Color32(167, 56, 38, 255);

        internal static void Place(RectTransform r, float x, float y, float right, float top) =>
            ClinicUI.Stretch(r, new Vector2(x, y), new Vector2(right, top));

        internal static RectTransform Box(Transform parent, string name, Color color, float x, float y, float right, float top)
        {
            var r = ClinicUI.Panel(name, parent, color);
            Place(r, x, y, right, top);
            return r;
        }

        internal static Text Label(Transform parent, string text, int size, Color color,
            float x, float y, float right, float top, bool bold = false, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var t = ClinicUI.Label("Dispatch text", parent, text, size, color, align);
            t.supportRichText = false;
            if (bold) t.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(t, 13);
            Place(t.rectTransform, x, y, right, top);
            return t;
        }

        internal static Button Control(Transform parent, string text, Action click, float x, float y, float right, float top, Color color)
        {
            var btn = ClinicUI.ClinicButton(text, parent, text, 22, click, out _, color, Color.white);
            Place(btn.GetComponent<RectTransform>(), x, y, right, top);
            return btn;
        }
    }
}
