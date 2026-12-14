using System.Collections.Generic;
using S1API.Entities;
using S1API.Interaction;
using UnityEngine;

namespace Schedule2.Clinic
{
    internal sealed partial class ClinicBuilding
    {
        private const float DoorPlane = -2.855f;
        private const float PanelWidth = 1.16f;
        private const float DoorTravel = 1.115f;
        private const string OpenEntrance = "Open clinic doors";
        private readonly List<InteractionPrompt> _entrancePrompts = new List<InteractionPrompt>(2);
        private readonly List<Transform> _entrancePanels = new List<Transform>(2);
        private bool _opening;
        private float _slide;
        private float _closeAt;

        private void BuildEntranceDoors(Material? steel, Material? cream)
        {
            Material? enamel = Finish("Storefront teal", 0.14f, 0.44f, 0.48f);
            Material? frost = Finish("Etched door glass", 0.61f, 0.77f, 0.79f, 0.24f);
            Box("Sliding door track", 0, 2.244f, DoorPlane, 4.60f, 0.15f, 0.14f, enamel, solid: false);
            Box("Track shadow", 0, 2.168f, DoorPlane, 4.58f, 0.018f, 0.085f, steel, solid: false);

            foreach (int side in new[] { -1, 1 })
            {
                var panel = new GameObject(side < 0 ? "Left clinic door" : "Right clinic door");
                var leaf = panel.transform;
                leaf.SetParent(_root, false);
                leaf.localPosition = new Vector3(side * PanelWidth / 2, 1.10f, DoorPlane);
                panel.AddComponent<BoxCollider>().size = new Vector3(PanelWidth, 2.12f, 0.078f);
                _entrancePanels.Add(leaf);

                // The whole moving leaf is one interaction target, including its push bars.
                ChildTrim(panel, "Frosted pane", new Vector3(0, 0.11f, 0), new Vector3(1.045f, 1.79f, 0.033f), frost);
                foreach (int edge in new[] { -1, 1 })
                {
                    ChildTrim(panel, "Enamel stile", new Vector3(edge * 0.546f, 0, 0),
                        new Vector3(0.068f, 2.12f, 0.078f), enamel);
                    ChildTrim(panel, "Push bar", new Vector3(0, -0.06f, edge * 0.049f),
                        new Vector3(1.045f, 0.065f, 0.053f), cream);
                    ChildTrim(panel, "Safety stripe", new Vector3(0, 0.29f, edge * 0.018f),
                        new Vector3(1.045f, 0.037f, 0.005f), cream);
                }
                ChildTrim(panel, "Upper rail", new Vector3(0, 1.023f, 0), new Vector3(1.04f, 0.074f, 0.075f), enamel);
                ChildTrim(panel, "Kick panel", new Vector3(0, -0.912f, 0), new Vector3(1.04f, 0.296f, 0.073f), enamel);
                ChildTrim(panel, "Meeting strip", new Vector3(-side * 0.571f, 0, 0),
                    new Vector3(0.018f, 2.12f, 0.081f), steel);
                _entrancePrompts.Add(InteractionPrompt.CreateBuilder(panel).WithMessage(OpenEntrance)
                    .WithRange(2.6f).WithPriority(5).OnInteractionStarted(ToggleEntrance).Build());
            }
        }

        private void ToggleEntrance()
        {
            _opening = !_opening;
            _closeAt = Time.time + 4f;
            foreach (var prompt in _entrancePrompts)
                prompt.SetMessage(_opening ? "Close clinic doors" : OpenEntrance);
        }

        internal void TickEntranceDoors()
        {
            if (!_opening && _slide == 0) return;
            if (_opening && Time.time >= _closeAt && !EntranceOccupied())
                ToggleEntrance();
            else if (!_opening && EntranceOccupied())
                ToggleEntrance();

            float target = _opening ? DoorTravel : 0;
            if (_slide == target) return;
            _slide = Mathf.MoveTowards(_slide, target, 2.45f * Time.deltaTime);
            for (int i = 0; i < _entrancePanels.Count; i++)
            {
                float side = i == 0 ? -1 : 1;
                _entrancePanels[i].localPosition = new Vector3(side * (PanelWidth / 2 + _slide), 1.10f, DoorPlane);
            }
        }

        private bool EntranceOccupied()
        {
            foreach (var player in Player.All)
            {
                Vector3 position = _root.InverseTransformPoint(player.Position);
                if (Mathf.Abs(position.x) < 1.58f && Mathf.Abs(position.z - DoorPlane) < 0.86f &&
                    Mathf.Abs(position.y) < 2.45f) return true;
            }
            return false;
        }
    }
}
