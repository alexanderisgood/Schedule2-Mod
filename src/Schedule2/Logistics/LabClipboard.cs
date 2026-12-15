using System.Linq;
using Schedule2.Core.Lab;
using Schedule2.Products;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;
using static Schedule2.Logistics.DispatchUI;

namespace Schedule2.Logistics
{
    // The native station list only accepts machines with vanilla behaviours.
    // Keep it and the locker intact. Lab jobs share their slot budget but
    // never put a furniture prefab into the game's station list.
    internal sealed class LabClipboard
    {
        private const string PanelType = "ScheduleOne.UI.Management.ChemistConfigPanel";
        private readonly Component _management, _loaded;
        private readonly RectTransform _panel, _stations;
        private string? _worker;
        private Button? _entry;
        private Text? _detail;
        private LabJobEditor? _editor;

        private LabClipboard(Component management, Component loaded, RectTransform panel, RectTransform stations)
        {
            _management = management;
            _loaded = loaded;
            _panel = panel;
            _stations = stations;
        }

        internal static LabClipboard? Find(Component management, Component loaded)
        {
            if (GameBridge.GetNativeComponent(loaded.gameObject, PanelType) is not Component chemist ||
                chemist == null || GameBridge.GetMember(chemist, "StationsUI") is not Component stations ||
                stations == null || stations.GetComponent<RectTransform>() is not { } field ||
                chemist.GetComponent<RectTransform>() is not { } panel) return null;
            return new LabClipboard(management, loaded, panel, field);
        }

        private string? Selection()
        {
            if (!DispatchModule.Ready || _management == null || _loaded == null ||
                _panel == null || !_panel.gameObject.activeInHierarchy || _stations == null ||
                GameBridge.GetMember(_management, "loadedPanel") as Component != _loaded) return null;
            var selected = DispatchNative.Members(_management, "Configurables").Take(2).ToArray();
            return selected.Length == 1 ? DispatchClipboard.EmployeeId(selected[0], LabStations.ChemistType) : null;
        }

        internal void Refresh()
        {
            var id = Selection();
            if (_worker != id || _entry == null)
            {
                Clear();
                if (id == null) return;
                _worker = id;
                Bind(id);
            }
            _editor?.Refresh();
            if (id == null || _detail == null) return;
            var jobs = GameBridge.IsHost ? LabSaveData.Orders : null;
            int presses = jobs?.Count(o => o.Chemist == id && o.Equipment == LabRecipe.PillPress) ?? 0;
            int blotters = jobs?.Count(o => o.Chemist == id && o.Equipment == LabRecipe.BlotterStation) ?? 0;
            _detail.text = presses + blotters == 0 ? "Pill Press · Blotter Station" :
                presses == 0 ? $"Blotter Station ×{blotters}" : blotters == 0 ? $"Pill Press ×{presses}" :
                $"Pill Press ×{presses} · Blotter Station ×{blotters}";
        }

        private void Bind(string id)
        {
            // Do not replace the native Add button. Join a vertical list when
            // present, or use the footer on fixed-position clipboard layouts.
            var parent = _stations.parent;
            var list = parent == null ? null : parent.GetComponent<VerticalLayoutGroup>();
            _entry = ClinicUI.ClinicButton("Chemist lab jobs", list != null ? list.transform : _panel, "", 20,
                () => Open(id), out _, ClinicUI.Green);
            var row = _entry.GetComponent<RectTransform>();
            var layout = row.gameObject.AddComponent<LayoutElement>();
            if (list != null)
            {
                row.SetSiblingIndex(_stations.GetSiblingIndex() + 1);
                layout.minHeight = 38;
                layout.preferredHeight = 54;
                layout.flexibleWidth = 1;
                row.sizeDelta = new Vector2(_stations.rect.width, layout.preferredHeight);
            }
            else
            {
                layout.ignoreLayout = true;
                Place(row, .025f, .025f, .975f, .158f);
            }
            Label(row, "Lab jobs", 21, Color.white, .045f, .46f, .89f, .98f, true);
            _detail = Label(row, "", 17, ClinicUI.Mint, .045f, .035f, .89f, .46f);
            Label(row, "›", 28, Color.white, .91f, .03f, .99f, .97f, true, TextAnchor.MiddleCenter);
        }

        private void Open(string id)
        {
            bool Current() => _worker == id && Selection() == id;
            if (_editor != null || !Current()) return;
            _editor = new LabJobEditor(_panel, id, Current, () => { CloseEditor(); Refresh(); }, clipboard: true);
            _editor.ShowJobs();
        }

        private void CloseEditor()
        {
            _editor?.Close();
            _editor = null;
        }

        internal void Clear()
        {
            CloseEditor();
            _worker = null;
            _detail = null;
            if (_entry == null) return;
            _entry.gameObject.SetActive(false);
            Object.Destroy(_entry.gameObject);
            _entry = null;
        }
    }
}
