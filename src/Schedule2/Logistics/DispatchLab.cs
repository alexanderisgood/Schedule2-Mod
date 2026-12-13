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
using LabDesk = Schedule2.Products.LabStations.LabDesk;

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
        private LabOrder? _viewed;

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
            if (_viewed != null && _labStatus != null) _labStatus.text = LabStations.JobNote(_viewed);
        }

        internal void Close()
        {
            if (_root == null) return;
            _root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(_root.gameObject);
        }

        private void LabAction(Action action)
        {
            if (_root == null || !_root.gameObject.activeInHierarchy || !GameBridge.IsHost) return;
            try
            {
                if (!_selected()) { _back(); return; }
                action();
            }
            catch (Exception error)
            {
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

        internal void ShowJobs(string message = "") => LabAction(() =>
        {
            var desk = LabDesk.Open(_worker, out string reason);
            var page = LabPage(desk?.Name ?? "Lab jobs", message.Length > 0 ? message : desk == null ? "" :
                desk.Free == 0 ? "All station slots assigned" : $"{desk.Free} free station slot{(desk.Free == 1 ? "" : "s")}",
                _back);
            if (desk == null) { Message(page, reason); return; }
            if (desk.Jobs.Count == 0) Message(page, desk.Free == 0 ?
                "Free a station slot on the clipboard to assign a lab job." :
                "Choose a Pill Press or Blotter Station. Leave wages in the locker and supplies on a shelf.");
            for (int i = 0; i < desk.Jobs.Count; ++i)
            {
                var job = desk.Jobs[i];
                Option(page, i, desk.MachineName(job.Station), desk.RecipeName(job),
                    () => ReviewLab(desk, job, true, () => ShowJobs()));
            }
            Control(page, "Assign station", () => LabAction(() => NewLab(desk)), 0, .005f, 1, .113f, Accent)
                .interactable = desk.Free > 0;
        });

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

        private void NewLab(LabDesk desk)
        {
            var job = new LabOrder { Chemist = desk.Worker, Site = desk.Site, Id = Guid.NewGuid().ToString() };
            Pick("1 / 4    Station", desk.Name, "Place an unassigned Pill Press or Blotter Station at this property.",
                desk.Machines(), () => ShowJobs(), (key, back) =>
                {
                    job.Station = key;
                    job.Equipment = desk.Equipment(key);
                    Pick("2 / 4    Supply shelf", desk.MachineName(key), "Place a storage shelf at this property.",
                        desk.Shelves(), back, ChooseRecipe);
                });

            void ChooseRecipe(string source, Action back)
            {
                job.Source = source;
                string empty = job.Equipment == LabRecipe.BlotterStation ?
                    $"Unlock the Blotter Station at {LabProducts.RequiredRank(LabRecipe.Lsd)}." : "No eligible recipes.";
                Pick("3 / 4    Recipe", job.Equipment == LabRecipe.PillPress ? "Stock loose mixes to list them here." :
                    desk.RackName(source), empty, desk.Recipes(job).ToArray(), back, (input, again) =>
                {
                    job.Input = input;
                    Pick("4 / 4    Output shelf", desk.RecipeName(job), "Place a storage shelf at this property.",
                        desk.Shelves(), again, (target, previous) =>
                        {
                            job.Destination = target;
                            ReviewLab(desk, job, false, previous);
                        });
                });
            }
        }

        private void ReviewLab(LabDesk desk, LabOrder job, bool active, Action back)
        {
            var page = LabPage(active ? "Assigned station" : "Review job", desk.Name, back);
            var card = Box(page, "Job", Color.white, 0, .305f, 1, .783f);
            ClinicUI.Round(card.GetComponent<Image>());
            void Line(int n, string caption, string value)
            {
                float y = .983f - n * .244f;
                Label(card, caption, 18, Muted, .045f, y - .218f, .296f, y, true);
                Label(card, DispatchBoard.Clean(value, 64), 21, Ink, .314f, y - .218f, .96f, y, true);
            }
            Line(0, "Station", desk.MachineName(job.Station));
            Line(1, "Recipe", desk.RecipeName(job));
            Line(2, "From", desk.RackName(job.Source));
            Line(3, "To", desk.RackName(job.Destination));
            var hint = Label(page, active ? LabStations.JobNote(job) :
                "Repeats while stocked. Hand-loaded batches stay yours.", 19, Ink, .018f, .197f, .982f, .303f);
            hint.horizontalOverflow = HorizontalWrapMode.Wrap;
            if (active)
            {
                _viewed = job;
                _labStatus = hint;
                Label(page, "Stopping leaves any batch in the machine.", 18, Muted, .018f, .126f, .982f, .198f);
            }
            Control(page, active ? "Stop job" : "Assign Chemist", () => LabAction(() =>
            {
                var current = LabDesk.Open(_worker);
                if (current == null) { ShowJobs(); return; }
                if (active) current.Unassign(job);
                else if (current.Free == 0) { ShowJobs("All station slots assigned"); return; }
                else if (!current.Assign(job))
                { ShowJobs("Equipment or stock changed. Choose again."); return; }
                ShowJobs(active ? "Job stopped" : "Station assigned");
            }), 0, .005f, 1, .116f, active ? Red : Accent);
        }
    }
}
