using System;
using System.Reflection;
using S1API.Map;
using Schedule2.Clinic;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;
using Cartel = S1API.Cartel.Cartel;

namespace Schedule2.Market
{
    // The phone keeps screens alive and rotates their parent when switching apps.
    // Use Contacts' stationary map viewport, never the shared phone canvas.
    internal static class RegionInfluence
    {
        internal const string Contacts = "ScheduleOne.UI.Phone.ContactsApp.ContactsApp";
        private static float _next;
        private static Component? _app;
        private static MemberInfo? _activeApp;
        private static RectTransform? _panel, _fill;
        private static Text? _influence, _reputation;
        private static float _bottom;
        private static Region? _region;
        private static int _percent;
        private static int? _streetRep;

        internal static void Opened(object app)
        {
            if (app is Component screen && screen != null && GameBridge.GetMember(app, "RegionUIs") != null)
                _app = screen;
            _next = 0;
        }

        internal static void Hide()
        {
            if (_panel != null && _panel.gameObject.activeSelf) _panel.gameObject.SetActive(false);
        }

        internal static GameObject? ActiveApp()
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            if (_activeApp == null && GameBridge.GetGameType("ScheduleOne.UI.Phone.Phone") is { } phone)
                _activeApp = (MemberInfo?)phone.GetProperty("ActiveApp", flags) ?? phone.GetField("ActiveApp", flags);
            return (_activeApp switch
            {
                PropertyInfo p => p.GetValue(null),
                FieldInfo f => f.GetValue(null),
                _ => null
            }) as GameObject;
        }

        internal static void Tick()
        {
            // SetPhoneClosed hides any existing panel on the transition.
            if (MarketMessages.PhoneClosed) return;
            if (!ClinicModule.Ready) { Hide(); return; }
            bool visible = _panel != null && _panel.gameObject.activeSelf;
            if (!visible && Time.unscaledTime < _next) return;
            try
            {
                // Check ownership every frame while visible, even during the
                // quarter-second between data updates or a direct app switch.
                var active = ActiveApp();
                if (active == null || !active.activeInHierarchy ||
                    visible && !_panel!.IsChildOf(active.transform))
                {
                    Hide();
                    _next = Time.unscaledTime + .2f;
                    return;
                }
                if (Time.unscaledTime < _next) return;
                _next = Time.unscaledTime + .25f;
                if (_app == null) _app = GameBridge.NativeSingleton(Contacts) as Component;
                if (_app == null || GameBridge.GetMember(_app, "RegionUIs") == null ||
                    RectOf(GameBridge.GetMember(_app, "ScrollRect")) is not { } screen ||
                    screen == null || !screen.gameObject.activeInHierarchy || !screen.IsChildOf(active.transform) ||
                    screen.rect.width <= 0 || screen.rect.height <= 0)
                {
                    Hide();
                    return;
                }

                // Only the six game regions have an S1API influence value. A locked
                // or expansion region keeps its native unlock instructions.
                if (RectOf(GameBridge.GetMember(_app, "RegionLockedContainer")) is { } locked &&
                    locked.gameObject.activeInHierarchy ||
                    !Enum.TryParse<Region>(GameBridge.GetMember(_app, "SelectedRegion")?.ToString(), out var region) ||
                    !Enum.IsDefined(typeof(Region), region))
                {
                    Hide();
                    return;
                }

                if (_panel == null || _panel.parent != screen) Build(screen);
                if (!_panel!.gameObject.activeSelf) _panel.gameObject.SetActive(true);
                // Stay above the scrollbar and any native lower panel in this layout.
                float bottom = .032f;
                if (RectOf(GameBridge.GetMember(_app, "LowerContainer")) is { } lower &&
                    lower.gameObject.activeInHierarchy && screen.rect.height > 0)
                {
                    var edge = lower.TransformPoint(new Vector3(lower.rect.center.x, lower.rect.yMax));
                    var local = screen.InverseTransformPoint(edge);
                    bottom = Mathf.Clamp((local.y - screen.rect.yMin) / screen.rect.height + .012f, bottom, .26f);
                }
                // The native map already excludes the selected customer's details.
                if (_bottom != bottom)
                {
                    ClinicUI.Stretch(_panel, new Vector2(.018f, bottom), new Vector2(.972f, bottom + .1f));
                    _bottom = bottom;
                }
                float? value = Cartel.Instance?.Influence?.GetInfluence(region);
                int percent = value is float v && float.IsFinite(v) && v >= 0 ?
                    Mathf.RoundToInt(Mathf.Clamp01(v) * 100) : -1;
                if (_region != region || _percent != percent)
                {
                    _influence!.text = $"{region}   ·   Cartel influence  " + (percent < 0 ? "—" : $"{percent}%");
                    ClinicUI.Stretch(_fill!, Vector2.zero, new Vector2(Math.Max(0, percent) / 100f, 1));
                    _region = region;
                    _percent = percent;
                }
                var reputation = GroupSync.Reputation;
                if (_streetRep != reputation)
                {
                    _reputation!.text = reputation is int rep ? MarketMessages.ReputationText(rep) : "";
                    _streetRep = reputation;
                }
            }
            catch (Exception error)
            {
                Hide();
                _next = Time.unscaledTime + 1f;
                ClinicUI.ReportFailure("Reading regional cartel influence in Contacts", error);
            }
        }

        private static RectTransform? RectOf(object? value) => value switch
        {
            Component c when c != null => c.GetComponent<RectTransform>(),
            GameObject go when go != null => go.GetComponent<RectTransform>(),
            _ => null
        };

        private static void Build(RectTransform screen)
        {
            Remove();
            _panel = ClinicUI.Panel("Schedule 2 region", screen, new Color32(37, 40, 42, 247));
            _panel.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            ClinicUI.Round(_panel.GetComponent<Image>());
            _influence = ClinicUI.Label("Cartel influence", _panel, "", 20, Color.white, TextAnchor.MiddleLeft);
            _influence.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(_influence, 12);
            ClinicUI.Stretch(_influence.rectTransform, new Vector2(.024f, .17f), new Vector2(.63f, 1));
            _reputation = ClinicUI.Label("Street reputation", _panel, "", 18,
                new Color32(174, 222, 172, 255), TextAnchor.MiddleRight);
            ClinicUI.Fit(_reputation, 11);
            ClinicUI.Stretch(_reputation.rectTransform, new Vector2(.64f, .17f), new Vector2(.976f, 1));
            var track = ClinicUI.Panel("Scale", _panel, new Color32(89, 96, 96, 255));
            ClinicUI.Stretch(track, new Vector2(.024f, .09f), new Vector2(.976f, .17f));
            _fill = ClinicUI.Panel("Influence level", track, new Color32(250, 156, 87, 255));
        }

        private static void Remove()
        {
            Hide();
            if (_panel != null) UnityEngine.Object.Destroy(_panel.gameObject);
            _panel = _fill = null;
            _influence = _reputation = null;
            _bottom = 0;
            _region = null;
            _streetRep = null;
        }

        internal static void Reset()
        {
            Remove();
            _app = null;
            _next = 0;
        }
    }
}
