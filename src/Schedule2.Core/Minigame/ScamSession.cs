using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Clinic;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Minigame
{
    public enum ScamPhase { Intake, Diagnostic, Exam, ScriptPad, Forgery, Finished }
    public enum VisitMove { Submit, Answer, Steady, Wince, Accept, Alter, Stamp, Timeout, Leave }

    public struct VisitInput
    {
        public VisitMove Move { get; set; }
        public double Elapsed { get; set; }
        public int Choice { get; set; }
    }

    public sealed class ScamAnswer
    {
        public ScamAnswer(string label, int suspicionDelta)
        {
            Label = label;
            SuspicionDelta = suspicionDelta;
        }

        public string Label { get; }
        public int SuspicionDelta { get; }
    }

    public sealed class ScamQuestion
    {
        public ScamQuestion(string prompt, params ScamAnswer[] answers)
        {
            Prompt = prompt;
            Answers = answers;
        }

        public string Prompt { get; }
        public IReadOnlyList<ScamAnswer> Answers { get; }
    }

    public sealed class ScamSession
    {
        private readonly Random _random;
        private readonly double _difficulty;
        private readonly List<ScamQuestion> _questions;
        private int _questionIndex;
        private int _feints;
        private int _cue;
        private int _realCue;
        private double _elapsed;

        public ScamSession(OpioidTier tier, AilmentCoverStory story, string outfit,
            int suspicion, int corruptibility, double difficulty, Random random)
        {
            if (!OpioidEconomyRules.IsClinicScammable(tier))
                throw new ArgumentOutOfRangeException(nameof(tier));
            _random = random;
            _difficulty = Math.Clamp(difficulty, 0.5, 2);
            Tier = tier;
            Story = story;
            Outfit = outfit;
            Suspicion = Math.Clamp(suspicion, 0, 100);
            Side = random.Next(2) == 0 ? "left" : "right";
            Since = random.Next(2) == 0 ? "yesterday" : "two days ago";
            _questions = GenerateQuestions(corruptibility);
            Phase = ScamPhase.Intake;
        }

        public OpioidTier Tier { get; }
        public AilmentCoverStory Story { get; }
        public string Outfit { get; }
        public string Side { get; }
        public string Since { get; }
        public int Suspicion { get; private set; }
        public ScamPhase Phase { get; private set; }
        public ClinicOutcome? Outcome { get; private set; }
        public int QuestionNumber => _questionIndex + 1;
        public int QuestionCount => _questions.Count;
        public ScamQuestion Question => _questions[_questionIndex];
        public int ExamCue => _cue;
        public bool FlinchedDuringFeint { get; private set; }
        public bool IsFeint => Phase == ScamPhase.Exam && _cue != _realCue;
        public double Center { get; private set; }
        public double Width { get; private set; }
        public int Pulse => 66 + Suspicion / 2;
        public bool HasSteadiedBreathing { get; private set; }
        // Only joining players subscribe. The host replays inputs using its original
        // seed and settings instead of accepting a proposed outcome or item count.
        public event Action<VisitInput>? Input;
        private void Record(VisitMove move, int choice = 0) =>
            Input?.Invoke(new VisitInput { Move = move, Elapsed = _elapsed, Choice = choice });
        public bool CanSteadyBreathing => Phase == ScamPhase.Diagnostic && !HasSteadiedBreathing &&
            Suspicion > 0 && SecondsLeft > 2.5;

        public double SecondsLeft => Math.Max(0, (10 - 2 * ((int)Tier - 1)) - _elapsed);
        public double Cursor => Math.Min(1, _elapsed * _difficulty / 2.2);

        public void SubmitIntake()
        {
            if (Phase != ScamPhase.Intake) return;
            Record(VisitMove.Submit);
            if (Suspicion >= 100) Finish(ClinicOutcome.Busted);
            else
            {
                _elapsed = 0;
                Phase = ScamPhase.Diagnostic;
            }
        }

        public void Tick(double deltaSeconds)
        {
            _elapsed += Math.Max(0, deltaSeconds);
            if (Phase == ScamPhase.Diagnostic && SecondsLeft == 0) Answer(-1);
            else if ((Phase == ScamPhase.Exam || Phase == ScamPhase.Forgery) && Cursor >= 1)
            {
                Record(VisitMove.Timeout);
                if (Phase == ScamPhase.Exam) ResolveExam(false);
                else Finish(ClinicOutcome.ForgeryCaught);
            }
        }

        public void Answer(int index)
        {
            if (Phase != ScamPhase.Diagnostic) return;
            Record(index == -1 ? VisitMove.Timeout : VisitMove.Answer, index);
            int delta = index >= 0 && index < Question.Answers.Count ? Question.Answers[index].SuspicionDelta : 20;
            if (ChangeSuspicion(delta)) return;
            _elapsed = 0;
            _questionIndex++;
            if (_questionIndex < _questions.Count) return;
            Phase = ScamPhase.Exam;
            _feints = ReflexBluffLogic.FeintCount(Tier, _random);
            _realCue = _random.Next(_feints + 1);
            StartExamCue();
        }

        public void SteadyBreathing()
        {
            if (!CanSteadyBreathing) return;
            Record(VisitMove.Steady);
            HasSteadiedBreathing = true;
            _elapsed += 2.5;
            ChangeSuspicion(-15);
        }

        public void Wince()
        {
            if (Phase != ScamPhase.Exam) return;
            Record(VisitMove.Wince);
            ResolveExam(true);
        }

        public void TakeStandard()
        {
            if (Phase != ScamPhase.ScriptPad) return;
            Record(VisitMove.Accept);
            Finish(ClinicOutcome.Standard);
        }

        public void StartForgery()
        {
            if (Phase != ScamPhase.ScriptPad) return;
            Record(VisitMove.Alter);
            Phase = ScamPhase.Forgery;
            _elapsed = 0;
            Center = NextCenter();
            Width = ScriptForgeryLogic.WindowWidth(Suspicion, Tier);
        }

        public void Stamp()
        {
            if (Phase != ScamPhase.Forgery) return;
            Record(VisitMove.Stamp);
            Finish(ReflexBluffLogic.Hit(Cursor, Center, Width) ? ClinicOutcome.Bumped : ClinicOutcome.ForgeryCaught);
        }

        public void Leave()
        {
            if (Phase == ScamPhase.Finished) return;
            Record(VisitMove.Leave);
            Finish(Phase == ScamPhase.Forgery ? ClinicOutcome.ForgeryCaught : ClinicOutcome.WalkedOut);
        }

        public bool Replay(IReadOnlyList<VisitInput> inputs)
        {
            if (inputs.Count is < 1 or > 24 || Phase != ScamPhase.Intake) return false;
            foreach (var input in inputs)
            {
                if (Phase == ScamPhase.Finished || double.IsNaN(input.Elapsed) ||
                    input.Elapsed < _elapsed - .00001 || input.Elapsed > 600) return false;
                var before = (Phase, _questionIndex, _cue);
                Tick(input.Elapsed - _elapsed);
                if (before != (Phase, _questionIndex, _cue))
                {
                    if (input.Move != VisitMove.Timeout) return false;
                    continue;
                }
                switch (input.Move)
                {
                    case VisitMove.Submit when Phase == ScamPhase.Intake: SubmitIntake(); break;
                    case VisitMove.Answer when Phase == ScamPhase.Diagnostic &&
                        input.Choice >= 0 && input.Choice < Question.Answers.Count: Answer(input.Choice); break;
                    case VisitMove.Steady when CanSteadyBreathing: SteadyBreathing(); break;
                    case VisitMove.Wince when Phase == ScamPhase.Exam: Wince(); break;
                    case VisitMove.Accept when Phase == ScamPhase.ScriptPad: TakeStandard(); break;
                    case VisitMove.Alter when Phase == ScamPhase.ScriptPad: StartForgery(); break;
                    case VisitMove.Stamp when Phase == ScamPhase.Forgery: Stamp(); break;
                    case VisitMove.Leave: Leave(); break;
                    default: return false;
                }
            }
            return Phase == ScamPhase.Finished;
        }

        private void StartExamCue()
        {
            _elapsed = 0;
            Center = NextCenter();
            Width = ReflexBluffLogic.WindowWidth(Tier);
        }

        private void ResolveExam(bool pressed)
        {
            FlinchedDuringFeint = IsFeint && pressed;
            int delta = IsFeint
                ? (pressed ? 40 : 0)
                : (pressed && ReflexBluffLogic.Hit(Cursor, Center, Width) ? -5 : 20);
            if (ChangeSuspicion(delta)) return;
            _cue++;
            if (_cue > _feints) Phase = ScamPhase.ScriptPad;
            else StartExamCue();
        }

        private double NextCenter() => 0.34 + 0.38 * _random.NextDouble();

        private bool ChangeSuspicion(int delta)
        {
            int scaled = delta > 0 ? (int)Math.Round(delta * _difficulty) : delta;
            Suspicion = Math.Clamp(Suspicion + scaled, 0, 100);
            if (Suspicion < 100) return false;
            Finish(ClinicOutcome.Busted);
            return true;
        }

        private void Finish(ClinicOutcome outcome)
        {
            Phase = ScamPhase.Finished;
            Outcome = outcome;
        }

        private List<ScamQuestion> GenerateQuestions(int corruptibility)
        {
            string wrongSide = Side == "left" ? "right" : "left";
            string wrongSince = Since == "yesterday" ? "two days ago" : "yesterday";
            var prompts = new[]
            {
                Card($"I've got your {wrongSide} side on the intake sheet. That the one?", $"No, my {Side}.", $"Yeah, my {wrongSide}.", 35),
                Card($"You said this started {wrongSince}?", $"It started {Since}.", $"Yeah, {wrongSince}.", 35),
                Card("What have you had to skip because of it?", Story.MissingActivity, "Nothing. I went anyway.", 20),
                Card("You keep eyeing that locked cabinet. Need something?", "Just here to get checked out.", "Whatever you've got in there.", corruptibility >= 70 ? -5 : 40),
                Card("Which box did you tick up front?", Story.Name, "Whatever gets me seen faster.", 20)
            };
            // Every run has both sorts of bait. Higher tiers add the remaining intake details.
            var required = new[] { prompts[0], prompts[3], prompts[2] };
            return required.Concat(prompts.Where(question => !required.Contains(question)).Take((int)Tier - 1))
                .OrderBy(_ => _random.Next()).ToList();
        }

        private ScamQuestion Card(string text, string steady, string bait, int penalty)
        {
            var a = new ScamAnswer(steady, -5);
            var b = new ScamAnswer(bait, penalty);
            return _random.Next(2) == 0 ? new ScamQuestion(text, a, b) : new ScamQuestion(text, b, a);
        }
    }
}
