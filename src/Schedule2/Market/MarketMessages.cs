using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Schedule2.Clinic;
using HarmonyLib;
using S1API.Input;
using S1API.Logging;
using Schedule2.Core.Market;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Market
{
    internal static class MarketMessages
    {
        private static readonly Log Logger = new Log("Schedule2.MarketMessages");
        private static readonly Color Surface = new Color32(247, 247, 247, 255);
        private static readonly Color Header = new Color32(229, 234, 228, 255);
        private static readonly Color Row = new Color32(227, 231, 226, 255);
        private static readonly Color Green = new Color32(49, 111, 51, 255);
        private static readonly Color Muted = new Color32(73, 86, 78, 255);
        private static readonly Color Ink = new Color32(32, 44, 38, 255);
        private static readonly Color White = new Color32(243, 247, 244, 255);

        private static RectTransform? _screen;
        private static RectTransform? _entry;
        private static RectTransform? _group;
        private static RectTransform? _rows;
        private static InputField? _name;
        private static Text? _entryText;
        private static Text? _title;
        private static Text? _reputation;
        private static Text? _postLabel;
        private static Text? _priceLabel;
        private static float _noticeUntil;
        private static GroupFeed? _rendered;
        private static int _renderedWidth;
        private static Text? _initial;
        private static Text? _preview;
        private static Sprite? _circle;
        private static ScrollRect? _scroll;
        private static float _height;
        private static float _postOffset;
        private static bool _ownsTyping;
        private static Component? _phone;
        private static bool _tracksPhone, _triedAttach;
        private static bool _pendingRefresh, _checkOnShow;
        internal static bool PhoneClosed { get; private set; }
        internal static bool ViewingMessages => !PhoneClosed && _screen != null && _screen.gameObject.activeInHierarchy &&
            RegionInfluence.ActiveApp() is { } app && app != null && _screen.IsChildOf(app.transform);

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            try
            {
                Type? messages = GameBridge.GetGameType("ScheduleOne.UI.Phone.Messages.MessagesApp");
                var setOpen = messages == null ? null : AccessTools.Method(messages, "SetOpen", new[] { typeof(bool) });
                if (setOpen != null)
                    harmony.Patch(setOpen, postfix: new HarmonyMethod(typeof(MarketMessages), nameof(OnSetOpen)));

                var conversation = messages == null ? null : AccessTools.Method(messages, "SetCurrentConversation");
                if (conversation != null)
                    harmony.Patch(conversation, prefix: new HarmonyMethod(typeof(MarketMessages), nameof(CloseGroup)));

                var onExit = messages == null ? null : AccessTools.Method(messages, "OnExit");
                if (onExit != null && onExit.GetParameters().Length == 1)
                    harmony.Patch(onExit, prefix: new HarmonyMethod(typeof(MarketMessages), nameof(OnExit)));
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Attaching the customer group to Messages", exception);
            }
            try
            {
                Type? connections = GameBridge.GetGameType(RegionInfluence.Contacts);
                var openConnections = connections == null ? null : AccessTools.Method(connections, "SetOpen", new[] { typeof(bool) });
                if (openConnections != null)
                    harmony.Patch(openConnections, postfix: new HarmonyMethod(typeof(MarketMessages), nameof(OnConnectionsOpen)));
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Attaching regional details to Contacts", exception);
            }

            try
            {
                var phone = GameBridge.GetGameType("ScheduleOne.UI.Phone.Phone");
                if (phone != null && AccessTools.Method(phone, "SetIsOpen", new[] { typeof(bool) }) is { } setPhoneOpen)
                {
                    harmony.Patch(setPhoneOpen, prefix: new HarmonyMethod(typeof(MarketMessages), nameof(OnSetPhoneOpen)));
                    _tracksPhone = true;
                }
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Protecting the group name from phone shortcuts", exception);
            }
        }

        private static bool NameHasFocus => _name != null && _name.isActiveAndEnabled && _name.isFocused && ViewingMessages;

        internal static void UpdateNameInput()
        {
            if (NameHasFocus)
            {
                if (!Controls.IsTyping)
                {
                    Controls.IsTyping = true;
                    _ownsTyping = true;
                }
            }
            else if (_ownsTyping)
            {
                Controls.IsTyping = false;
                _ownsTyping = false;
            }
        }

        private static bool OnSetPhoneOpen(bool __0)
        {
            if (!__0 && NameHasFocus) return false;
            SetPhoneClosed(!__0);
            return true;
        }

        private static void SetPhoneClosed(bool closed)
        {
            if (PhoneClosed == closed) return;
            PhoneClosed = closed;
            if (!closed)
            {
                // A phone can resume Messages without reopening the app.
                _checkOnShow = _pendingRefresh;
                return;
            }
            RegionInfluence.Hide();
            CloseGroup();
            CustomerPhoneApp.Reset();
            MixingJournalApp.Hide();
        }

        private static void OnSetOpen(object __instance, bool __0)
        {
            try
            {
                if (!__0)
                {
                    CloseGroup();
                    return;
                }
                if (GameBridge.GetMember(__instance, "mainMessagesUIScreen") == null) return;
                RegionInfluence.Hide();
                GroupSync.Request(opening: true);
                Attach(__instance, opening: true);
                KeepGroupPinned();
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Opening the customer group", exception);
            }
        }

        internal static void KeepGroupPinned()
        {
            if (PhoneClosed) return;
            if (_checkOnShow)
            {
                _checkOnShow = false;
                if (_pendingRefresh) Refresh();
            }
            if (_entry != null && _entry.gameObject.activeInHierarchy && _entry.GetSiblingIndex() != 0)
                _entry.SetAsFirstSibling();
            if (_noticeUntil > 0 && Time.unscaledTime >= _noticeUntil)
            {
                _noticeUntil = 0;
                Refresh();
            }
        }

        internal static void CheckApp()
        {
            // The market already checks once a second. Bootstrap the state here
            // and recover if a game build bypasses the SetIsOpen hook.
            try
            {
                if (_tracksPhone && _phone == null)
                    _phone = GameBridge.NativeSingleton("ScheduleOne.UI.Phone.Phone") as Component;
                if (_phone != null && GameBridge.GetMember(_phone, "IsOpen") is bool open)
                    SetPhoneClosed(!open);
            }
            catch (Exception exception)
            {
                PhoneClosed = false;
                ClinicUI.ReportFailure("Reading phone visibility", exception);
            }
            // Build the row once during load if possible, so first opening
            // Messages doesn't pay for a hierarchy walk and icon creation.
            if (PhoneClosed && _triedAttach) return;
            _triedAttach = true;
            try
            {
                if (_entry != null)
                {
                    if (_pendingRefresh) Refresh();
                    return;
                }
                if (GameBridge.NativeSingleton("ScheduleOne.UI.Phone.Messages.MessagesApp") is { } app)
                    Attach(app);
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Locating the Messages screen", exception);
            }
        }

        private static void Attach(object app, bool opening = false)
        {
            if (GameBridge.GetMember(app, "mainMessagesUIScreen") is not Component screen ||
                screen.GetComponent<RectTransform>() is not { } rect || rect == null) return;
            if (rect != _screen || _entry == null)
            {
                ResetMessages();
                // Own only a visual list item. Registering an NPC conversation here would
                // give the group a private inbox, contact and independent native save data.
                var list = GameBridge.ComponentsInHierarchy<ScrollRect>(rect)
                    .Where(view => view.vertical && view.content != null)
                    .OrderByDescending(view => ListScore(view.content)).FirstOrDefault();
                if (list == null) return; // The native app can finish building after SetOpen.
                _screen = rect;
                BuildListRow(list.content);
            }
            // The native SetOpen callback may precede activation of the screen.
            Refresh(opening);
        }

        private static int ListScore(RectTransform content)
        {
            string path = $"{content.parent?.parent?.name} {content.parent?.name} {content.name}";
            int score = path.IndexOf("conversation", StringComparison.OrdinalIgnoreCase) >= 0 ? 100 : 0;
            if (content.GetComponent<VerticalLayoutGroup>() != null) score += 20;
            return score + Math.Min(content.childCount, 15);
        }

        private static void BuildListRow(RectTransform content)
        {
            var sample = content.childCount > 0 ? content.GetChild(0).GetComponent<RectTransform>() : null;
            float height = sample != null && sample.rect.height > 0 ? sample.rect.height :
                content.rect.width > 0 ? content.rect.width * .23f : 104f;
            var row = ClinicUI.Button("Schedule2 group conversation", content, "", 24, OpenGroup,
                out _entryText, new Color32(247, 247, 247, 255), new Color32(27, 27, 27, 255));
            _entry = row.GetComponent<RectTransform>();
            ClinicUI.Stretch(_entry, new Vector2(0, 1), Vector2.one);
            _entry.pivot = new Vector2(.5f, 1);
            // Some phone layouts retain each child's own width when they set the anchors.
            float width = sample != null && sample.rect.width > 0 ? sample.rect.width : content.rect.width;
            if (content.GetComponent<VerticalLayoutGroup>() != null && width > 0)
                _entry.anchorMax = _entry.anchorMin;
            else width = 0;
            _entry.sizeDelta = new Vector2(width, height);
            var layout = _entry.gameObject.AddComponent<LayoutElement>();
            layout.preferredWidth = width;
            layout.minHeight = layout.preferredHeight = height;
            _entry.SetAsFirstSibling();

            var avatar = Box(_entry, new Color32(83, 112, 137, 255), .086f, .165f, .246f, .835f);
            if (_circle == null) _circle = Circle();
            var icon = avatar.GetComponent<Image>();
            icon.sprite = _circle;
            icon.preserveAspect = true;
            _initial = Label(avatar, "+", Mathf.RoundToInt(height * .32f), 0, 0, 1, 1, Color.white);
            _initial.alignment = TextAnchor.MiddleCenter;
            _initial.fontStyle = FontStyle.Bold;
            _entryText.alignment = TextAnchor.MiddleLeft;
            _entryText.supportRichText = false;
            _entryText.fontSize = Mathf.RoundToInt(height * .235f);
            _entryText.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(_entryText, Math.Min(13, _entryText.fontSize));
            ClinicUI.Stretch(_entryText.rectTransform, new Vector2(.285f, .525f), new Vector2(.965f, .965f));
            _preview = Label(_entry, "", Mathf.RoundToInt(height * .19f), .285f, .045f, .965f, .525f,
                new Color32(99, 101, 105, 255));
            _preview.alignment = TextAnchor.UpperLeft;
            Box(_entry, new Color32(209, 211, 213, 255), .07f, 0, 1, .012f);
            Logger.Msg($"Added group conversation to {content.parent?.name}/{content.name}, row height {height:0}.");
        }

        private static Sprite Circle()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - 31.5f, dy = y - 31.5f;
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(32 - Mathf.Sqrt(dx * dx + dy * dy))));
            }
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f);
        }

        private static string Preview(GroupFeed group)
        {
            var review = group.Reviews.FirstOrDefault();
            if (review != null && (!group.Posted || review.Minute >= group.PostCreatedMinute))
            {
                string text = $"{review.Sender}: {review.Text}";
                return text.Length > 58 ? text.Substring(0, 57) + "…" : text;
            }
            if (!group.Posted) return "The stock list goes out at 8 a.m.";
            string sender = GameBridge.IsHost ? "You" : "Host";
            var item = group.Listings.FirstOrDefault(stock => stock.Available > 0);
            if (item == null) return group.Listings.Length > 0 ? $"{sender}: Today's list is out of stock." : $"{sender}: Stock list is empty.";
            string price = group.ShowPrices ? $" · ${item.Price:0} each" : "";
            return $"{sender}: {item.Name}{price}";
        }

        private static bool OnExit(object __0)
        {
            if (_group == null || !_group.gameObject.activeInHierarchy || !ViewingMessages) return true;
            var used = AccessTools.Property(__0.GetType(), "Used");
            if (used?.CanWrite == true) used.SetValue(__0, true);
            else if (AccessTools.Property(__0.GetType(), "used") is { CanWrite: true } nativeUsed)
                nativeUsed.SetValue(__0, true);
            else AccessTools.Field(__0.GetType(), "used")?.SetValue(__0, true);
            if (!NameHasFocus && !_ownsTyping) CloseGroup();
            return false;
        }

        private static void OnConnectionsOpen(object __instance, bool __0)
        {
            if (!__0) { RegionInfluence.Hide(); return; }
            try
            {
                RegionInfluence.Opened(__instance);
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Opening regional details in Contacts", exception);
            }
        }

        internal static void Reset()
        {
            ResetMessages();
            RegionInfluence.Reset();
            _phone = null;
            _triedAttach = false;
            PhoneClosed = false;
        }

        private static void ResetMessages()
        {
            CloseGroup();
            if (_entry != null) UnityEngine.Object.Destroy(_entry.gameObject);
            if (_group != null) UnityEngine.Object.Destroy(_group.gameObject);
            _entry = null;
            _entryText = null;
            _group = null;
            _screen = null;
            _initial = null;
            _preview = null;
            _pendingRefresh = _checkOnShow = false;
        }

        private static void CloseGroup()
        {
            if (_group != null) _group.gameObject.SetActive(false);
            _rendered = null;
            _noticeUntil = 0;
            _postLabel = null;
            _priceLabel = null;
            _reputation = null;
            _title = null;
            _rows = null;
            _scroll = null;
            _name = null;
            UpdateNameInput();
        }

        private static void OpenGroup()
        {
            if (_screen == null || GroupSync.View is not { } group || !group.Joined && !CustomerMarket.CanJoin) return;
            GroupSync.Request(opening: true);
            CloseGroup();
            if (_group != null) UnityEngine.Object.Destroy(_group.gameObject);
            _group = Box(_screen, Surface, 0, 0, 1, 1, true);
            _group.SetAsLastSibling();
            var header = Box(_group, Header, 0, group.Joined ? .854f : .89f, 1, 1);
            float buttonBottom = group.Joined ? .40f : .18f;
            float buttonTop = group.Joined ? .9f : .82f;
            Button(header, "Back", CloseGroup, .026f, buttonBottom, .21f, buttonTop, out _, Green, Surface);
            _title = Label(header, group.Joined ? group.GroupName : "New group", 25, .22f,
                group.Joined ? .335f : .06f, .78f, .965f, Ink);
            _title.fontStyle = FontStyle.Bold;
            _title.alignment = TextAnchor.MiddleCenter;

            if (!group.Joined)
            {
                BuildSetup();
                return;
            }

            Button(header, "Stock", () => ScrollTo(_postOffset), .79f, buttonBottom, .974f, buttonTop, out _, Green, Surface);
            _reputation = Label(header, "", 18, .04f, .03f, .96f, .33f, Muted);
            _reputation.alignment = TextAnchor.MiddleCenter;
            bool canPost = GameBridge.IsHost;
            var viewport = Box(_group, Surface, .035f, canPost ? .098f : .014f, .965f, .854f, true);
            viewport.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            _scroll = scroll;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 34;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.viewport = viewport;
            _rows = Box(viewport, Surface, 0, 1, 1, 1);
            _rows.pivot = new Vector2(.5f, 1);
            scroll.content = _rows;

            if (!canPost)
            {
                Refresh();
                return;
            }

            // Keep the controls within reach even if today's list is taller than the phone.
            var actions = Box(_group, Header, 0, 0, 1, .098f);
            Button(actions, "Update post", UpdatePost, .035f, .15f, .488f, .85f, out _postLabel);
            Button(actions, "Show prices", () =>
            {
                CustomerMarket.TogglePrices();
                ScrollTo(_postOffset);
            }, .512f, .15f, .965f, .85f, out _priceLabel, Green, Surface);
            Refresh();
        }

        private static void UpdatePost()
        {
            CustomerMarket.EditPost();
            ScrollTo(_postOffset);
            if (_reputation == null || CustomerMarket.Group is not { } group) return;
            _noticeUntil = Time.unscaledTime + 2.5f;
            _reputation.text = group.PostDay != ClinicModule.Now / 1440 ? "Couldn't update today's post." :
                group.Listings.Count == 0 ? "Select items for sale in Products." : "Stock list updated.";
        }

        private static void BuildSetup()
        {
            if (_group == null) return;
            if (!CustomerMarket.CanJoin)
            {
                Label(_group, "Customer groups are unavailable right now.", 22, .07f, .52f, .93f, .77f, Muted);
                return;
            }
            Label(_group, "Group name", 22, .07f, .74f, .93f, .815f, Ink).fontStyle = FontStyle.Bold;
            var input = Box(_group, Row, .07f, .635f, .93f, .73f, true);
            ClinicUI.Round(input.GetComponent<Image>());
            _name = input.gameObject.AddComponent<InputField>();
            _name.targetGraphic = input.GetComponent<Image>();
            _name.textComponent = Label(input, "", 23, .05f, .06f, .96f, .94f, Ink);
            _name.textComponent.resizeTextForBestFit = false;
            _name.textComponent.horizontalOverflow = HorizontalWrapMode.Overflow;
            _name.lineType = InputField.LineType.SingleLine;
            _name.characterLimit = 28;
            string defaultName = CustomerMarket.Group?.GroupName ?? "Hyland Exchange";
            _name.placeholder = Label(input, defaultName, 23, .05f, .06f, .96f, .94f, Muted);
            _name.text = defaultName;
            Label(_group, "Unlocked customers join automatically. Your group posts items listed in Products at 8 a.m. each day.",
                22, .07f, .365f, .93f, .61f, Muted);
            var error = Label(_group, "", 18, .07f, .115f, .93f, .20f, ClinicUI.Red);
            Button(_group, "Start group", () =>
            {
                if (CustomerMarket.Join(_name?.text ?? "")) OpenGroup();
                else error.text = "Couldn't start the group. Try again.";
            }, .07f, .21f, .93f, .31f, out _);
        }

        internal static void Refresh() => Refresh(false);

        private static void Refresh(bool opening)
        {
            try
            {
                // Capturing host stock scans reservations for every listing.
                // Defer only the UI snapshot. Guests still receive sync replies.
                if (_entry == null && _group == null) return;
                // During an app transition ActiveApp can lag behind the list.
                // The entry itself may still be hidden until the first invite.
                _pendingRefresh = !opening && (PhoneClosed ||
                    !ViewingMessages && (_group == null || !_group.gameObject.activeInHierarchy) &&
                    (_screen == null || !_screen.gameObject.activeInHierarchy || _entry == null ||
                     _entry.parent == null || !_entry.parent.gameObject.activeInHierarchy));
                if (_pendingRefresh) return;
                var state = GroupSync.View;
                bool visible = state is { Joined: true } || CustomerMarket.CanJoin;
                if (!visible && _group != null && _group.gameObject.activeSelf) CloseGroup();
                if (_entry != null && _entry.gameObject.activeSelf != visible) _entry.gameObject.SetActive(visible);
                if (_entryText != null)
                    _entryText.text = state is { Joined: true } ? state.GroupName : "New group";
                if (_initial != null)
                    _initial.text = state is { Joined: true } && state.GroupName.Length > 0
                        ? StringInfo.GetNextTextElement(state.GroupName).ToUpperInvariant() : "+";
                if (_preview != null)
                {
                    string preview = state is { Joined: true } ? Preview(state) : "Share a daily stock list with customers.";
                    _preview.text = preview;
                }
                if (_group == null || !_group.gameObject.activeSelf || _rows == null ||
                    state is not { Joined: true } group) return;

                if (_title != null) _title.text = group.GroupName;
                if (_reputation != null && _noticeUntil == 0)
                {
                    _reputation.text = $"{ReputationText(group.Reputation)}   ·   {MemberText(group.MemberCount)}";
                }

                RenderConversation(group);
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Refreshing the customer group", exception);
            }
        }

        internal static string MemberText(MarketState group) => MemberText(group.ActiveMemberCount());
        private static string MemberText(int count) => count == 1 ? "1 member" : $"{count} members";

        internal static string ReputationText(MarketState group) => ReputationText(group.Reputation);

        internal static string ReputationText(int reputation)
        {
            string level = reputation switch
            {
                >= 75 => "Trusted",
                >= 45 => "Steady",
                >= 25 => "Shaky",
                _ => "Bad"
            };
            return $"Street rep {reputation} · {level}";
        }

        // Both host captures and completed guest replies are detached snapshots.
        // Compare displayed fields before formatting a new list or allocating rows.
        private static bool SameConversation(GroupFeed previous, GroupFeed current)
        {
            if (ReferenceEquals(previous, current)) return true;
            if (previous.Day != current.Day || previous.Posted != current.Posted ||
                previous.PostCreatedMinute != current.PostCreatedMinute || previous.ShowPrices != current.ShowPrices ||
                previous.Listings.Length != current.Listings.Length || previous.Reviews.Length != current.Reviews.Length)
                return false;
            for (int i = 0; i < current.Listings.Length; i++)
            {
                var a = previous.Listings[i];
                var b = current.Listings[i];
                if (a.Name != b.Name || a.Available != b.Available || current.ShowPrices && a.Price != b.Price)
                    return false;
            }
            for (int i = 0; i < current.Reviews.Length; i++)
            {
                var a = previous.Reviews[i];
                var b = current.Reviews[i];
                if (a.Minute != b.Minute || a.Sender != b.Sender || a.Text != b.Text) return false;
            }
            return true;
        }

        private static void RenderConversation(GroupFeed group)
        {
            if (_rows == null || _scroll == null) return;
            int width = Mathf.RoundToInt(_rows.rect.width);
            if (_rendered != null && width == _renderedWidth && SameConversation(_rendered, group)) return;
            int day = group.Day;
            bool posted = group.Posted;
            var listings = posted ? group.Listings.Select(item =>
            {
                int available = item.Available;
                string quantity = available > 0 ? $"×{available:N0}" : "Out of stock";
                return (item.Name, Detail: group.ShowPrices ? $"{quantity}\n${item.Price:0} each" : quantity);
            }).ToArray() : Array.Empty<(string Name, string Detail)>();
            string post = GameBridge.IsHost
                ? posted ? "List items for sale in Products, then tap Update post." :
                    "Your daily list goes out at 8 a.m. Tap Post now to share it early."
                : posted ? "The host hasn't listed any products." : "The daily list goes out at 8 a.m.";
            var reviews = group.Reviews;

            if (_postLabel != null && _priceLabel != null)
            {
                _postLabel.text = posted ? "Update post" : "Post now";
                _priceLabel.text = group.ShowPrices ? "Hide prices" : "Show prices";
                _priceLabel.transform.parent.gameObject.SetActive(posted);
                ClinicUI.Stretch(_postLabel.transform.parent.GetComponent<RectTransform>(), new Vector2(.035f, .15f),
                    new Vector2(posted ? .488f : .965f, .85f));
            }

            float top = _rows.anchoredPosition.y;
            bool follow = _rendered == null || top >= _height - _scroll.viewport.rect.height - 20;
            _scroll.StopMovement();
            for (int i = _rows.childCount - 1; i >= 0; i--)
            {
                var child = _rows.GetChild(i);
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
            _height = 8;
            var feed = new List<(int Minute, Action Draw)>();
            int postMinute = posted
                ? group.PostCreatedMinute >= 0 ? group.PostCreatedMinute : day * 1440 + MarketState.PostMinute
                : day * 1440;
            feed.Add((postMinute, () =>
            {
                _postOffset = _height;
                Bubble(posted ? GameBridge.IsHost ? "You  ·  Today's stock" : "Host  ·  Today's stock" : "Morning post", post,
                    posted ? Stamp(postMinute, day) : "", posted, listings);
            }));

            foreach (var review in reviews.AsEnumerable().Reverse())
                feed.Add((review.Minute, () => Bubble(review.Sender, review.Text, Stamp(review.Minute, day))));
            foreach (var entry in feed.OrderBy(item => item.Minute)) entry.Draw();

            _rows.sizeDelta = new Vector2(0, _height);
            bool stockIsLatest = _rendered == null && reviews.All(review => review.Minute < postMinute);
            ScrollTo(stockIsLatest ? _postOffset : follow ? _height : top);
            _rendered = group;
            _renderedWidth = width;
        }

        private static string Stamp(int minute, int day)
        {
            if (minute < 0) return "Earlier";
            int clock = (minute + 7 * 60) % 1440;
            string prefix = minute / 1440 == day ? "" : $"Day {minute / 1440 + 1}  ·  ";
            return $"{prefix}{clock / 60:00}:{clock % 60:00}";
        }

        private static void ScrollTo(float offset)
        {
            if (_rows == null || _scroll == null) return;
            _scroll.StopMovement();
            float last = Mathf.Max(0, _height - _scroll.viewport.rect.height);
            _rows.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, last));
        }

        private static void Bubble(string sender, string text, string time, bool mine = false,
            (string Name, string Detail)[]? listings = null)
        {
            var row = Box(_rows!, mine ? Green : Row, mine ? .075f : 0, 1, mine ? 1 : .91f, 1);
            ClinicUI.Round(row.GetComponent<Image>());
            row.pivot = new Vector2(.5f, 1);
            row.anchoredPosition = new Vector2(0, -_height);
            float edge = time.Length > 5 ? Mathf.Clamp(.95f - 116f / Mathf.Max(1, row.rect.width), .47f, .65f) : .75f;
            var title = Label(row, sender, 19, .04f, 1, edge, 1, mine ? White : Green);
            title.fontStyle = FontStyle.Bold;
            // A prior-day timestamp can leave a narrow sender column on small phones.
            float headerHeight = title.rectTransform.rect.width < 150f ? 34f : 28f;
            Position(title.rectTransform, 7, headerHeight);
            var stamp = Label(row, time, 16, edge + .01f, 1, .96f, 1, mine ? White : Muted);
            stamp.alignment = TextAnchor.MiddleRight;
            Position(stamp.rectTransform, 7, headerHeight);

            float top = 9 + headerHeight;
            if (listings is { Length: > 0 })
            {
                foreach (var item in listings)
                {
                    var rule = Box(row, new Color(1, 1, 1, .23f), .04f, 1, .96f, 1);
                    Position(rule, top, 1);
                    var name = Label(row, item.Name, 20, .04f, 1, .61f, 1, White);
                    var detail = Label(row, item.Detail, 17, .62f, 1, .96f, 1, White);
                    detail.alignment = TextAnchor.MiddleRight;
                    name.resizeTextForBestFit = detail.resizeTextForBestFit = false;
                    float height = Mathf.Ceil(Mathf.Max(name.preferredHeight, detail.preferredHeight)) + 12;
                    Position(name.rectTransform, top, height);
                    Position(detail.rectTransform, top, height);
                    top += height;
                }
            }
            else
            {
                var body = Label(row, text, 21, .04f, 1, .96f, 1, mine ? White : Ink);
                body.resizeTextForBestFit = false;
                body.alignment = TextAnchor.UpperLeft;
                float height = Mathf.Max(30, Mathf.Ceil(body.preferredHeight) + 4);
                Position(body.rectTransform, top, height);
                top += height;
            }
            row.sizeDelta = new Vector2(0, top + 9);
            _height += top + 19;

            static void Position(RectTransform rect, float offset, float height)
            {
                rect.sizeDelta = new Vector2(0, height);
                rect.anchoredPosition = new Vector2(0, -offset - height / 2);
            }
        }

        private static RectTransform Box(Transform parent, Color fill, float x, float y, float right, float top,
            bool blocksRaycasts = false)
        {
            var rect = ClinicUI.Panel("Customer group", parent, fill, blocksRaycasts);
            ClinicUI.Stretch(rect, new Vector2(x, y), new Vector2(right, top));
            return rect;
        }

        private static Text Label(Transform parent, string text, int size, float x, float y, float right, float top, Color color)
        {
            var label = ClinicUI.Label("Group text", parent, text, size, color, TextAnchor.MiddleLeft);
            label.supportRichText = false;
            ClinicUI.Fit(label, Math.Min(14, size));
            ClinicUI.Stretch(label.rectTransform, new Vector2(x, y), new Vector2(right, top));
            return label;
        }

        private static RectTransform Button(Transform parent, string text, Action action,
            float x, float y, float right, float top, out Text label, Color? ink = null, Color? fill = null)
        {
            var button = ClinicUI.Button(text, parent, text, 21, action, out label, fill ?? Green, ink ?? White);
            ClinicUI.Round(button.GetComponent<Image>());
            label.supportRichText = false;
            label.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(label, 14);
            var rect = button.GetComponent<RectTransform>();
            ClinicUI.Stretch(rect, new Vector2(x, y), new Vector2(right, top));
            return rect;
        }
    }
}
