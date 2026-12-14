using System;
using System.Linq;
using HarmonyLib;
using S1API.Input;
using Schedule2.Core.Market;
using Schedule2.Products;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Market
{
    internal sealed class CustomerAddictionUI
    {
        private const string Screen = "ScheduleOne.UI.Handover.HandoverScreen";
        private const string Panel = Screen + "CustomerInfoPanel";
        private const string View = "View addiction by drug";
        private const float Inset = 8, Gap = 8;
        private static CustomerAddictionUI? _current;

        private readonly string _customerId;
        private readonly Canvas _canvas;
        private readonly RectTransform _root;
        private readonly RectTransform _panel;
        private readonly RectTransform? _meter;
        private readonly RectTransform _trigger;
        private readonly Text _label;
        private readonly int _openedFrame = Time.frameCount;
        private readonly float _opened = Time.unscaledTime;
        private RectTransform? _popover;
        private bool _pinned;
        private bool _dismissed;
        private float _nextRefresh;
        private (string Id, double Level, double Change)[] _rows = Array.Empty<(string, double, double)>();
        private string? _emptyMessage;
        private string? _lastPurchase;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            // Some builds pass extra arguments to Open. A missing overload or a failed
            // patch on one type must not prevent the other handover hook from working.
            bool installed = false;
            foreach (string name in new[] { Panel, Screen })
            {
                var type = GameBridge.GetGameType(name);
                if (type == null) continue;
                foreach (var method in AccessTools.GetDeclaredMethods(type))
                {
                    if (method.IsStatic || method.IsGenericMethod || method.Name is not ("Open" or "Close")) continue;
                    try
                    {
                        string hook = method.Name == "Close" ? nameof(Reset) :
                            name == Panel ? nameof(OpenPanel) : nameof(OpenScreen);
                        harmony.Patch(method, postfix: new HarmonyMethod(typeof(CustomerAddictionUI), hook));
                        if (method.Name == "Open") installed = true;
                    }
                    catch (Exception error) { ClinicUI.ReportFailure($"Customer addiction {type.Name}.{method.Name}", error); }
                }
            }
            if (!installed) ClinicUI.ReportFailure("Customer addiction integration", new MissingMethodException(Panel, "Open"));
        }

        private static void OpenPanel(object __instance, object[] __args) => Attach(__instance, __args, false);

        private static void OpenScreen(object __instance, object[] __args)
        {
            // Screen.Open normally opens the info panel itself. Keep the more precise
            // attachment and avoid a second request when the two postfixes nest.
            if (_current?._openedFrame != Time.frameCount) Attach(__instance, __args, true);
        }

        private static void Attach(object owner, object[] args, bool fromScreen)
        {
            try
            {
                object? panel = fromScreen ? Member(owner, "CustomerInfoPanel", "_customerInfoPanel") : owner;
                var id = args.Select(CustomerId).FirstOrDefault(value => value != null) ?? CustomerId(panel);
                if (id == null)
                {
                    // Contract and offer modes keep the buyer on different members.
                    var screen = fromScreen ? owner : GameBridge.NativeSingleton(Screen);
                    id = CustomerId(Member(screen, "CurrentMode", "_currentMode")) ?? CustomerId(screen);
                }
                if (id == null)
                {
                    // An outer overload can have no buyer argument of its own.
                    if (_current?._openedFrame != Time.frameCount) Reset();
                    return;
                }

                // Native UI references can be GameObjects, RectTransforms or graphics.
                // In IL2CPP a Transform wrapper need not be a managed RectTransform.
                var meter = RectOf(Member(panel, "AddictionContainer", "_addictionContainer", "AddictionBar"));
                var card = RectOf(Member(panel, "Container")) ?? RectOf(panel) ?? RectOf(meter?.parent) ??
                    RectOf(Member(owner, "Canvas", "Container")) ?? RectOf(owner) ?? meter;
                if (card == null) { Reset(); return; }
                if (_current is { } current && current._customerId == id && current._panel == card) return;
                Reset();
                if (meter == null)
                    meter = GameBridge.Hierarchy(card).FirstOrDefault(node =>
                        node.name.IndexOf("addiction", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        node.name.IndexOf("dependence", StringComparison.OrdinalIgnoreCase) >= 0)
                        ?.GetComponent<RectTransform>();

                // The native bar may be hidden, clipped or have no area until layout.
                // Keep the control outside it and use the original bar only for hovering.
                var canvas = GameBridge.ComponentAbove<Canvas>(card);
                if (canvas == null) return;
                _current = new CustomerAddictionUI(id, canvas.rootCanvas != null ? canvas.rootCanvas : canvas, card, meter);
                DependenceSync.Request(id);
            }
            catch (Exception error) { ClinicUI.ReportFailure("Customer addiction card", error); }
        }

        private static object? Member(object? target, params string[] names)
        {
            if (target == null || target is UnityEngine.Object native && native == null) return null;
            foreach (string name in names)
                if (GameBridge.GetMember(target, name) is { } member &&
                    (member is not UnityEngine.Object obj || obj != null)) return member;
            return null;
        }

        private static string? CustomerId(object? source)
        {
            if (source == null) return null;
            var customer = Member(source, "CurrentCustomer", "_customer", "Customer") ?? source;
            var npc = Member(customer, "NPC", "_npc");
            if (npc == null && (customer.GetType().Name == "NPCData" ||
                GameBridge.GetGameType("ScheduleOne.NPCs.NPC")?.IsInstanceOfType(customer) == true))
                npc = customer;
            var id = Member(npc, "ID") as string;
            if (string.IsNullOrWhiteSpace(id))
            {
                var basic = Member(npc, "BasicInfo") ?? Member(Member(npc, "NPCData"), "BasicInfo");
                id = Member(basic, "ID") as string;
            }
            return string.IsNullOrWhiteSpace(id) ? null : id;
        }

        private static RectTransform? RectOf(object? value) => value switch
        {
            GameObject go when go != null => go.GetComponent<RectTransform>(),
            Component component when component != null => component.GetComponent<RectTransform>(),
            _ => null
        };

        private CustomerAddictionUI(string id, Canvas canvas, RectTransform panel, RectTransform? meter)
        {
            _customerId = id;
            _canvas = canvas;
            _root = canvas.GetComponent<RectTransform>();
            _panel = panel;
            _meter = meter;
            var button = ClinicUI.Button("Customer addiction by drug", _root, View, 16, Toggle, out _label);
            _trigger = button.GetComponent<RectTransform>();
            Prepare(_trigger, 204, 34);
            _label.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(_label, 12);
            PositionButton(_root.rect);
        }

        private void Prepare(RectTransform rect, float width, float height)
        {
            rect.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            ClinicUI.Round(rect.GetComponent<Image>());
            rect.pivot = new Vector2(0, 1);
            rect.anchorMin = rect.anchorMax = _root.pivot;
            rect.sizeDelta = new Vector2(width, height);
        }

        internal static void Reset()
        {
            if (_current == null) return;
            Remove(_current._popover);
            Remove(_current._trigger);
            _current = null;
        }

        private static void Remove(RectTransform? rect)
        {
            if (rect == null) return;
            rect.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(rect.gameObject);
        }

        internal static void UpdateHover()
        {
            try { _current?.Update(); }
            catch (Exception error) { Reset(); ClinicUI.ReportFailure("Customer addiction details", error); }
        }

        private void Toggle()
        {
            _pinned = !_pinned;
            _dismissed = !_pinned;
            _label.text = _pinned ? "Hide addiction by drug" : View;
        }

        private void Update()
        {
            if (_trigger == null || _panel == null || _root == null || _canvas == null)
            {
                Reset();
                return;
            }
            var bounds = _root.rect;
            if (!_panel.gameObject.activeInHierarchy || !_canvas.isActiveAndEnabled || bounds.width <= 2 * Inset ||
                bounds.height <= 2 * Inset)
            {
                if (_trigger.gameObject.activeSelf) _trigger.gameObject.SetActive(false);
                if (_popover != null && _popover.gameObject.activeSelf) _popover.gameObject.SetActive(false);
                // Opening animations can activate the panel a frame after Open.
                if (Time.unscaledTime - _opened > 1f) Reset();
                return;
            }
            if (!_trigger.gameObject.activeSelf) _trigger.gameObject.SetActive(true);
            PositionButton(bounds);

            // Use the game's virtual cursor. Only our button consumes pointer events.
            var camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            Vector2 point = Controls.MousePosition;
            bool button = RectTransformUtility.RectangleContainsScreenPoint(_trigger, point, camera);
            bool meter = !button && _meter != null && _meter.gameObject.activeInHierarchy &&
                RectTransformUtility.RectangleContainsScreenPoint(_meter, point, camera);
            if (!button && !meter) _dismissed = false;
            if (!button && (meter || _pinned) && Controls.GetButtonDown(ButtonCode.PrimaryClick)) Toggle();

            bool show = _pinned || (!_dismissed && (button || meter));
            if (show && (_popover == null || Time.unscaledTime >= _nextRefresh))
            {
                _nextRefresh = Time.unscaledTime + .25f;
                Refresh();
            }
            if (_popover == null) return;
            if (_popover.gameObject.activeSelf != show) _popover.gameObject.SetActive(show);
            if (show) PositionTip(_popover, bounds);
        }

        private void PositionButton(Rect bounds)
        {
            var panel = _panel.rect;
            var size = _trigger.sizeDelta;
            float x, y;
            if (_panel == _root || panel.width <= 0 || panel.height <= 0 || panel.height >= bounds.height * .9f)
            {
                x = bounds.xMax - Inset - size.x;
                y = bounds.yMax - Inset;
            }
            else
            {
                var below = _root.InverseTransformPoint(_panel.TransformPoint(new Vector3(panel.center.x, panel.yMin)));
                x = below.x - size.x / 2;
                y = below.y - Gap;
                if (y - size.y < bounds.yMin + Inset)
                    y = _root.InverseTransformPoint(_panel.TransformPoint(new Vector3(0, panel.yMax))).y + Gap + size.y;
            }
            var position = new Vector2(
                Mathf.Clamp(x, bounds.xMin + Inset, bounds.xMax - Inset - size.x),
                Mathf.Clamp(y, bounds.yMin + Inset + size.y, bounds.yMax - Inset));
            if (_trigger.anchoredPosition != position) _trigger.anchoredPosition = position;
        }

        private void PositionTip(RectTransform tip, Rect bounds)
        {
            var size = tip.sizeDelta;
            float scale = Mathf.Min(1, Mathf.Min((bounds.width - 2 * Inset) / size.x, (bounds.height - 2 * Inset) / size.y));
            var targetScale = Vector3.one * scale;
            if (tip.localScale != targetScale) tip.localScale = targetScale;
            size *= scale;
            var top = _trigger.anchoredPosition;
            var buttonSize = _trigger.sizeDelta;
            float x = top.x + buttonSize.x + Gap;
            float y = top.y;
            if (x + size.x > bounds.xMax - Inset) x = top.x - Gap - size.x;
            if (x < bounds.xMin + Inset)
            {
                x = top.x + (buttonSize.x - size.x) / 2;
                float bottom = top.y - buttonSize.y - Gap;
                y = bottom - size.y >= bounds.yMin + Inset ? bottom : top.y + Gap + size.y;
            }
            var position = new Vector2(
                Mathf.Clamp(x, bounds.xMin + Inset, bounds.xMax - Inset - size.x),
                Mathf.Clamp(y, bounds.yMin + Inset + size.y, bounds.yMax - Inset));
            if (tip.anchoredPosition != position) tip.anchoredPosition = position;
        }

        private void Refresh()
        {
            // Copy the displayed values. A host can mutate an existing record and a
            // client may receive its first snapshot while the pointer stays still.
            var history = DependenceSync.Get(_customerId);
            var rows = CustomerDirectory.Breakdown(history);
            string empty = history == null && !GameBridge.IsHost
                ? Time.unscaledTime - _opened < 5f ? "Waiting for the host..." : "History unavailable from the host"
                : "No purchases recorded yet";
            if (_popover != null && _emptyMessage == empty && _lastPurchase == history?.LastPurchase &&
                _rows.SequenceEqual(rows)) return;
            Remove(_popover);
            _rows = rows;
            _emptyMessage = empty;
            _lastPurchase = history?.LastPurchase;

            const float rowHeight = 31, width = 348, margin = 16;
            float footer = string.IsNullOrWhiteSpace(_lastPurchase) ? 0 : 36;
            float height = 55 + rowHeight * Math.Max(1, rows.Length) + footer;
            var color = new Color(.09f, .10f, .10f, .97f);
            var ink = new Color(.96f, .97f, .96f);
            var muted = new Color(.75f, .79f, .77f);
            var green = new Color(.59f, .80f, .59f);
            var rule = new Color(.24f, .27f, .25f);
            _popover = ClinicUI.Panel("Addiction details", _root, color);
            Prepare(_popover, width, height);
            AddLabel("Addiction by substance", margin, 7, width - 2 * margin, ink, size: 20).fontStyle = FontStyle.Bold;
            Place(ClinicUI.Panel("Rule", _popover, rule), margin, 42, width - 2 * margin, 1);

            if (rows.Length == 0) AddLabel(empty, margin, 46, width - 2 * margin, muted);
            for (int i = 0; i < rows.Length; i++)
            {
                var (id, level, change) = rows[i];
                float top = 46 + i * rowHeight;
                AddLabel(BatchProducts.Name(id), margin, top, 153, ink);
                Place(ClinicUI.Panel("Track", _popover, rule), 177, top + 12, 80, 7);
                Place(ClinicUI.Panel("Addiction", _popover, green), 177, top + 12, 80 * Mathf.Clamp01((float)level), 7);
                AddLabel(CustomerDirectory.Reading(level, change), 264, top, 68, ink, TextAnchor.MiddleRight)
                    .fontStyle = FontStyle.Bold;
            }
            if (footer > 0)
            {
                Place(ClinicUI.Panel("Rule", _popover, rule), margin, height - 44, width - 2 * margin, 1);
                AddLabel(_lastPurchase!, margin, height - 40, width - 2 * margin, muted, size: 16);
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
