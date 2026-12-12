using System;
using System.Linq;
using HarmonyLib;
using S1API.Input;
using Schedule2.Products;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Market
{
    internal static class CustomerAddictionUI
    {
        private static RectTransform? _hoverTarget;
        private static RectTransform? _popover;
        private static Canvas? _canvas;
        private static RectTransform? _root;
        private static string? _customerId;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            try
            {
                var type = GameBridge.GetGameType("ScheduleOne.UI.Handover.HandoverScreenCustomerInfoPanel");
                if (type == null) return;
                var open = AccessTools.GetDeclaredMethods(type)
                    .Single(method => method.Name == "Open" && method.GetParameters().Length == 1);
                var close = AccessTools.Method(type, "Close", Type.EmptyTypes);
                harmony.Patch(open, postfix: new HarmonyMethod(typeof(CustomerAddictionUI), nameof(Open)));
                if (close != null)
                    harmony.Patch(close, postfix: new HarmonyMethod(typeof(CustomerAddictionUI), nameof(Reset)));
            }
            catch (Exception error) { ClinicUI.ReportFailure("Customer addiction tooltip integration", error); }
        }

        private static void Open(object __instance, object __0)
        {
            Reset();
            try
            {
                if (!CustomerMarket.Ready || GameBridge.GetMember(__0, "NPC") is not { } npc ||
                    GameBridge.GetMember(npc, "ID") is not string id ||
                    GameBridge.GetMember(__instance, "AddictionContainer") is not Component container ||
                    container.GetComponent<RectTransform>() is not { } anchor ||
                    anchor.GetComponentInParent<Canvas>()?.rootCanvas is not { } canvas ||
                    canvas.GetComponent<RectTransform>() is not { } root) return;

                var target = ClinicUI.Panel("Addiction breakdown", anchor, Color.clear);
                _hoverTarget = target;
                _canvas = canvas;
                _root = root;
                _customerId = id;
                target.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                ClinicUI.Stretch(target, Vector2.zero, Vector2.one);
                var hint = ClinicUI.Label("Addiction breakdown hint", target, "Details", 15,
                    new Color(.86f, .9f, .85f), TextAnchor.MiddleRight);
                ClinicUI.Fit(hint, 11);
                ClinicUI.Stretch(hint.rectTransform, new Vector2(.67f, .52f), new Vector2(.98f, .98f));

            }
            catch (Exception error) { Reset(); ClinicUI.ReportFailure("Customer addiction card", error); }
        }

        // The game's cursor also covers gamepad input. Check the existing rect without
        // eating clicks or binding managed EventTrigger delegates to native lists.
        internal static void UpdateHover()
        {
            if (_customerId == null) return;
            try
            {
                if (_hoverTarget == null || _root == null || _canvas == null) { Reset(); return; }
                var camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
                if (!_hoverTarget.gameObject.activeInHierarchy || !_canvas.isActiveAndEnabled ||
                    !RectTransformUtility.RectangleContainsScreenPoint(_hoverTarget, Controls.MousePosition, camera))
                {
                    HideTip();
                    return;
                }
                if (_popover == null) CreateTip(_root, _hoverTarget, CustomerMarket.Dependence(_customerId));
            }
            catch (Exception error) { Reset(); ClinicUI.ReportFailure("Customer addiction tooltip", error); }
        }

        internal static void Reset()
        {
            HideTip();
            if (_hoverTarget != null) UnityEngine.Object.Destroy(_hoverTarget.gameObject);
            _hoverTarget = null;
            _customerId = null;
            _canvas = null;
            _root = null;
        }

        private static void HideTip()
        {
            if (_popover != null) UnityEngine.Object.Destroy(_popover.gameObject);
            _popover = null;
        }

        private static void CreateTip(RectTransform root, RectTransform anchor,
            Schedule2.Core.Market.CustomerDependence? history)
        {
            var rows = history?.Substances.OrderByDescending(entry => entry.Value.Level)
                .ThenBy(entry => entry.Key, StringComparer.Ordinal).ToArray();
            bool empty = rows == null || rows.Length == 0;
            const float rowHeight = 31, width = 348, margin = 16;
            float footer = string.IsNullOrWhiteSpace(history?.LastPurchase) ? 0 : 36;
            float height = 55 + rowHeight * (empty ? 1 : rows!.Length) + footer;
            const float inset = 8, gap = 12;
            float scale = Mathf.Min(1, Mathf.Min((root.rect.width - 2 * inset) / width, (root.rect.height - 2 * inset) / height));
            if (scale <= 0) return;
            var color = new Color(.09f, .10f, .10f, .97f);
            var ink = new Color(.96f, .97f, .96f);
            var muted = new Color(.75f, .79f, .77f);
            var green = new Color(.59f, .80f, .59f);
            var rule = new Color(.24f, .27f, .25f);
            _popover = ClinicUI.Panel("Addiction details", root, color);
            ClinicUI.Round(_popover.GetComponent<Image>());
            _popover.SetAsLastSibling();
            _popover.pivot = new Vector2(0, 1);
            _popover.anchorMin = _popover.anchorMax = root.pivot;
            _popover.sizeDelta = new Vector2(width, height);
            _popover.localScale = Vector3.one * scale;
            var right = root.InverseTransformPoint(anchor.TransformPoint(new Vector3(anchor.rect.xMax, anchor.rect.yMax)));
            var left = root.InverseTransformPoint(anchor.TransformPoint(new Vector3(anchor.rect.xMin, anchor.rect.yMin)));
            float x = right.x + gap;
            float y = right.y;
            if (x + width * scale > root.rect.xMax - inset) x = left.x - gap - width * scale;
            if (x < root.rect.xMin + inset)
            {
                x = (left.x + right.x - width * scale) * .5f;
                y = left.y - gap - height * scale >= root.rect.yMin + inset ? left.y - gap : right.y + gap + height * scale;
            }
            _popover.anchoredPosition = new Vector2(
                Mathf.Clamp(x, root.rect.xMin + inset, root.rect.xMax - inset - width * scale),
                Mathf.Clamp(y, root.rect.yMin + inset + height * scale, root.rect.yMax - inset));

            AddLabel("Addiction by substance", margin, 7, width - 2 * margin, ink, size: 20).fontStyle = FontStyle.Bold;
            Place(ClinicUI.Panel("Rule", _popover, rule), margin, 42, width - 2 * margin, 1);

            if (empty) AddLabel("No purchase history yet", margin, 46, width - 2 * margin, muted);
            else
            {
                for (int i = 0; i < rows!.Length; i++)
                {
                    var (id, score) = (rows[i].Key, rows[i].Value);
                    float top = 46 + i * rowHeight;
                    AddLabel(BatchProducts.Name(id), margin, top, 153, ink);
                    Place(ClinicUI.Panel("Track", _popover, rule), 177, top + 12, 80, 7);
                    Place(ClinicUI.Panel("Addiction", _popover, green), 177, top + 12, 80 * Mathf.Clamp01((float)score.Level), 7);
                    string trend = score.Change > .001 ? " ↑" : score.Change < -.001 ? " ↓" : "";
                    AddLabel($"{score.Level:0%}{trend}", 264, top, 68, ink, TextAnchor.MiddleRight).fontStyle = FontStyle.Bold;
                }
            }
            if (footer > 0)
            {
                Place(ClinicUI.Panel("Rule", _popover, rule), margin, height - 44, width - 2 * margin, 1);
                AddLabel(history!.LastPurchase, margin, height - 40, width - 2 * margin, muted, size: 16);
            }

            Text AddLabel(string value, float x, float y, float labelWidth, Color labelColor,
                TextAnchor alignment = TextAnchor.MiddleLeft, int size = 17)
            {
                var label = ClinicUI.Label("Addiction text", _popover!, value, size, labelColor, alignment);
                label.supportRichText = false;
                ClinicUI.Fit(label, 13);
                Place(label.rectTransform, x, y, labelWidth, rowHeight);
                return label;
            }
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
