using System;
using System.Collections.Generic;
using HarmonyLib;
using Schedule2.Config;
using Schedule2.Logistics;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Playtest
{
    internal static class PlaytestSettings
    {
        private const string SettingsType = "ScheduleOne.UI.MainMenu.SettingsScreen";
        private static readonly Color Surface = new Color(0.18f, 0.18f, 0.18f);
        private static readonly Color Control = new Color(0.43f, 0.43f, 0.43f);
        private static readonly Color Tab = new Color(0.28f, 0.28f, 0.28f);
        private static readonly Color Muted = new Color(0.82f, 0.82f, 0.82f);
        private static Sprite? _buttonSprite;
        private static Font? _font;
        private static RectTransform? _host;
        private static RectTransform? _panel;
        private static readonly List<GameObject> NativePanels = new();
        private static GameObject? _covered;
        private static bool _open;
        private static Text? _tabLabel;
        private static CanvasGroup? _actions;
        private static Button? _tab;
        private static Button? _switch, _motion, _sound, _nelson;
        private static Text? _motionLabel, _soundLabel;
        private static readonly Button?[,] Actions = new Button?[4, 5];
        private static RectTransform? _check;
        private static Text? _toggle;
        private static Text? _detail;
        private static Text? _status;

        internal static void Initialize()
        {
            try
            {
                var type = GameBridge.GetGameType(SettingsType);
                var open = type == null ? null : AccessTools.Method(type, "OnOpen", Type.EmptyTypes);
                if (open == null) throw new MissingMethodException(SettingsType, "OnOpen");
                var harmony = new HarmonyLib.Harmony("schedule2.playtest-settings");
                harmony.Patch(open, postfix: new HarmonyMethod(typeof(PlaytestSettings), nameof(OnSettingsOpen)));
                // Builds of the game use different category argument types.
                foreach (var method in AccessTools.GetDeclaredMethods(type))
                {
                    if (method.Name is not ("ShowCategory" or "OnClose")) continue;
                    try { harmony.Patch(method, prefix: new HarmonyMethod(typeof(PlaytestSettings), nameof(ClosePanel))); }
                    catch (Exception error) { ClinicUI.ReportFailure("Settings " + method.Name, error); }
                }
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Schedule 2 settings registration", exception);
            }
        }

        private static void OnSettingsOpen(object __instance)
        {
            try
            {
                ClosePanel();
                var categories = GameBridge.GetMember(__instance, "Categories");
                if (categories == null) return;
                NativePanels.Clear();
                foreach (var item in DispatchNative.Items(categories))
                    if (GameBridge.GetMember(item, "Panel") is GameObject page && page != null)
                        NativePanels.Add(page);
                if (NativePanels.Count == 0) return;
                var anchor = NativePanels[0].GetComponent<RectTransform>();
                if (anchor == null || anchor.parent == null) return;
                if (_host == null || _host.parent != anchor.parent || _panel == null || _tab == null)
                {
                    RemoveHost();
                    Build(anchor);
                    // A click on the already selected tab can leave the same native page active.
                    foreach (var item in DispatchNative.Items(categories))
                    {
                        try
                        {
                            if (GameBridge.GetMember(item, "Button") is Button button && button != null)
                                GameBridge.OnButtonClick(button, ClosePanel);
                        }
                        catch (Exception error) { ClinicUI.ReportFailure("Settings tab shortcut", error); }
                    }
                }
                _host!.SetAsLastSibling();
            }
            catch (Exception exception)
            {
                RemoveHost();
                ClinicUI.ReportFailure("Schedule 2 settings screen", exception);
            }
        }

        private static void RemoveHost()
        {
            _open = false;
            _covered = null;
            if (_host != null)
            {
                _host.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(_host.gameObject);
            }
            _host = _panel = null;
            _tab = null;
            _tabLabel = null;
            Array.Clear(Actions, 0, Actions.Length);
        }

        private static void Build(RectTransform anchor)
        {
            // Use the settings artwork without cloning the game's components or event listeners.
            _font = anchor.GetComponentInChildren<Text>(true)?.font;
            _buttonSprite = null;
            foreach (var control in GameBridge.ComponentsInHierarchy<Selectable>(anchor))
            {
                if (control is Toggle or Scrollbar or Slider || control.targetGraphic is not Image image ||
                    image.type != Image.Type.Sliced || image.sprite == null) continue;
                _buttonSprite = image.sprite;
                break;
            }

            _host = ClinicUI.Panel("Schedule2Settings", anchor.parent, Color.clear);
            // A binding or skin failure must never strand a raycast blocker over Settings.
            _host.gameObject.SetActive(false);
            _host.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            _host.anchorMin = anchor.anchorMin;
            _host.anchorMax = anchor.anchorMax;
            _host.pivot = anchor.pivot;
            _host.sizeDelta = anchor.sizeDelta;
            _host.anchoredPosition = anchor.anchoredPosition;

            _tab = AddButton("Schedule2Tab", _host, "Schedule 2", TogglePanel, out _tabLabel);
            _tab.targetGraphic.color = Tab;
            // The in-game menu adds a seventh category. Keep this shortcut on the title line.
            Place(_tab.transform, .815f, 1.12f, 1f, 1.215f);

            _panel = ClinicUI.Panel("PlaytestTools", _host, Surface, blocksRaycasts: true);
            _panel.gameObject.SetActive(false);
            Place(_panel, 0f, 0f, 1f, 1f);
            AddLabel("Heading", _panel, "Playtest tools", Color.white, .03f, .79f, .24f, .98f);
            BuildSwitch(anchor);
            _detail = AddLabel("Detail", _panel, "", Muted, .40f, .79f, .97f, .98f);

            var rows = ClinicUI.Panel("Actions", _panel, Color.clear);
            Place(rows, .03f, .245f, .97f, .79f);
            _actions = rows.gameObject.AddComponent<CanvasGroup>();
            AddRow(0, "Add items", ("Clean codeine", PlaytestActions.GiveCleanCodeine),
                ("Cut codeine", PlaytestActions.GiveCutCodeine), ("Pharma Cut", PlaytestActions.GivePharmaCut),
                ("Clinic set ×5", () => PlaytestActions.GiveSamples(false)), ("Lab set ×4", () => PlaytestActions.GiveSamples(true)));
            AddRow(1, "Orders", ("Post stock", PlaytestActions.PostStock), ("Send order", PlaytestActions.SendOrder),
                ("Find rival meetup", PlaytestActions.FindRival));
            AddRow(2, "Events", ("Report side effect", PlaytestActions.ReportSideEffect),
                ("Reject next cut", PlaytestActions.ForceNextCutRejection), ("Visit bunker", PlaytestActions.VisitBunker));
            AddRow(3, "Street rep", ("−10", () => PlaytestActions.ChangeReputation(-10)),
                ("+10", () => PlaytestActions.ChangeReputation(10)));
            // These options apply in ordinary play too. Keep them outside the tools group.
            var effects = ClinicUI.Panel("Effects", _panel, Color.clear);
            Place(effects, .03f, .106f, .97f, .245f);
            AddLabel("Name", effects, "Effects", Color.white, 0, 0, .18f, 1);
            _motion = AddButton("EffectMotion", effects, "", () => SetEffectOption(true), out _motionLabel);
            _sound = AddButton("EffectSound", effects, "", () => SetEffectOption(false), out _soundLabel);
            _nelson = AddButton("NelsonCall", effects, "Find Nelson's call", () => Run(NelsonCall.Locate), out _);
            Place(_motion.transform, .197f, .18f, .454f, .82f);
            Place(_sound.transform, .466f, .18f, .723f, .82f);
            Place(_nelson.transform, .735f, .18f, 1, .82f);
            _status = AddLabel("Result", _panel, "", Color.white, .03f, .004f, .97f, .106f);
            _host.gameObject.SetActive(true);
        }

        private static void BuildSwitch(RectTransform anchor)
        {
            var hit = AddButton("EnableTools", _panel!, "", ToggleTools, out _toggle);
            _switch = hit;
            Place(hit.transform, .24f, .805f, .39f, .965f);
            hit.targetGraphic.color = Color.clear;
            Place(_toggle.transform, .5f, 0f, 1f, 1f);
            _toggle.alignment = TextAnchor.MiddleLeft;

            var background = ClinicUI.Panel("Background", hit.transform, Control);
            Place(background, .10f, .24f, .35f, .76f);
            var circle = background.GetComponent<Image>();
            hit.targetGraphic = circle;
            _check = ClinicUI.Panel("Checkmark", background, Color.white);
            Place(_check, .2f, .2f, .8f, .8f);
            var check = _check.GetComponent<Image>();
            foreach (var sample in GameBridge.ComponentsInHierarchy<Toggle>(anchor))
            {
                // A dropdown template also contains a toggle, but its background spans the entire row.
                if (sample.targetGraphic is not Image native || native.sprite == null) continue;
                var rect = native.rectTransform.rect;
                if (rect.width <= 0 || Mathf.Abs(rect.width - rect.height) > rect.width * .1f) continue;
                circle.sprite = native.sprite;
                check.sprite = GameBridge.GetMember(sample, "graphic") is Image mark && mark.sprite != null
                    ? mark.sprite : native.sprite;
                return;
            }
            ClinicUI.Round(circle);
            ClinicUI.Round(check);
        }

        private static void AddRow(int row, string title, params (string text, Func<string> run)[] actions)
        {
            var line = ClinicUI.Panel(title, _actions!.transform, Color.clear);
            var top = 1f - row * 0.25f;
            Place(line, 0, top - .25f, 1, top);
            AddLabel("Name", line, title, Color.white, 0, 0, .18f, 1);
            float width = .815f / actions.Length;
            for (int i = 0; i < actions.Length; i++)
            {
                var (text, run) = actions[i];
                var button = AddButton(text, line, text, () => Run(run), out _);
                Actions[row, i] = button;
                float left = .185f + i * width;
                Place(button.transform, left + .012f, .18f, left + width, .82f);
            }
        }

        private static Button AddButton(string name, Transform parent, string text, Action clicked, out Text label)
        {
            var button = ClinicUI.Button(name, parent, text, 15, clicked, out label, Control, Color.white);
            var image = button.GetComponent<Image>();
            if (_buttonSprite != null)
            {
                image.sprite = _buttonSprite;
                image.type = Image.Type.Sliced;
            }
            else ClinicUI.Round(image);
            var colors = button.colors;
            colors.highlightedColor = new Color(.82f, .82f, .82f);
            colors.pressedColor = new Color(.67f, .67f, .67f);
            button.colors = colors;
            StyleText(label);
            return button;
        }

        private static Text AddLabel(string name, Transform parent, string text, Color color,
            float left, float bottom, float right, float top)
        {
            var label = ClinicUI.Label(name, parent, text, 15, color, TextAnchor.MiddleLeft);
            Place(label.transform, left, bottom, right, top);
            StyleText(label);
            return label;
        }

        private static void StyleText(Text text)
        {
            if (_font != null) text.font = _font;
            text.fontStyle = FontStyle.Bold;
            text.supportRichText = false;
            ClinicUI.Fit(text, 13);
        }

        private static void Place(Transform rect, float left, float bottom, float right, float top) =>
            ClinicUI.Stretch(rect.GetComponent<RectTransform>(), new Vector2(left, bottom), new Vector2(right, top));

        private static void TogglePanel()
        {
            if (_panel == null || _tab == null) return;
            if (_open)
            {
                ClosePanel();
                return;
            }
            try
            {
                _covered = NativePanels.Find(page => page != null && page.activeInHierarchy);
                Refresh("");
                _tab.targetGraphic.color = Control;
                if (_tabLabel != null) _tabLabel.text = "Back";
                _open = true;
                _panel.gameObject.SetActive(true);
            }
            catch (Exception error)
            {
                ClosePanel();
                ClinicUI.ReportFailure("Opening Schedule 2 settings", error);
            }
        }

        private static void ClosePanel()
        {
            _open = false;
            _covered = null;
            if (_panel != null) _panel.gameObject.SetActive(false);
            if (_tabLabel != null) _tabLabel.text = "Schedule 2";
            if (_tab != null && _tab.targetGraphic != null) _tab.targetGraphic.color = Tab;
        }

        // A native tab can switch pages directly, without going through ShowCategory.
        internal static void LateUpdate()
        {
            if (!_open) return;
            if (_panel == null || !_panel.gameObject.activeInHierarchy ||
                NativePanels.Find(page => page != null && page.activeInHierarchy) != _covered) ClosePanel();
        }

        // Automatic navigation can select Display controls hidden behind our panel.
        // Keep the native tabs untouched and let the Schedule 2 tab close this page.
        private static void LinkControls(bool available)
        {
            if (_tab == null || _switch == null || _motion == null || _sound == null || _nelson == null) return;
            _switch.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = _tab,
                selectOnRight = _tab, selectOnDown = available ? Actions[0, 0] : _motion };
            _motion.navigation = new Navigation { mode = Navigation.Mode.Explicit,
                selectOnUp = available ? Actions[3, 0] : _switch, selectOnRight = _sound };
            _sound.navigation = new Navigation { mode = Navigation.Mode.Explicit,
                selectOnUp = available ? Actions[3, 1] : _switch, selectOnLeft = _motion,
                selectOnRight = _nelson.interactable ? _nelson : null };
            _nelson.navigation = new Navigation { mode = Navigation.Mode.Explicit,
                selectOnUp = available ? Actions[3, 1] : _switch, selectOnLeft = _sound };
            static Button? Below(int row, int col)
            {
                while (col > 0 && Actions[row + 1, col] == null) --col;
                return Actions[row + 1, col];
            }
            for (int row = 0; row < Actions.GetLength(0); row++)
            for (int col = 0; col < Actions.GetLength(1); col++)
            {
                var button = Actions[row, col];
                if (button == null) continue;
                button.navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = row == 0 ? _switch : Actions[row - 1, col],
                    selectOnDown = row == 3 ? (col == 0 ? _motion : _sound) : Below(row, col),
                    selectOnLeft = col == 0 ? null : Actions[row, col - 1],
                    selectOnRight = col == Actions.GetLength(1) - 1 ? null : Actions[row, col + 1]
                };
            }
        }

        private static void SetEffectOption(bool motion)
        {
            try
            {
                bool reduced = ModConfig.ReduceEffectMotion, sound = ModConfig.EffectSound;
                ModConfig.SetEffectOptions(motion ? !reduced : reduced, motion ? sound : !sound);
                Refresh("");
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Saving effect settings", exception);
                Refresh("Could not save effect settings.");
            }
        }

        private static void ToggleTools()
        {
            bool enabled = !ModConfig.PlaytestToolsEnabled;
            if (!enabled) PlaytestActions.Reset();
            try
            {
                ModConfig.SetPlaytestToolsEnabled(enabled);
                Refresh("");
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Saving playtest tools setting", exception);
                Refresh("Could not save the setting.");
            }
        }

        private static void Run(Func<string> action)
        {
            try
            {
                Refresh(action());
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Playtest action", exception);
                Refresh("Could not complete this action. Check the MelonLoader log.");
            }
        }

        private static void Refresh(string result)
        {
            bool enabled = ModConfig.PlaytestToolsEnabled;
            bool available = PlaytestActions.Available;
            if (_nelson != null) _nelson.interactable = NelsonCall.Available;
            _motionLabel!.text = ModConfig.ReduceEffectMotion ? "Motion   Reduced" : "Motion   Full";
            _soundLabel!.text = ModConfig.EffectSound ? "Sounds   On" : "Sounds   Off";
            _toggle!.text = enabled ? "On" : "Off";
            _check!.gameObject.SetActive(enabled);
            _detail!.text = available ? PlaytestActions.Describe() : "";
            _actions!.interactable = available;
            // IL2CPP wraps Navigation (it contains object references) differently from Mono.
            // Isolate optional controller links from opening/closing the native settings screen.
            if (typeof(Navigation).IsValueType)
            {
                try { LinkControls(available); }
                catch (Exception error) { ClinicUI.ReportFailure("Settings controller navigation", error); }
            }
            _actions.alpha = available ? 1f : .68f;
            _status!.text = result.Length > 0 || available ? result :
                enabled ? "Load a save as the host and play solo to use these tools." :
                "Effect settings are always available. Playtest tools require a solo save.";
        }
    }
}
