using System;
using System.Linq;
using Schedule2.Core.Lab;
using Schedule2.Core.Logistics;
using Schedule2.Products;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;
using static Schedule2.Logistics.DispatchUI;
using Choice = Schedule2.Products.LabStations.Choice;
using Schedule2.Core.Market;

namespace Schedule2.Logistics
{
    // Both entry points use the same editor and save the same LabOrder.
    // A reused native panel can change employees between down and up.
    internal sealed class LabJobEditor
    {
        private readonly string _worker;
        private readonly Func<bool> _selected;
        private readonly Action _back;
        private readonly RectTransform _root;
        private readonly bool _clipboard;
        private RectTransform? _page;
        private Text? _labStatus;
        private string? _viewed;
        private string _waiting = "";
        private float _timeout;

        internal LabJobEditor(Transform parent, string worker, Func<bool> selected, Action back, bool clipboard = false)
        {
            _worker = worker;
            _selected = selected;
            _back = back;
            _clipboard = clipboard;
            _root = ClinicUI.Panel("Lab jobs", parent, clipboard ? ClinicUI.Paper : Mist, blocksRaycasts: true);
            if (clipboard)
            {
                _root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                Place(_root, 0, 0, 1, 1);
            }
            else Place(_root, .04f, .02f, .96f, .772f);
        }

        internal void Refresh()
        {
            if (_waiting.Length != 0 && Time.unscaledTime >= _timeout)
            {
                Cancel();
                Failure("No reply. Check the current assignments before retrying.");
            }
            if (GameBridge.IsHost && _viewed != null && _labStatus != null)
                _labStatus.text = LabStations.JobNote(_viewed);
        }

        private void Cancel()
        {
            if (_waiting.Length != 0) LabJobLink.Cancel(_waiting);
            _waiting = "";
        }

        private void Failure(string reason)
        {
            var page = LabPage("Lab jobs", "", _back);
            Message(page, reason);
            Control(page, "Reload jobs", () => ShowJobs(), 0, .005f, 1, .113f, Accent);
        }

        private void Fetch(LabJobRequest request, Action<LabMenu> apply)
        {
            Cancel();
            var transfer = new GroupTransfer();
            request.Worker = _worker;
            _waiting = request.Ticket = transfer.Ticket;
            _timeout = Time.unscaledTime + 8f;
            if (!GameBridge.IsHost) Message(LabPage("Lab jobs", "", _back), "Checking with host…");
            LabJobLink.Send(request, transfer, reply =>
            {
                if (_waiting != transfer.Ticket) return;
                _waiting = "";
                LabAction(() =>
                {
                    if (reply.Error.Length > 0) Failure(reply.Error);
                    else apply(reply);
                });
            });
        }

        internal void Close()
        {
            Cancel();
            if (_root == null) return;
            _root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(_root.gameObject);
        }

        private void LabAction(Action action)
        {
            if (_root == null || !_root.gameObject.activeInHierarchy) return;
            try
            {
                if (!_selected()) { _back(); return; }
                action();
            }
            catch (Exception error)
            {
                Cancel();
                ClinicUI.ReportFailure("Editing Chemist assignments", error);
                var page = LabPage("Lab jobs", "", _back);
                Message(page, "Unable to read this job. Check the Chemist and equipment, then try again.");
            }
        }

        private RectTransform LabPage(string title, string subtitle, Action back)
        {
            if (_page != null)
            {
                _page.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(_page.gameObject);
            }
            _viewed = null;
            _labStatus = null;
            float edge = _clipboard ? .025f : 0;
            var page = _page = Box(_root, "Lab page", Color.clear, edge, edge, 1 - edge, 1 - edge);
            Control(page, "‹ Back", () => LabAction(back), 0, .90f, .26f, .992f, Ink);
            Label(page, title, 26, Ink, .30f, .897f, 1, 1, true);
            Label(page, subtitle, 20, Muted, .008f, .793f, .993f, .892f);
            return page;
        }

        private Color Accent => _clipboard ? ClinicUI.Green : Teal;

        private static void Message(Transform page, string text)
        {
            Label(page, text, 22, Muted, .06f, .25f, .94f, .708f, false, TextAnchor.MiddleCenter)
                .horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private void Option(Transform page, int i, string label, string detail, Action select)
        {
            float top = .783f - i * .164f;
            var b = ClinicUI.ClinicButton("Lab option", page, "", 20, () => LabAction(select), out _, Color.white);
            var r = b.GetComponent<RectTransform>();
            Place(r, 0, top - .15f, 1, top);
            Label(r, label, 24, Ink, .045f, .50f, .89f, .98f, true);
            Label(r, detail, 19, Muted, .045f, .025f, .89f, .51f);
            Label(r, "›", 32, Accent, .90f, .1f, .97f, .9f, true, TextAnchor.MiddleCenter);
        }

        internal void ShowJobs() => LabAction(() => Fetch(new LabJobRequest(), DrawJobs));

        private void DrawJobs(LabMenu desk)
        {
            var page = LabPage(desk.Name, desk.Message.Length > 0 ? desk.Message :
                desk.Free == 0 ? "All station slots assigned" : $"{desk.Free} free station slot{(desk.Free == 1 ? "" : "s")}",
                _back);
            if (desk.Jobs.Length == 0) Message(page, desk.Free == 0 ?
                "Free a station slot on the clipboard to assign a lab job." :
                "Choose a Pill Press or Blotter Station. Leave wages in the locker and supplies on a shelf.");
            for (int i = 0; i < desk.Jobs.Length; ++i)
            {
                var job = desk.Jobs[i];
                Option(page, i, job.Station, job.Recipe,
                    () => ReviewLab(desk, job, new LabJobRequest
                    { Site = desk.Site, Kind = LabActionKind.Stop, StopId = job.Id }, ShowJobs));
            }
            Control(page, "Assign station", () => LabAction(() => NewLab(desk)), 0, .005f, 1, .113f, Accent)
                .interactable = desk.Free > 0;
        }

        private void Pick(string title, string detail, string empty, Choice[] choices, Action back,
            Action<string, Action> select, int pageNumber = 0)
        {
            var page = LabPage(title, detail, back);
            if (choices.Length == 0) { Message(page, empty); return; }
            void Show(int n) => Pick(title, detail, empty, choices, back, select, n);
            int i = 0;
            foreach (var row in choices.Skip(pageNumber * 4).Take(4))
                Option(page, i++, row.Name, row.Detail, () => select(row.Id, () => Show(pageNumber)));
            if (choices.Length <= 4) return;
            Control(page, "Previous", () => LabAction(() => Show(pageNumber - 1)), 0, 0, .36f, .10f, Accent)
                .interactable = pageNumber > 0;
            Control(page, "Next", () => LabAction(() => Show(pageNumber + 1)), .64f, 0, 1, .10f, Accent)
                .interactable = (pageNumber + 1) * 4 < choices.Length;
            Label(page, $"{pageNumber + 1} / {(choices.Length + 3) / 4}", 20, Ink, .37f, 0, .63f, .10f,
                true, TextAnchor.MiddleCenter);
        }

        private void NewLab(LabMenu desk)
        {
            var job = new LabMenu.Card();
            var request = new LabJobRequest { Site = desk.Site, Kind = LabActionKind.Assign };
            Pick("1 / 4    Station", desk.Name, "Place an unassigned Pill Press or Blotter Station at this property.",
                desk.Stations, ShowJobs, (key, back) =>
                {
                    request.Station = key;
                    job.Station = desk.Stations.First(c => c.Id == key).Name;
                    Pick("2 / 4    Supply shelf", job.Station, "Place a storage shelf at this property.",
                        desk.Shelves, back, ChooseRecipe);
                });

            void ChooseRecipe(string source, Action back)
            {
                request.Source = source;
                job.From = desk.Shelves.First(c => c.Id == source).Name;
                Fetch(new LabJobRequest { Kind = LabActionKind.Recipes, Site = desk.Site,
                    Station = request.Station, Source = source }, options =>
                {
                    string empty = options.Equipment == LabRecipe.BlotterStation ?
                        $"Unlock the Blotter Station at {LabProducts.RequiredRank(LabRecipe.Lsd)}." : "No eligible recipes.";
                    Pick("3 / 4    Recipe", options.Equipment == LabRecipe.PillPress ?
                        "Stock loose mixes to list them here." : job.From, empty, options.Recipes, back, (input, again) =>
                    {
                        request.Input = input;
                        job.Recipe = options.Recipes.First(c => c.Id == input).Name;
                        Pick("4 / 4    Output shelf", job.Recipe, "Place a storage shelf at this property.",
                            desk.Shelves, again, (target, previous) =>
                            {
                                request.Destination = target;
                                job.To = desk.Shelves.First(c => c.Id == target).Name;
                                ReviewLab(desk, job, request, previous);
                            });
                    });
                });
            }
        }

        private void ReviewLab(LabMenu desk, LabMenu.Card job, LabJobRequest request, Action back)
        {
            bool active = request.Kind == LabActionKind.Stop;
            var page = LabPage(active ? "Assigned station" : "Review job", desk.Name, back);
            var card = Box(page, "Job", Color.white, 0, .305f, 1, .783f);
            ClinicUI.Round(card.GetComponent<Image>());
            void Line(int n, string caption, string value)
            {
                float y = .983f - n * .244f;
                Label(card, caption, 18, Muted, .045f, y - .218f, .296f, y, true);
                Label(card, DispatchBoard.Clean(value, 64), 21, Ink, .314f, y - .218f, .96f, y, true);
            }
            Line(0, "Station", job.Station);
            Line(1, "Recipe", job.Recipe);
            Line(2, "From", job.From);
            Line(3, "To", job.To);
            var hint = Label(page, active ? job.Note :
                "Repeats while stocked. Hand-loaded batches stay yours.", 19, Ink, .018f, .197f, .982f, .303f);
            hint.horizontalOverflow = HorizontalWrapMode.Wrap;
            if (active)
            {
                _viewed = job.Id;
                _labStatus = hint;
                Label(page, "Stopping leaves any batch in the machine.", 18, Muted, .018f, .126f, .982f, .198f);
            }
            Control(page, active ? "Stop job" : "Assign Chemist",
                () => LabAction(() => Fetch(request, DrawJobs)), 0, .005f, 1, .116f, active ? Red : Accent);
        }
    }
}
