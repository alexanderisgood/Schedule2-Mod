using System;
using System.Linq;
using S1API.PhoneApp;
using Schedule2.Config;
using Schedule2.Core.Clinic;
using Schedule2.Core.Opioids;
using Schedule2.Minigame;
using Schedule2.Products;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Clinic
{
    public sealed class ClinicPhoneApp : PhoneApp
    {
        private static readonly OpioidDefinitionSpec[] Prescriptions = OpioidCatalog.All.Where(spec => spec.IsClinicScammable).ToArray();
        private static ClinicPhoneApp? _instance;
        private static Sprite? _icon;
        private readonly Text[] _availability = new Text[Prescriptions.Length];
        private readonly Image[] _products = new Image[Prescriptions.Length];
        private Text? _hours;
        private Text? _open;
        private Text? _address;
        private Text? _quota;
        private Text? _shared;
        private Text? _trust;
        private Text? _heat;
        private Text? _pickup;
        private Text? _mapLabel;
        private Button? _mapButton;
        private Text? _seeds;
        private Button? _checkIn;
        private Text? _checkInLabel;

        protected override string AppName => "Schedule2VanceCare";
        protected override string AppTitle => "VanceCare";
        protected override string IconLabel => "VanceCare";
        protected override string IconFileName => "";
        protected override Sprite IconSprite
        {
            get
            {
                // A scene unload can destroy the Unity asset while its wrapper is still alive.
                if (_icon == null || _icon.texture == null) _icon = CreateIcon();
                return _icon;
            }
        }
        protected override EOrientation Orientation => EOrientation.Vertical;

        protected override void OnCreatedUI(GameObject container)
        {
            _instance = this;
            RectTransform? panel = null;
            try
            {
                panel = Box("VanceCare", container.transform, ClinicUI.Paper, 0, 0, 1, 1);
                var header = Box("Clinic header", panel, ClinicUI.Teal, 0, .79f, 1, 1);
                ClinicUI.Cross(Box("Clinic mark", header, Color.clear, .055f, .55f, .135f, .75f), ClinicUI.Accent);
                Label(header, ClinicLocation.DisplayName, 40, ClinicUI.Ink, .17f, .45f, .95f, .86f, bold: true);
                _address = Label(header, "Westville", 23, ClinicUI.Mint, .055f, .045f, .95f, .44f);

                var hours = Box("Walk-in hours", panel, ClinicUI.Sheet, 0, .704f, 1, .79f);
                _open = Label(hours, "Loading clinic", 24, ClinicUI.Green, .055f, 0, .57f, 1, bold: true);
                _hours = Label(hours, "", 24, ClinicUI.Print, .58f, 0, .945f, 1, right: true);
                Box("Rule", hours, ClinicUI.Rule, 0, 0, 1, .025f);

                Label(panel, "Your Codeine", 27, ClinicUI.Print, .055f, .618f, .55f, .696f, bold: true);
                _quota = Label(panel, "", 21, ClinicUI.SecondaryPrint, .55f, .618f, .945f, .696f, right: true);
                var list = Box("Prescription list", panel, ClinicUI.Sheet, .04f, .395f, .96f, .618f);
                ClinicUI.Round(list.GetComponent<Image>());
                for (int i = 0; i < Prescriptions.Length; i++)
                {
                    float height = 1f / Prescriptions.Length;
                    float top = 1 - i * height;
                    var row = Box(Prescriptions[i].DisplayName, list, Color.clear, 0, top - height, 1, top);
                    if (i > 0) Box("Rule", row, ClinicUI.Rule, .04f, .98f, .96f, 1);
                    var art = Box("Product", row, Color.white, .018f, .12f, .135f, .88f).GetComponent<Image>();
                    art.preserveAspect = true;
                    art.enabled = false;
                    _products[i] = art;
                    Label(row, Prescriptions[i].DisplayName, 23, ClinicUI.Print, .15f, .045f, .64f, .955f, bold: true);
                    _availability[i] = Label(row, "—", 21, ClinicUI.SecondaryPrint, .65f, .045f, .96f, .955f, right: true);
                }

                Label(panel, "Percs & Morphine", 21, ClinicUI.Print, .055f, .337f, .53f, .395f, bold: true);
                _shared = Label(panel, "", 21, ClinicUI.SecondaryPrint, .53f, .337f, .945f, .395f, right: true);
                _trust = Label(panel, "", 21, ClinicUI.SecondaryPrint, .055f, .272f, .5f, .337f, bold: true);
                _heat = Label(panel, "", 21, ClinicUI.SecondaryPrint, .51f, .272f, .945f, .337f, bold: true, right: true);
                var note = Box("Pickup note", panel, ClinicUI.Mint, .04f, .194f, .96f, .269f);
                ClinicUI.Round(note.GetComponent<Image>());
                _pickup = Label(note, "Checking appointment status…", 19, ClinicUI.Print, .045f, .04f, .955f, .96f);
                var seeds = ClinicUI.ClinicButton("Mara's seeds", panel, "Poppy seeds · Checking…", 20, ShowSeeds, out Text seedLabel);
                _seeds = seedLabel;
                ClinicUI.Fit(seedLabel, 14);
                ClinicUI.Stretch(seeds.GetComponent<RectTransform>(), new Vector2(.04f, .121f), new Vector2(.96f, .186f));
                _mapButton = ClinicUI.ClinicButton("Show on map", panel, "Locating clinic…", 27, OpenMap, out Text mapLabel);
                _mapLabel = mapLabel;
                ClinicUI.Stretch(_mapButton.GetComponent<RectTransform>(), new Vector2(.04f, .021f), new Vector2(.49f, .11f));
                _checkIn = ClinicUI.ClinicButton("Check in", panel, "Check in", 24, CheckIn, out Text checkInLabel);
                _checkInLabel = checkInLabel;
                ClinicUI.Stretch(_checkIn.GetComponent<RectTransform>(), new Vector2(.51f, .021f), new Vector2(.96f, .11f));
                RefreshStatus();
            }
            catch (Exception exception)
            {
                if (panel != null) UnityEngine.Object.Destroy(panel.gameObject);
                ClinicUI.ReportFailure("VanceCare", exception);
            }
        }

        protected override void OnDestroyed()
        {
            if (ReferenceEquals(_instance, this)) _instance = null;
            base.OnDestroyed();
        }

        internal static ClinicPhoneApp? Visible => !Market.MarketMessages.PhoneClosed &&
            _instance is { } app && app.IsOpen() ? app : null;

        internal void RefreshStatus()
        {
            if (_address == null || _hours == null || _open == null || _quota == null || _shared == null || _pickup == null ||
                _trust == null || _heat == null || _mapButton == null || _mapLabel == null) return;

            _address.text = ClinicLocation.Address;
            bool hasMapMarker = ClinicLocation.MapMarker is { IsUIReady: true, IsRemoved: false };
            _mapButton.interactable = hasMapMarker;
            _mapButton.targetGraphic.color = hasMapMarker ? ClinicUI.Green : ClinicUI.Sheet;
            _mapLabel.color = hasMapMarker ? ClinicUI.Ink : ClinicUI.Print;
            _mapLabel.text = hasMapMarker ? "Show on map" : "Locating clinic…";
            _hours.text = $"{TimeLabel(ModConfig.ClinicOpenHour)}–{TimeLabel(ModConfig.ClinicCloseHour)}";
            if (_checkIn != null && _checkInLabel != null)
            {
                bool canVisit = ClinicModule.CheckVisit() == null;
                _checkIn.interactable = canVisit;
                _checkIn.targetGraphic.color = canVisit ? ClinicUI.Green : ClinicUI.Sheet;
                _checkInLabel.text = canVisit ? "Check in" : "Check in on site";
                _checkInLabel.color = canVisit ? ClinicUI.Ink : ClinicUI.SecondaryPrint;
            }
            if (!ClinicModule.Ready) return;

            bool open = ClinicModule.Open;
            _open.text = open ? "Walk-ins open" : "Walk-ins closed";
            _open.color = open ? ClinicUI.Green : ClinicUI.Amber;
            for (int i = 0; i < Prescriptions.Length; i++)
            {
                var image = _products[i];
                if (image.sprite == null)
                    image.sprite = OpioidRegistry.GetProductDefinition(Prescriptions[i].Tier)?.Icon;
                image.enabled = image.sprite != null;
            }
            if (!ClinicModule.Synced)
            {
                if (_seeds != null) _seeds.text = "Poppy seeds · Syncing";
                _quota.text = "Syncing";
                _shared.text = _heat.text = _trust.text = "";
                foreach (Text label in _availability) label.text = "—";
                _pickup.text = "Waiting for clinic records from the host.";
                return;
            }

            var state = ClinicModule.State;
            int now = ClinicModule.Now;
            int rank = ClinicModule.Rank;
            if (_seeds != null)
            {
                string? missing = state.MissingSeedRequirement(rank);
                _seeds.text = missing != null ? $"Poppy seeds · {missing}" :
                    AtSeedStand ? "Browse Mara's poppy seeds" : "Find Mara's seeds on map";
            }
            int filled = state.DailyScripts(now);
            int limit = OpioidEconomyRules.MaxClinicScriptsPerDay;
            var today = state.CodeineToday(now);
            _quota.text = $"{today.Remaining}/{today.Limit} left today";
            _shared.text = $"Shared · {filled}/{limit} used";
            _trust.text = $"Vance trust  {state.VanceTrust}%";
            _heat.text = $"Audit heat  {state.AuditHeat}%";
            _heat.color = state.AuditHeat >= OpioidEconomyRules.AuditHeatThreshold ? ClinicUI.Red : ClinicUI.SecondaryPrint;
            bool anyPickup = false;
            for (int i = 0; i < Prescriptions.Length; i++)
            {
                var spec = Prescriptions[i];
                var tile = _availability[i];
                int wait = state.CooldownRemaining(spec.Tier, now);
                string? blocked = state.ClinicBlock(spec.Tier, now, rank, open);
                bool hasPickup = state.ScriptsToClaim.TryGetValue(spec.Tier, out int count) && count > 0;
                anyPickup |= hasPickup;
                tile.text = blocked switch
                {
                    _ when hasPickup => $"{count} to collect",
                    null => $"${OpioidEconomyRules.ClinicFee(spec.Tier)} visit",
                    _ when !open => "Closed",
                    _ when state.BanUntil > now => "Suspended",
                    _ when rank < spec.RequiredRankIndex => spec.RankName,
                    _ when state.VanceTrust < spec.RequiredVanceTrust => $"Vance {spec.RequiredVanceTrust}%",
                    _ when state.DealerTrust < spec.RequiredDealerTrust => $"Dealer {spec.RequiredDealerTrust}%",
                    _ when state.ScamCount < spec.RequiredCompletedScams => spec.RequiredCompletedScams == 1
                        ? "1 prior visit" : $"{spec.RequiredCompletedScams} prior visits",
                    _ when (spec.Tier == OpioidTier.Codeine ? today.Remaining == 0 : filled >= limit) => "Daily limit",
                    _ => $"In {ClinicMemory.FormatRemaining(wait)}"
                };
                tile.fontStyle = hasPickup || blocked == null ? FontStyle.Bold : FontStyle.Normal;
                tile.color = hasPickup || blocked == null ? ClinicUI.Green : ClinicUI.SecondaryPrint;
            }

            _pickup.text = state.BanUntil > now
                ? $"Access suspended for {ClinicMemory.FormatRemaining(state.BanUntil - now)}."
                : state.PendingDrop.HasValue ? VanceSupply.OrderStatus()
                : anyPickup ? "Collect your prescription at reception."
                : today.NextTrust is int trust ? $"At {trust}% Vance trust each player can get {today.NextLimit} Codeine bottles per day."
                : open ? "Check in here or at reception once you reach Vance Walk-In." : "Come back during walk-in hours.";
        }

        private void CheckIn()
        {
            if (ClinicModule.CheckVisit() != null) { RefreshStatus(); return; }
            ClosePhone(ClinicModule.OpenIntake, "Check in at the reception desk.");
        }

        private static bool AtSeedStand => S1API.Entities.Player.Local is { } player && SeedDealer.AtStand(player.Position);

        private void ShowSeeds()
        {
            if (!ClinicModule.Ready || !ClinicModule.Synced) return;
            if (ClinicModule.SeedsUnlocked && !AtSeedStand)
            {
                OpenMap(seeds: true);
                return;
            }
            ClosePhone(() =>
            {
                if (!ClinicModule.SeedsUnlocked) ScamMinigameUI.ShowNotice(ClinicModule.SeedLockHint);
                else ScamMinigameUI.OpenSeedDealer();
            }, "Visit Mara outside Vance Walk-In.");
        }

        private void ClosePhone(Action action, string fallback)
        {
            try
            {
                var phone = GameBridge.NativeSingleton("ScheduleOne.UI.Phone.Phone");
                var close = phone?.GetType().GetMethod("SetIsOpen", new[] { typeof(bool) });
                if (close == null) { if (_pickup != null) _pickup.text = fallback; return; }
                CloseApp();
                close.Invoke(phone, new object[] { false });
                action();
            }
            catch (Exception error) { ClinicUI.ReportFailure("VanceCare check-in", error); }
        }

        private void OpenMap() => OpenMap(false);

        private void OpenMap(bool seeds)
        {
            var target = seeds && ClinicLocation.SeedMarker is { IsUIReady: true, IsRemoved: false } stand
                ? stand : ClinicLocation.MapMarker;
            if (target is not { IsUIReady: true, IsRemoved: false } marker) return;
            CloseApp();
            try
            {
                if (marker.Focus()) return;
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Opening the clinic on the map", exception);
            }
            OpenApp();
        }

        private static RectTransform Box(string name, Transform parent, Color fill, float left, float bottom, float right, float top)
        {
            var rect = ClinicUI.Panel(name, parent, fill);
            ClinicUI.Stretch(rect, new Vector2(left, bottom), new Vector2(right, top));
            return rect;
        }

        private static Text Label(Transform parent, string content, int size, Color color, float left, float bottom,
            float end, float top, bool bold = false, bool right = false)
        {
            var label = ClinicUI.Label(content, parent, content, size, color, right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            ClinicUI.Fit(label, size * 3 / 4);
            ClinicUI.Stretch(label.rectTransform, new Vector2(left, bottom), new Vector2(end, top));
            return label;
        }

        private static string TimeLabel(int time) => $"{time / 100:00}:{time % 100:00}";

        private static Sprite CreateIcon()
        {
            const int size = 48;
            var image = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "VanceCare icon",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Abs(x + .5f - size / 2f);
                float dy = Mathf.Abs(y + .5f - size / 2f);
                float cornerX = Mathf.Max(0, dx - 15f);
                float cornerY = Mathf.Max(0, dy - 15f);
                bool cross = Mathf.Max(dx, dy) < 13f && Mathf.Min(dx, dy) < 4f;
                Color pixel = cross ? ClinicUI.Sheet : Color.Lerp(ClinicUI.Teal, ClinicUI.Green, y / (float)size);
                pixel.a = Mathf.Clamp01(8.5f - Mathf.Sqrt(cornerX * cornerX + cornerY * cornerY));
                image.SetPixel(x, y, pixel);
            }
            image.Apply(false, true);
            return Sprite.Create(image, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        }
    }
}
