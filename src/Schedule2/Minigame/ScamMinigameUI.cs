using System;
using System.Linq;
using S1API.Entities;
using S1API.Input;
using S1API.Logging;
using S1API.Money;
using Schedule2.UI;
using Schedule2.Clinic;
using Schedule2.Core.Clinic;
using Schedule2.Core.Minigame;
using Schedule2.Core.Opioids;
using Schedule2.Products;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Minigame
{
    internal static class ScamMinigameUI
    {
        private static readonly Log Logger = new Log("Schedule2.UI");
        private static bool _reportedHud;
        private static GameObject? _root;
        private static RectTransform? _card;
        private static Transform? _body;
        private static ScamSession? _session;
        private static Text? _status;
        private static Text? _pulse;
        private static RectTransform? _beat;
        private static Text? _clock;
        private static Text? _cue;
        private static Button? _breathButton;
        private static Text? _breathLabel;
        private static RectTransform? _riskFill;
        private static RectTransform? _clockFill;
        private static Image? _clockColor;
        private static RectTransform? _needle;
        private static Image? _target;
        private static ScamPhase? _rendered;
        private static int _renderedStep;
        private static int _lastSuspicion;
        private static int _lastSeconds;
        private static double _questionTime;
        private static bool _examReady;
        private static string? _feedback;
        private static float _openedAt;
        private static Vector3? _openedPosition;
        private static bool _nativeCursor;
        private static CursorLockMode _priorLock;
        private static bool _priorVisible;
        internal static bool AppointmentInProgress => _session != null;
        internal static bool IsOpen => _root != null && _root.activeInHierarchy;

        internal static void StartVisit(ScamSession session)
        {
            _feedback = null;
            _examReady = false;
            _rendered = null;
            _session = session;
        }

        internal static void OpenIntake()
        {
            if (AppointmentInProgress) return;
            string? blocked = ClinicModule.CheckVisit();
            if (!ShowPage("Reception", blocked)) return;
            if (blocked != null) return;
            var state = ClinicModule.State;
            int now = ClinicModule.Now;
            var today = state.CodeineToday(now);
            Summary($"Your Codeine · Vance trust {state.VanceTrust}%", $"{today.Remaining} / {today.Limit} left today");
            foreach (OpioidDefinitionSpec spec in OpioidCatalog.All.Where(spec => spec.IsClinicScammable))
            {
                if (spec.Tier == OpioidTier.Percs)
                    Summary("Percs & Morphine · Shared", $"{state.DailyScripts(now)} / {OpioidEconomyRules.MaxClinicScriptsPerDay} filled today");
                string? gate = ClinicModule.CheckTier(spec.Tier);
                int fee = OpioidEconomyRules.ClinicFee(spec.Tier);
                string detail = spec.Tier == OpioidTier.Codeine && today.NextTrust is int trust
                    ? $"Unlock {today.NextLimit} per day at {trust}% Vance trust." : "Choose a cover story";
                Offer(spec.DisplayName, gate ?? detail, OpioidRegistry.GetProductDefinition(spec.Tier)?.Icon,
                    $"Visit  ${fee}", () => OpenCover(spec.Tier), available: gate == null);
            }
            if (ClinicModule.State.ScriptsToClaim.Count > 0)
                TextBlock("Ready at reception", 16, bold: true);
            foreach (var pair in ClinicModule.State.ScriptsToClaim.ToArray())
            {
                OpioidTier tier = pair.Key;
                int quantity = ClinicModule.State.PickupQuantity(tier);
                if (quantity == 0) continue;
                string label = $"Collect {quantity} × {OpioidCatalog.GetSpec(tier).DisplayName}";
                if (pair.Value > quantity) label += $"   ·   {pair.Value} waiting";
                ActionButton(label, () => ShowNotice(ClinicModule.ClaimScript(tier)), secondary: true);
            }
        }

        internal static void OpenBusiness()
        {
            if (AppointmentInProgress) return;
            string? blocked = ClinicModule.CheckAccess();
            if (!ShowPage("Back window", blocked)) return;
            if (blocked != null) return;
            var state = ClinicModule.State;
            if (!state.SecondOpinion)
            {
                Say(DrVanceDialogue.Backroom);
                ActionButton("Ask about the ledger", () => ShowNotice(VanceSupply.Confront()));
                return;
            }

            if (state.PendingDrop.HasValue)
            {
                TextBlock(VanceSupply.OrderStatus(), 18);
                if (state.IsMeetup) ActionButton("Collect order", () => ShowNotice(VanceSupply.Claim()));
                return;
            }

            Summary("Wholesale orders", $"Cash  ${Money.GetCashBalance():N0}");
            foreach (var tier in new[] { OpioidTier.Morphine, OpioidTier.Heroin, OpioidTier.Fentanyl })
            {
                string title = VanceSupply.OrderLabel(tier);
                string? gate = VanceSupply.CheckOrder(tier);
                int amount = VanceSupply.OrderQuantity(tier);
                int price = VanceSupply.OrderPrice(tier);
                bool meetup = tier == OpioidTier.Morphine;
                Sprite? icon = meetup ? OpioidRegistry.GetProductDefinition(tier)?.Icon :
                    OpioidRegistry.GetPrecursorDefinition(tier == OpioidTier.Heroin
                        ? OpioidCatalog.AceticPrecursorId : OpioidCatalog.SyntheticPrecursorId)?.Icon;
                string pickup = meetup ? "Back window" : "Dead drop";
                Offer(title, gate ?? $"{amount} × ${price}   ·   {pickup}", icon, $"Order  ${amount * price}",
                    () => ShowNotice(VanceSupply.PlaceOrder(tier)), available: gate == null);
            }
        }

        internal static void ShowNotice(string message)
        {
            if (AppointmentInProgress || !ShowPage("Vance Walk-In", message)) return;
            ActionButton("Done", () => Close());
        }

        internal static void OpenSeedDealer(string? message = null)
        {
            if (AppointmentInProgress) return;
            string? blocked = SeedDealer.CheckAccess();
            if (!ShowPage(SeedDealer.DisplayName, blocked, garden: true) || blocked != null) return;
            Summary("Seed packets", $"Cash  ${Money.GetCashBalance():N0}");
            foreach (PoppySeed seed in PoppyGarden.SeedVarieties)
            {
                var variety = PoppyGarden.SeedInfo(seed);
                var item = OpioidRegistry.GetPrecursorDefinition(variety.Id);
                Offer(variety.Name, Harvest(seed), item?.Icon, item == null ? "Sold out" : $"Buy  ${variety.Price}",
                    () => OpenSeedDealer(ClinicModule.PurchaseSeed(variety.Id)), available: item != null);
            }
            if (message != null) TextBlock(message, 16, ClinicUI.Teal, bold: true);
            TextBlock("Need Pharmaceutical Cut? Ask Oscar at the warehouse after 6 PM.", 14, ClinicUI.SecondaryPrint);
        }

        private static string Harvest(PoppySeed seed)
        {
            var variety = PoppyGarden.SeedInfo(seed);
            return $"{ClinicMemory.FormatRemaining(variety.Minutes)} to grow   ·   {variety.Yield} flowers";
        }

        internal static void ChoosePoppySeed(Action<PoppySeed> plant)
        {
            if (AppointmentInProgress || !ShowPage("Plant a poppy seed", garden: true)) return;
            var carried = GameBridge.CarriedItems().Select(item => item.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool hasSeeds = false;
            foreach (PoppySeed seed in PoppyGarden.SeedVarieties)
            {
                var variety = PoppyGarden.SeedInfo(seed);
                if (!carried.Contains(variety.Id)) continue;
                hasSeeds = true;
                Offer(variety.Name, Harvest(seed), OpioidRegistry.GetPrecursorDefinition(variety.Id)?.Icon, "Plant", () => plant(seed));
            }
            if (!hasSeeds) TextBlock("Buy seed packets from Mara Finch outside Vance Walk-In.", 16);
        }

        internal static void Close(bool leaveAppointment = true)
        {
            ClinicCoop.Dismiss();
            if (leaveAppointment && _session is { } session)
                session.Leave();

            var closedSession = _session;
            _session = null;
            _rendered = null;
            _feedback = null;
            if (_root != null)
            {
                _root.SetActive(false);
                UnityEngine.Object.Destroy(_root);
                Cursor.lockState = _priorLock;
                Cursor.visible = _priorVisible;
            }
            // The native camera's UI registration outlives a destroyed canvas.
            // Release only our own registration even when Unity removed it first.
            if (_nativeCursor && GameBridge.SetClinicUI(false)) _nativeCursor = false;
            _root = null;
            _card = null;
            _body = null;
            _openedPosition = null;
            ClearReadouts();
            if (leaveAppointment && closedSession != null)
                ClinicModule.Complete(closedSession);
        }

        internal static void Tick(float seconds)
        {
            if (_root == null)
            {
                if (_nativeCursor && GameBridge.SetClinicUI(false)) _nativeCursor = false;
                return;
            }
            var player = Player.Local;
            bool steppedAway = _openedPosition is { } origin && player != null &&
                (player.Position - origin).sqrMagnitude > 2.75f * 2.75f;
            bool dismissInput = Time.unscaledTime - _openedAt > 0.20f &&
                (Controls.GetButtonDown(ButtonCode.Escape) || Controls.GetButtonDown(ButtonCode.Back) ||
                 Controls.MotionAxis.sqrMagnitude > .25f);
            if (player == null || player.IsDead || player.IsSleeping || player.IsReadyToSleep ||
                !_root.activeInHierarchy || steppedAway || dismissInput)
            {
                Close();
                return;
            }

            if (_session is not { } session) return;
            if (ClinicModule.CheckVisit() != null)
            {
                Close();
                return;
            }
            if (session.Phase == ScamPhase.Finished)
            {
                Finish(session);
                return;
            }

            int step = CurrentStep(session);
            if (_rendered != session.Phase || _renderedStep != step)
            {
                Render(session, step);
                UpdateReadouts(session);
                return;
            }
            if (session.Phase == ScamPhase.Exam && !_examReady) return;

            ScamPhase before = session.Phase;
            bool feint = session.IsFeint;
            session.Tick(seconds);
            if (session.Phase != before || CurrentStep(session) != step)
            {
                if (before == ScamPhase.Diagnostic) _feedback = "You let the question hang.";
                if (before == ScamPhase.Exam)
                    _feedback = feint ? "You held still through the feint." : "You missed the tap.";
            }
            if (session.Phase == ScamPhase.Finished) Finish(session);
            else UpdateReadouts(session);
        }

        private static int CurrentStep(ScamSession session) =>
            session.Phase == ScamPhase.Exam ? session.ExamCue : session.QuestionNumber;

        private static void UpdateReadouts(ScamSession session)
        {
            if (_breathButton != null)
            {
                _breathButton.interactable = session.CanSteadyBreathing;
                if (_breathLabel != null && session.HasSteadiedBreathing) _breathLabel.text = "Breathing steadied";
            }
            if (_status != null && _pulse != null && _riskFill != null && _lastSuspicion != session.Suspicion)
            {
                _lastSuspicion = session.Suspicion;
                _status.text = $"Suspicion   {session.Suspicion}%";
                _status.color = session.Suspicion >= 70 ? ClinicUI.Red : ClinicUI.SecondaryPrint;
                _pulse.text = $"Pulse   {session.Pulse} bpm";
                SetFill(_riskFill, session.Suspicion / 100f);
                _riskFill.GetComponent<Image>().color = session.Suspicion >= 70 ? ClinicUI.Red : ClinicUI.Amber;
            }
            if (_beat != null)
            {
                float phase = Mathf.Repeat(Time.unscaledTime * session.Pulse / 60f, 1);
                _beat.localScale = Vector3.one * (1f + .35f * Mathf.Max(0, 1 - phase * 5));
            }
            if (_clock != null && _clockFill != null && _clockColor != null)
            {
                int seconds = (int)Math.Ceiling(session.SecondsLeft);
                if (_lastSeconds != seconds)
                {
                    _lastSeconds = seconds;
                    _clock.text = $"{seconds}s to answer";
                    _clock.color = _clockColor.color = seconds <= 3 ? ClinicUI.Red : ClinicUI.Green;
                }
                SetFill(_clockFill, (float)(session.SecondsLeft / _questionTime));
            }
            if (_needle != null)
            {
                _needle.anchorMin = _needle.anchorMax = new Vector2((float)session.Cursor, .5f);
                _needle.anchoredPosition = Vector2.zero;
            }
            if (_cue == null || _target == null) return;

            double start = session.Center - session.Width / 2;
            double end = session.Center + session.Width / 2;
            bool wait = session.Cursor < start;
            bool feint = session.IsFeint && !wait;
            bool inside = !wait && !feint && session.Cursor <= end;
            _cue.text = session.Phase == ScamPhase.Forgery
                ? wait ? "Wait for the green band" : inside ? "Stamp now!" : "Too late"
                : wait ? "Hammer raised" : feint ? "Feint. Hold still." : inside ? "Tap. Wince now!" : "The tap has passed";
            _cue.color = feint ? ClinicUI.Red : inside ? ClinicUI.Green : ClinicUI.Print;
            _target.color = feint ? ClinicUI.Rule : inside ? new Color32(79, 189, 121, 255) : ClinicUI.Green;
        }

        private static void OpenCover(OpioidTier tier)
        {
            int fee = OpioidEconomyRules.ClinicFee(tier);
            if (!ShowPage("Pick a cover story", back: OpenIntake)) return;
            Summary(OpioidCatalog.GetSpec(tier).DisplayName, $"${fee} visit");
            if (tier == OpioidTier.Codeine)
            {
                var state = ClinicModule.State;
                var today = state.CodeineToday(ClinicModule.Now);
                var offer = today.Offer;
                string Gain(int amount) => state.VanceTrust >= 100 ? "" : $" (+{Math.Min(amount, 100 - state.VanceTrust)} trust)";
                string amounts = $"Signed {offer.StandardYield}{Gain(ClinicMemory.SignedTrustGain)}";
                if (offer.BumpedYield > offer.StandardYield)
                    amounts += $" · Altered {offer.BumpedYield}{Gain(ClinicMemory.AlteredTrustGain)}";
                TextBlock($"{amounts}\nYour daily limit is {today.Limit} bottles. Vance trust is shared.", 15, ClinicUI.Green);
            }
            TextBlock("Choosing a story starts the visit. Vance keeps the fee even if he refuses to sign.", 16, ClinicUI.SecondaryPrint);
            var stories = AilmentDatabase.All;
            for (int i = 0; i < stories.Count; i += 2)
            {
                Transform row = TwoColumns("Cover stories");
                for (int j = i; j < Math.Min(i + 2, stories.Count); j++)
                {
                    var story = stories[j];
                    ActionButton(story.Name, () =>
                    {
                        if (!GameBridge.IsHost) ShowNotice(ClinicCoop.RequestVisit(tier, story));
                        else if (ClinicModule.Start(tier, story) is { } session) StartVisit(session);
                        else ShowNotice(ClinicModule.CheckTier(tier) ?? "Try again in a moment.");
                    }, secondary: true, parent: row, height: 47);
                }
            }
        }

        private static void Render(ScamSession session, int step)
        {
            _rendered = session.Phase;
            _renderedStep = step;
            string phase = session.Phase switch
            {
                ScamPhase.Intake => "Intake form",
                ScamPhase.Diagnostic => $"Question {session.QuestionNumber} of {session.QuestionCount}",
                ScamPhase.Exam => "Reflex exam",
                ScamPhase.Forgery => "Alter the script",
                _ => "Prescription"
            };
            if (!ShowPage(phase)) return;
            if (_feedback != null && session.Phase != ScamPhase.Diagnostic)
                TextBlock(_feedback, 15, ClinicUI.Amber);
            switch (session.Phase)
            {
                case ScamPhase.Intake:
                    Say(DrVanceDialogue.Intake);
                    var form = ClinicUI.Panel("Intake sheet", _body!, ClinicUI.Sheet);
                    ClinicUI.Round(form.GetComponent<Image>());
                    Column(form, 9, 0);
                    Field(form, "Complaint", session.Story.Name);
                    Field(form, "Affected side", session.Side);
                    Field(form, "Started", session.Since);
                    Field(form, "Missed activity", session.Story.MissingActivity);
                    TextBlock("Remember your answers. Vance will ask about them.", 15, ClinicUI.SecondaryPrint);
                    ActionButton("Hand over the form", session.SubmitIntake);
                    break;
                case ScamPhase.Diagnostic:
                    // Keep both answer buttons in place between one- and two-line questions.
                    Say(session.Question.Prompt, minimum: 50);
                    _questionTime = session.SecondsLeft;
                    var timer = ClinicUI.Panel("Response timer", _body!, Color.clear);
                    MinimumHeight(timer, 22);
                    _clock = Caption(timer, "", 16, ClinicUI.Green, 0, 0, .34f, 1, bold: true);
                    if (_feedback != null)
                        Caption(timer, _feedback, 15, ClinicUI.Amber, .35f, 0, 1, 1, alignment: TextAnchor.MiddleRight);
                    _clockFill = ProgressBar("Time left", ClinicUI.Green, 8);
                    _clockColor = _clockFill.GetComponent<Image>();
                    var shownQuestion = session.Question;
                    for (int i = 0; i < shownQuestion.Answers.Count; i++)
                    {
                        int index = i;
                        ActionButton(shownQuestion.Answers[i].Label, () =>
                        {
                            if (session.Phase != ScamPhase.Diagnostic || !ReferenceEquals(session.Question, shownQuestion))
                                return;
                            int suspicion = session.Suspicion;
                            session.Answer(index);
                            _feedback = session.Suspicion > suspicion ? "Vance scribbled a note." : "Vance let that answer pass.";
                        }, secondary: true);
                    }
                    if (!session.HasSteadiedBreathing)
                    {
                        _breathButton = ClinicUI.ClinicButton("Steady breathing", _body!,
                            "Steady breathing   ·   -15 suspicion   ·   costs 2.5s", 15, () =>
                            {
                                session.SteadyBreathing();
                                UpdateReadouts(session);
                            }, out _breathLabel, ClinicUI.Sheet, ClinicUI.Green);
                        MinimumHeight(_breathButton.GetComponent<RectTransform>(), 38);
                    }
                    break;
                case ScamPhase.Exam:
                    Say("Sit still. This will take a second.");
                    TextBlock("Wait for contact, then click Wince. Hold still if he stops short.", 15, ClinicUI.SecondaryPrint);
                    if (!_examReady)
                    {
                        ActionButton("Start the reflex exam", () =>
                        {
                            _examReady = true;
                            Render(session, step);
                            UpdateReadouts(session);
                        });
                        break;
                    }
                    TimingBar(session);
                    ActionButton("Wince", () =>
                    {
                        if (session.Phase != ScamPhase.Exam || session.ExamCue != step) return;
                        int suspicion = session.Suspicion;
                        session.Wince();
                        _feedback = session.FlinchedDuringFeint ? "Vance caught the fake."
                            : session.Suspicion > suspicion ? "Your reaction was off." : "Vance bought the reaction.";
                    });
                    break;
                case ScamPhase.ScriptPad:
                    Summary(OpioidCatalog.GetSpec(session.Tier).DisplayName, "Signed");
                    var yield = ClinicModule.State.Offer(session.Tier, ClinicModule.Now);
                    bool canAlter = yield.BumpedYield > yield.StandardYield;
                    TextBlock(canAlter ? "Take the prescription or change the quantity before Vance checks the pad."
                        : "This fills the rest of your Codeine allowance for today.", 17);
                    ActionButton($"Take signed script   ·   {yield.StandardYield} {(yield.StandardYield == 1 ? "unit" : "units")}", session.TakeStandard);
                    if (!canAlter) break;
                    ActionButton($"Alter the script   ·   {yield.BumpedYield} units", session.StartForgery, secondary: true);
                    TextBlock("Caught altering it? The clinic bans you for 48 hours and calls the police.", 14, ClinicUI.Red);
                    break;
                case ScamPhase.Forgery:
                    TextBlock("Stamp inside the green window before Vance checks the pad.", 17);
                    TimingBar(session);
                    ActionButton("Stamp", session.Stamp);
                    break;
            }
            Vitals();
        }

        private static void Finish(ScamSession session)
        {
            _session = null;
            _rendered = null;
            _feedback = null;
            string message = ClinicModule.Complete(session);
            if (!GameBridge.IsHost) { ShowNotice(message); return; }
            string title = session.Outcome switch
            {
                ClinicOutcome.Standard => "Prescription signed",
                ClinicOutcome.Bumped => "Altered prescription accepted",
                ClinicOutcome.ForgeryCaught => "Forgery caught",
                ClinicOutcome.Busted => "Appointment refused",
                _ => "Appointment ended"
            };
            if (ShowPage(title, message)) ActionButton("Done", () => Close());
        }

        private static bool ShowPage(string title, string? message = null, Action? back = null, bool garden = false)
        {
            try
            {
                if (_root == null)
                {
                    _priorLock = Cursor.lockState;
                    _priorVisible = Cursor.visible;
                    _nativeCursor = false;
                    _root = new GameObject("Schedule 2 clinic HUD");
                    var canvas = _root.AddComponent<Canvas>();
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.sortingOrder = 1800;
                    var scaler = _root.AddComponent<CanvasScaler>();
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    // Reserve at least this much space on 4:3 and ultrawide displays alike.
                    scaler.referenceResolution = new Vector2(1280, 720);
                    scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                    _root.AddComponent<GraphicRaycaster>();

                    _nativeCursor = GameBridge.SetClinicUI(true);
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    _openedAt = Time.unscaledTime;
                    _openedPosition = Player.Local?.Position;
                }
                if (_card != null)
                {
                    _card.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(_card.gameObject);
                }
                ClearReadouts();

                _card = ClinicUI.Panel("Appointment clipboard", _root.transform, ClinicUI.Print, blocksRaycasts: true);
                _card.anchorMin = _card.anchorMax = new Vector2(.964f, .88f);
                _card.pivot = new Vector2(1, 1);
                _card.anchoredPosition = Vector2.zero;
                _card.sizeDelta = new Vector2(520, 0);
                ClinicUI.Round(_card.GetComponent<Image>());
                var shadow = _card.gameObject.AddComponent<Shadow>();
                shadow.effectDistance = new Vector2(4, -6);
                shadow.effectColor = new Color(0, 0, 0, .38f);
                Column(_card, 4, 0);
                var fitter = _card.gameObject.AddComponent<ContentSizeFitter>();
                fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var header = ClinicUI.Panel("Header", _card, garden ? ClinicUI.Control : ClinicUI.Teal);
                MinimumHeight(header, 68);
                if (!garden)
                {
                    var mark = ClinicUI.Panel("Vance cross", header, Color.clear);
                    ClinicUI.Stretch(mark, new Vector2(.035f, .29f), new Vector2(.091f, .71f));
                    ClinicUI.Cross(mark, ClinicUI.Accent);
                }
                float left = garden ? .035f : .12f;
                string context = garden ? "WESTVILLE SEED STAND" :
                    _session is { } active ? OpioidCatalog.GetSpec(active.Tier).DisplayName.ToUpperInvariant() :
                    title == ClinicLocation.DisplayName ? "PAIN & WELLNESS" : "VANCE WALK-IN";
                Caption(header, context, 13, ClinicUI.Mint, left, .56f, .78f, .92f, bold: true);
                Caption(header, title, 24, ClinicUI.Ink, left, .08f, .79f, .60f, bold: true);
                var dismiss = ClinicUI.ClinicButton("Dismiss", header, back != null ? "Back" : AppointmentInProgress ? "Leave" : "Close",
                    15, back ?? Dismiss, out _, ClinicUI.Mint, ClinicUI.Print);
                ClinicUI.Stretch(dismiss.GetComponent<RectTransform>(), new Vector2(.81f, .23f), new Vector2(.965f, .77f));

                var content = ClinicUI.Panel("Appointment content", _card, ClinicUI.Paper);
                Column(content, 18, 9);
                _body = content;
                if (message != null) TextBlock(message, 17);
                if (!_reportedHud)
                {
                    _reportedHud = true;
                    Logger.Msg("Clinic appointment clipboard ready.");
                }
                return true;
            }
            catch (Exception exception)
            {
                ClinicUI.ReportFailure("Clinic appointment HUD", exception);
                Close(false);
                return false;
            }
        }

        private static void Dismiss()
        {
            if (_session is not { } active)
            {
                Close();
                return;
            }
            active.Leave();
            Finish(active);
        }

        private static void ClearReadouts()
        {
            _status = null;
            _pulse = null;
            _beat = null;
            _lastSuspicion = -1;
            _lastSeconds = -1;
            _clock = null;
            _cue = null;
            _breathButton = null;
            _breathLabel = null;
            _riskFill = null;
            _clockFill = null;
            _clockColor = null;
            _needle = null;
            _target = null;
        }

        private static void Column(RectTransform parent, int padding, int spacing)
        {
            var layout = parent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
        }

        private static Transform TwoColumns(string name)
        {
            var row = ClinicUI.Panel(name, _body!, Color.clear);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = true;
            return row;
        }

        private static Text TextBlock(string content, int size, Color? color = null, bool bold = false, int minimum = 0)
        {
            var label = ClinicUI.Label("Clinic text", _body!, content, size, color ?? ClinicUI.Print);
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            if (minimum > 0) label.gameObject.AddComponent<LayoutElement>().minHeight = minimum;
            return label;
        }

        private static void Say(string dialogue, int minimum = 0)
        {
            TextBlock("DR. VANCE", 13, ClinicUI.Green, bold: true);
            TextBlock(dialogue, 20, bold: true, minimum: minimum);
        }

        private static Text Caption(Transform parent, string text, int size, Color color, float x, float y,
            float right, float top, bool bold = false, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var label = ClinicUI.Label("Caption", parent, text, size, color, alignment);
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            ClinicUI.Fit(label, Math.Max(12, size * 4 / 5));
            ClinicUI.Stretch(label.rectTransform, new Vector2(x, y), new Vector2(right, top));
            return label;
        }

        private static void Summary(string title, string detail)
        {
            var row = ClinicUI.Panel("Summary", _body!, Color.clear);
            MinimumHeight(row, 24);
            Caption(row, title, 18, ClinicUI.Print, 0, 0, .62f, 1, bold: true);
            Caption(row, detail, 16, ClinicUI.Green, .62f, 0, 1, 1, bold: true, alignment: TextAnchor.MiddleRight);
        }

        private static void Offer(string title, string detail, Sprite? icon, string action, Action clicked, bool available = true)
        {
            var row = ClinicUI.Panel(title, _body!, ClinicUI.Sheet);
            ClinicUI.Round(row.GetComponent<Image>());
            MinimumHeight(row, 76);
            if (icon != null)
            {
                var art = ClinicUI.Panel("Item", row, Color.white).GetComponent<Image>();
                art.sprite = icon;
                art.preserveAspect = true;
                ClinicUI.Stretch(art.rectTransform, new Vector2(.015f, .12f), new Vector2(.135f, .88f));
            }
            float left = icon != null ? .154f : .04f;
            Caption(row, title, 17, ClinicUI.Print, left, .56f, .72f, .93f, bold: true);
            Caption(row, detail, 14, available ? ClinicUI.SecondaryPrint : ClinicUI.Amber, left, .06f, .72f, .56f);
            var button = ClinicUI.ClinicButton(title, row, action, 15, clicked, out Text label);
            ClinicUI.Stretch(button.GetComponent<RectTransform>(), new Vector2(.736f, .213f), new Vector2(.975f, .787f));
            button.interactable = available;
            if (!available)
            {
                button.GetComponent<Image>().color = ClinicUI.Paper;
                label.color = ClinicUI.Print;
            }
        }

        private static void Field(Transform form, string title, string value)
        {
            var row = ClinicUI.Panel(title, form, Color.clear);
            MinimumHeight(row, 32);
            Caption(row, title, 15, ClinicUI.SecondaryPrint, .02f, 0, .37f, 1);
            Caption(row, value, 16, ClinicUI.Print, .38f, 0, .98f, 1, bold: true);
            ClinicUI.Stretch(ClinicUI.Panel("Rule", row, ClinicUI.Rule), new Vector2(.02f, 0), new Vector2(.98f, .03f));
        }

        private static Button ActionButton(string text, Action clicked, bool secondary = false, Transform? parent = null, int height = 43)
        {
            var button = ClinicUI.ClinicButton("Clinic option", parent ?? _body!, text, 17, clicked, out _,
                secondary ? ClinicUI.Mint : ClinicUI.Green, secondary ? ClinicUI.Print : ClinicUI.Ink);
            MinimumHeight(button.GetComponent<RectTransform>(), height);
            return button;
        }

        private static void MinimumHeight(RectTransform rect, float height)
        {
            rect.gameObject.AddComponent<LayoutElement>().minHeight = height;
        }

        private static RectTransform ProgressBar(string name, Color color, float height)
        {
            var track = ClinicUI.Panel(name, _body!, ClinicUI.Rule);
            MinimumHeight(track, height);
            var fill = ClinicUI.Panel("Fill", track, color);
            SetFill(fill, 0);
            return fill;
        }

        private static void SetFill(RectTransform fill, float amount)
        {
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(Mathf.Clamp01(amount), 1f);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
        }

        private static void Vitals()
        {
            var row = ClinicUI.Panel("Vitals", _body!, Color.clear);
            MinimumHeight(row, 26);
            _status = Caption(row, "", 15, ClinicUI.SecondaryPrint, 0, 0, .55f, 1, bold: true);
            _pulse = Caption(row, "", 15, ClinicUI.SecondaryPrint, .73f, 0, 1, 1, alignment: TextAnchor.MiddleRight);
            _beat = ClinicUI.Panel("Pulse beat", row, Color.clear);
            ClinicUI.Stretch(_beat, new Vector2(.69f, .27f), new Vector2(.715f, .73f));
            ClinicUI.Cross(_beat, ClinicUI.Green);
            _riskFill = ProgressBar("Suspicion", ClinicUI.Amber, 7);
        }

        private static void TimingBar(ScamSession session)
        {
            _cue = TextBlock("", 20, ClinicUI.Print, bold: true, minimum: 26);
            _cue.alignment = TextAnchor.MiddleCenter;
            var track = ClinicUI.Panel("Timing track", _body!, ClinicUI.Rule);
            MinimumHeight(track, 32);
            for (int i = 1; i < 10; i++)
            {
                var tick = ClinicUI.Panel("Tick", track, ClinicUI.SecondaryPrint);
                tick.anchorMin = tick.anchorMax = new Vector2(i * .1f, 0);
                tick.pivot = new Vector2(.5f, 0);
                tick.anchoredPosition = Vector2.zero;
                tick.sizeDelta = new Vector2(1, i == 5 ? 12 : 6);
            }
            var window = ClinicUI.Panel("Timing window", track, ClinicUI.Green);
            float start = (float)(session.Center - session.Width / 2);
            float end = (float)(session.Center + session.Width / 2);
            ClinicUI.Stretch(window, new Vector2(start, 0), new Vector2(end, 1));
            _target = window.GetComponent<Image>();
            _needle = ClinicUI.Panel("Timing needle", track, ClinicUI.Sheet);
            _needle.sizeDelta = new Vector2(7, 42);
            ClinicUI.Stretch(ClinicUI.Panel("Needle core", _needle, ClinicUI.Print),
                new Vector2(.23f, 0), new Vector2(.77f, 1));
        }
    }
}
