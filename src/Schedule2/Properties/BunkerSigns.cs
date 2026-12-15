using System;
using System.Collections.Generic;
using S1API.Entities;
using S1API.Input;
using S1API.Internal.Abstraction;
using S1API.Interaction;
using S1API.Saveables;
using Schedule2.UI;
using Schedule2.Core.Logistics;
using Schedule2.Logistics;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Schedule2.Properties
{
    public sealed class BunkerSignSaveData : Saveable
    {
        [SaveableField("SignText")]
        private Dictionary<string, string> _text = new();

        private static readonly SaveBinding<BunkerSignSaveData> Binding = new(data => data._text = new());
        internal static Dictionary<string, string>? Text => Binding.Current?._text;
        protected override void OnCreated() => Binding.Created(this);
        protected override void OnLoaded() => Binding.Loaded(this);

        internal static void Reset() => Binding.Leave();
    }

    internal sealed class BunkerSigns : IDisposable
    {
        private const string WindowId = "Schedule2.BunkerSigns";
        private const int MaxLength = 30;
        private static readonly Color Receiving = new Color32(68, 186, 177, 255);
        private static readonly Color Labs = new Color32(244, 185, 72, 255);
        private static readonly Color Utilities = new Color32(228, 105, 77, 255);
        private readonly List<Sign> _signs = new();
        private readonly List<Canvas> _faces = new();
        private Dictionary<string, string>? _displayed;
        private DispatchBoard.Bay[]? _displayedBays;
        internal bool Visible { get; private set; } = true;
        private GameObject? _window;
        private InputField? _input;
        private Sign? _editing;
        private Text? _preview;
        private Text? _counter;
        private string? _lastEntry;
        private bool _wasFocused;
        private bool _owned;
        private float _nextBays;
        private bool _nativeModal;
        private bool _previousTyping;
        private CursorLockMode _previousLock;
        private bool _previousCursor;
        private Vector3 _openedAt;

        internal void BuildRooms(BunkerSite site, Transform parent, Material plate, bool connectedToGarage, bool liftOnRight = false)
        {
            string[][] rooms =
            {
                new[] { "BULK STORES", "SUPPLIES", "VENT PLANT", "MAINTENANCE" },
                new[] { "LAB WEST", "LAB EAST", "WASHDOWN", "PACKING" },
                new[] { "DISPATCH", "RECEIVING", "BREAK ROOM", "LOCKERS" }
            };
            for (int level = 0; level < rooms.Length; level++)
            {
                int floor = 3 - level;
                float y = level * BunkerSite.FloorRise;
                for (int room = 0; room < rooms[level].Length; room++)
                {
                    int side = room % 2 == 0 ? -1 : 1;
                    bool nearStairs = room >= 2;
                    // Seat the 35 mm plate against the wall, above the painted dado.
                    Vector3 point = new(side * (nearStairs ? 5.838f : 1.988f), y + 1.68f, nearStairs ? 4.32f : -3.79f);
                    AddWorld($"b{floor}-room-{room + 1}", $"B{floor}  {rooms[level][room]}", point,
                        Quaternion.LookRotation(Vector3.right * side), new Vector2(1.90f, .44f));
                }
                if (!connectedToGarage)
                    AddWorld($"b{floor}-level", $"LEVEL B{floor}", new Vector3(0f, y + 1.75f, 11.343f),
                        Quaternion.identity, new Vector2(1.6f, .62f));
            }
            AddWorld("b1-stairs", "DOWN TO B2", new Vector3(-2.625f, 10.95f, 1.95f),
                Quaternion.identity, new Vector2(1.45f, .51f));
            AddWorld("b2-stairs", "DOWN TO B3", new Vector3(2.625f, liftOnRight ? 7.52f : 5.75f, 11.343f),
                Quaternion.identity, new Vector2(1.45f, .56f));
            HangReturn("b2-return", "UP TO B1", new Vector3(-2.625f, 6.85f, 9.71f), Quaternion.Euler(0f, 180f, 0f));
            HangReturn("b3-return", "UP TO B2", new Vector3(2.625f, 2.75f, 1.95f), Quaternion.identity);
            AddWorld("dispatch-board", "DISPATCH", new Vector3(-8.85f, 10.13f, 2.573f),
                Quaternion.identity, new Vector2(2.15f, .58f));

            void HangReturn(string id, string caption, Vector3 point, Quaternion direction)
            {
                AddWorld(id, caption, point, direction, new Vector2(1.45f, .51f));
                float bottom = point.y + .24f;
                float top = (Mathf.Floor(point.y / BunkerSite.FloorRise) + 1) * BunkerSite.FloorRise - .24f;
                foreach (float dx in new[] { -.435f, .435f })
                {
                    var post = new Vector3(point.x + dx, (bottom + top) * .5f, point.z);
                    BunkerGarage.Box(parent, "Sign hanger", parent.InverseTransformPoint(site.At(post)),
                        new Vector3(.055f, top - bottom, .055f), plate, solid: false);
                }
            }

            void AddWorld(string id, string caption, Vector3 point, Quaternion direction, Vector2 size)
            {
                var position = parent.InverseTransformPoint(site.At(point));
                var facing = Quaternion.Inverse(parent.rotation) * site.Facing * direction;
                Add(parent, id, caption, position, facing, size, plate);
                // From the first flight the B2 wall already identifies the landing.
                // Use the reverse of its hanging sign to show the turn to B3.
                if (id is not ("b1-stairs" or "b2-return" or "b3-return")) return;
                int floor = 3 - Mathf.FloorToInt(point.y / BunkerSite.FloorRise);
                bool turn = id == "b2-return";
                if (BunkerGarage.Lettering(parent, id + " landing", position, facing * Quaternion.Euler(0, 180, 0),
                        size, turn ? "B3" : $"LEVEL B{floor}") is not { } landing) return;
                RegisterFace(landing, turn ? "b2-stairs" : $"b{floor}-level", size);
                if (!turn) return;

                // Keep a full-size arrow on the same line even when the game's
                // chosen font has a narrow arrow glyph or lacks it altogether.
                ClinicUI.Stretch(landing.rectTransform, new Vector2(.08f, .025f), new Vector2(.54f, .975f));
                var shaft = ClinicUI.Panel("Direction", landing.rectTransform.parent, landing.color);
                ClinicUI.Stretch(shaft, new Vector2(.53f, .445f), new Vector2(.87f, .555f));
                foreach (float angle in new[] { -45f, 45f })
                {
                    var wing = ClinicUI.Panel("Arrowhead", shaft, landing.color);
                    wing.anchorMin = wing.anchorMax = wing.pivot = new Vector2(1, .5f);
                    wing.sizeDelta = new Vector2(89f, 28f);
                    wing.anchoredPosition = Vector2.zero;
                    wing.localRotation = Quaternion.Euler(0, 0, angle);
                }
            }
        }

        internal void Add(Transform parent, string id, string caption, Vector3 position, Quaternion facing,
            Vector2 size, Material plate)
        {
            var target = BunkerGarage.Child(parent, "Bunker sign " + id, position, facing);
            if (BunkerGarage.Sign(target, id, Vector3.zero, Quaternion.identity, size, caption, plate) is not { } label) return;
            RegisterFace(label, id, size);
            var hit = target.gameObject.AddComponent<BoxCollider>();
            hit.size = new Vector3(size.x, size.y, .07f);
            hit.center = Vector3.back * .025f;
            hit.isTrigger = true;

            var sign = new Sign(id, caption, target, label, size);
            _signs.Add(sign);
        }

        private void RegisterFace(Text label, string id, Vector2 size)
        {
            StyleFace(label, id, size);
            var face = label.rectTransform.parent.GetComponent<Canvas>();
            if (face != null && face.enabled) _faces.Add(face);
        }

        // Only lettering created for underground signs. Leave lift displays,
        // editor UI, physical plates, triggers and native interactions alone.
        internal void SetVisible(bool visible)
        {
            if (Visible == visible) return;
            foreach (var face in _faces)
                if (face != null) face.enabled = visible;
            Visible = visible;
        }

        // Match the enamel on the destination floor, even after the player renames a sign.
        private static Color Stripe(string id) => id switch
        {
            "b1-stairs" or "b3-return" => Labs,
            "b2-stairs" => Utilities,
            "b2-return" => Receiving,
            _ when id.StartsWith("b2-", StringComparison.Ordinal) => Labs,
            _ when id.StartsWith("b3-", StringComparison.Ordinal) => Utilities,
            _ => Receiving
        };

        private static void StyleFace(Text label, string id, Vector2 size)
        {
            var stripe = ClinicUI.Panel("Floor colour", label.rectTransform.parent, Stripe(id));
            ClinicUI.Stretch(stripe, new Vector2(.02f, .1f), new Vector2(.052f, .9f));
            label.fontStyle = FontStyle.Bold;
            label.fontSize = Mathf.RoundToInt(size.y * 254f);
            label.supportRichText = false;
            ClinicUI.Fit(label, 24);
            ClinicUI.Stretch(label.rectTransform, new Vector2(.073f, .025f), new Vector2(.973f, .975f));
        }

        internal void Refresh(bool owned, bool nearBays)
        {
            bool editable = owned && GameBridge.IsHost;
            if (_owned != editable)
            {
                _owned = editable;
                _displayedBays = Array.Empty<DispatchBoard.Bay>();
                foreach (var sign in _signs)
                {
                    sign.Prompt?.Dispose();
                    sign.Prompt = editable ? InteractionPrompt.CreateBuilder(sign.Target.gameObject)
                        .WithDisplayLocation(sign.PromptPoint).WithMessage("Edit sign").WithRange(2.7f).WithPriority(2)
                        .OnInteractionStarted(() => Open(sign)).Build() : null;
                }
            }
            var saved = BunkerSignSaveData.Text;
            if (!ReferenceEquals(_displayed, saved))
            {
                _displayed = saved;
                _displayedBays = Array.Empty<DispatchBoard.Bay>();
                foreach (var sign in _signs) sign.Label.text = Lettering(Caption(sign));
            }
            if (!owned || !nearBays || Time.unscaledTime < _nextBays) return;
            _nextBays = Time.unscaledTime + .65f;
            try
            {
                var bays = DispatchFeed.View(baysOnly: true)?.Bays;
                if (ReferenceEquals(_displayedBays, bays)) return;
                foreach (var sign in _signs)
                {
                    if (sign.Bay == 0) continue;
                    DispatchBoard.Bay? bay = null;
                    if (bays != null)
                        foreach (var entry in bays)
                            if (entry.Number == sign.Bay) { bay = entry; break; }
                    sign.ShowBay(bay, editable);
                }
                _displayedBays = bays;
            }
            catch (Exception error) { ClinicUI.ReportFailure("Updating the motor pool signs", error); }
        }

        internal static string BayCaption(int number) =>
            BunkerSignSaveData.Text?.TryGetValue($"garage-bay-{number:00}", out var name) == true
                ? DispatchBoard.Clean(name, MaxLength) : "";

        internal static string BayName(int number)
        {
            string label = BayCaption(number);
            string bay = GarageLayout.BayLabel(number);
            return label.Length == 0 ? bay : $"{bay} · {label}";
        }

        private static string Caption(Sign sign) => BunkerSignSaveData.Text?.TryGetValue(sign.Id, out var label) == true
            ? label : sign.Default;

        // Best-fit text can leave just one letter on a second line for a long,
        // uninterrupted name. Balance it on the plate, keeping the saved name intact.
        private static string Lettering(string caption)
        {
            if (caption.Length <= 20 || caption.Contains(" ")) return caption;
            int[] glyphs = System.Globalization.StringInfo.ParseCombiningCharacters(caption);
            return glyphs.Length <= 20 ? caption : caption.Insert(glyphs[(glyphs.Length + 1) / 2], "\n");
        }

        private void Open(Sign sign)
        {
            if (!_owned || !GameBridge.IsHost || Player.Local is not { } player || BunkerSignSaveData.Text == null ||
                _window != null || Controls.IsTyping || Cursor.lockState != CursorLockMode.Locked) return;
            _openedAt = player.Position;
            _previousLock = Cursor.lockState;
            _previousCursor = Cursor.visible;
            _previousTyping = Controls.IsTyping;
            _window = new GameObject(WindowId);
            try
            {
                var canvas = _window.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 1801;
                var scaler = _window.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1280, 720);
                scaler.matchWidthOrHeight = .5f;
                _window.AddComponent<GraphicRaycaster>();
                var shade = ClinicUI.Panel("Backdrop", _window.transform, new Color(0, 0, 0, .32f), blocksRaycasts: true);
                ClinicUI.Stretch(shade, Vector2.zero, Vector2.one);
                var panel = ClinicUI.Panel("Sign editor", shade, ClinicUI.Background, blocksRaycasts: true);
                panel.anchorMin = panel.anchorMax = new Vector2(.5f, .5f);
                panel.sizeDelta = new Vector2(472f, 294f);
                ClinicUI.Round(panel.GetComponent<Image>());
                var heading = ClinicUI.Label("Title", panel, "Edit sign", 23, ClinicUI.Ink, TextAnchor.MiddleLeft);
                heading.fontStyle = FontStyle.Bold;
                ClinicUI.Stretch(heading.rectTransform, new Vector2(.055f, .81f), new Vector2(.67f, .98f));
                _counter = ClinicUI.Label("Length", panel, "", 16, ClinicUI.Accent, TextAnchor.MiddleRight);
                ClinicUI.Stretch(_counter.rectTransform, new Vector2(.67f, .81f), new Vector2(.945f, .98f));

                // Preview uses the world sign's aspect ratio, text sizing and stripe.
                var preview = ClinicUI.Panel("Sign preview", panel, new Color(.19f, .25f, .27f));
                preview.anchorMin = preview.anchorMax = new Vector2(.5f, .66f);
                preview.sizeDelta = sign.Size / .002f;
                preview.localScale = Vector3.one * Mathf.Min(420f / preview.sizeDelta.x, 78f / preview.sizeDelta.y);
                _preview = ClinicUI.Label("Lettering", preview, "", 32, sign.Label.color, TextAnchor.MiddleCenter);
                StyleFace(_preview, sign.Id, sign.Size);

                var entry = ClinicUI.Panel("Sign text", panel, ClinicUI.Sheet, blocksRaycasts: true);
                ClinicUI.Stretch(entry, new Vector2(.055f, .315f), new Vector2(.945f, .475f));
                ClinicUI.Round(entry.GetComponent<Image>());
                var input = entry.gameObject.AddComponent<InputField>();
                input.targetGraphic = entry.GetComponent<Image>();
                input.textComponent = ClinicUI.Label("Text", entry, "", 20, ClinicUI.Print, TextAnchor.MiddleLeft);
                input.textComponent.supportRichText = false;
                input.textComponent.horizontalOverflow = HorizontalWrapMode.Overflow;
                ClinicUI.Stretch(input.textComponent.rectTransform, new Vector2(.025f, 0), new Vector2(.975f, 1));
                var hint = ClinicUI.Label("Default sign", entry, "Use default lettering", 18,
                    ClinicUI.SecondaryPrint, TextAnchor.MiddleLeft);
                hint.fontStyle = FontStyle.Italic;
                ClinicUI.Stretch(hint.rectTransform, new Vector2(.025f, 0), new Vector2(.975f, 1));
                input.placeholder = hint;
                input.lineType = InputField.LineType.SingleLine;
                input.characterLimit = MaxLength;
                input.text = Caption(sign);
                _input = input;
                _editing = sign;
                RefreshPreview(sign, input.text);

                Button("Reset", .055f, .30f, () =>
                {
                    input.text = sign.Default;
                    input.ActivateInputField();
                });
                Button("Cancel", .424f, .675f, Close);
                Button("Save", .694f, .945f, () => Save(sign, input.text), primary: true);
                _nativeModal = GameBridge.SetModalUI(WindowId, true);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                Controls.IsTyping = true;
                input.ActivateInputField();

                void Button(string title, float left, float right, Action click, bool primary = false)
                {
                    var button = ClinicUI.Button(title, panel, title, 17, click, out var label,
                        primary ? ClinicUI.Accent : new Color(.23f, .26f, .25f), primary ? ClinicUI.Background : ClinicUI.Ink);
                    label.fontStyle = FontStyle.Bold;
                    ClinicUI.Round(button.GetComponent<Image>());
                    ClinicUI.Stretch(button.GetComponent<RectTransform>(), new Vector2(left, .07f), new Vector2(right, .225f));
                }
            }
            catch (Exception error)
            {
                Close();
                ClinicUI.ReportFailure("Editing bunker signage", error);
            }
        }

        private void RefreshPreview(Sign sign, string value)
        {
            if (_lastEntry == value || _preview == null || _counter == null) return;
            _lastEntry = value;
            _preview.text = Lettering(string.IsNullOrWhiteSpace(value) ? sign.Default : value.Trim());
            _counter.text = $"{value.Length} / {MaxLength}";
            _counter.color = value.Length == MaxLength ? Labs : ClinicUI.Accent;
        }

        private void Save(Sign sign, string value)
        {
            if (_owned && GameBridge.IsHost && BunkerSignSaveData.Text is { } saved)
            {
                string text = value.Trim();
                if (text.Length > MaxLength) text = text.Substring(0, MaxLength);
                if (text.Length == 0 || text == sign.Default) saved.Remove(sign.Id);
                else saved[sign.Id] = text;
                sign.Label.text = Lettering(Caption(sign));
            }
            Close();
        }

        internal void TickEditor()
        {
            if (_window == null) return;
            if (!_owned || _input == null || _editing == null || _input.wasCanceled ||
                Player.Local is not { IsDead: false, IsUnconscious: false } player ||
                (player.Position - _openedAt).sqrMagnitude > 4f || Controls.GetButtonDown(ButtonCode.Escape))
            {
                Close();
                return;
            }
            RefreshPreview(_editing, _input.text);
            // A single-line field may already have lost focus in the submit frame.
            if (_wasFocused && Controls.GetButtonDown(ButtonCode.Submit)) Save(_editing, _input.text);
            else _wasFocused = _input.isFocused;
        }

        private void Close()
        {
            if (_window == null) return;
            _input?.DeactivateInputField();
            _window.SetActive(false);
            Object.Destroy(_window);
            _window = null;
            _input = null;
            _editing = null;
            _preview = null;
            _counter = null;
            _lastEntry = null;
            _wasFocused = false;
            Controls.IsTyping = _previousTyping;
            if (_nativeModal) GameBridge.SetModalUI(WindowId, false);
            _nativeModal = false;
            Cursor.lockState = _previousLock;
            Cursor.visible = _previousCursor;
        }

        public void Dispose()
        {
            Close();
            foreach (var sign in _signs) sign.Prompt?.Dispose();
            _signs.Clear();
            _faces.Clear();
            _displayedBays = null;
        }

        private sealed class Sign
        {
            internal Sign(string id, string caption, Transform target, Text label, Vector2 size)
            {
                Id = id;
                Default = caption;
                Target = target;
                Bay = DispatchBoard.Number(id);
                PromptPoint = BunkerGarage.Child(target, "Edit prompt", new Vector3(0, size.y * (Bay == 0 ? .5f : 1f) + .16f, -.04f));
                Label = label;
                Size = size;
                if (Bay == 0) return;
                var strip = ClinicUI.Panel("Bay status", label.rectTransform.parent, new Color32(20, 35, 37, 255));
                ClinicUI.Stretch(strip, new Vector2(.10f, 1.045f), new Vector2(.90f, 1.49f));
                _status = ClinicUI.Label("Status", strip, "", 84, Receiving, TextAnchor.MiddleCenter);
                _status.supportRichText = false;
                _status.fontStyle = FontStyle.Bold;
                ClinicUI.Fit(_status, 42);
                ClinicUI.Stretch(_status.rectTransform, new Vector2(.03f, .02f), new Vector2(.97f, .98f));
                strip.gameObject.SetActive(false);
            }

            internal readonly int Bay;
            private readonly Text? _status;
            private BayState? _shownState;

            internal void ShowBay(DispatchBoard.Bay? bay, bool editable)
            {
                if (_status == null) return;
                if (!editable && bay != null) Label.text = Lettering(bay.Name.Length == 0 ? Default : bay.Name);
                if (_shownState == bay?.State) return;
                _shownState = bay?.State;
                var strip = _status.transform.parent.gameObject;
                if (strip.activeSelf != (bay != null)) strip.SetActive(bay != null);
                if (bay == null) return;
                _status.text = $"B{GarageLayout.FloorForBay(Bay)} · {Bay:00}  /  {bay.Caption().ToUpperInvariant()}";
                _status.color = bay.State switch
                {
                    BayState.Free => Receiving,
                    BayState.Parked => new Color32(191, 210, 218, 255),
                    BayState.Blocked => Utilities,
                    BayState.Inbound => new Color32(126, 194, 255, 255),
                    _ => Labs
                };
            }

            internal string Id { get; }
            internal string Default { get; }
            internal Transform Target { get; }
            internal Transform PromptPoint { get; }
            internal Text Label { get; }
            internal Vector2 Size { get; }
            internal InteractionPrompt? Prompt { get; set; }
        }
    }
}
