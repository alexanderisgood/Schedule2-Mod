using System;
using S1API.Cutscenes;
using Schedule2.Core.Lab;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Products
{
    internal sealed partial class PressLever
    {
        private static readonly Color Green = new Color32(120, 235, 122, 255);
        private static readonly Color Ink = new Color32(20, 20, 22, 223);
        private bool _keyboard;
        private PressMachine? _machine;
        private IDisposable? _view;
        private Text _action = null!;
        private RectTransform _needle = null!;
        private string _pull = "";
        private string? _hint;
        private (float Pressure, float Travel, PressPhase Phase, bool InGreen)? _shown;

        private void Focus(GameObject station)
        {
            // FurnitureVisual is the same local model on the owner and observers.
            // It includes the footprint offset. Never move the network object.
            var model = station.transform.Find("FurnitureVisual");
            if (model != null)
            {
                try { _machine = new PressMachine(model); }
                catch (Exception error) { ClinicUI.ReportFailure("Fitting the press handle", error); }
                try
                {
                    if (_machine != null && Camera.main is { } camera && camera != null &&
                        Frame(model, camera)) return;
                }
                catch (Exception error) { ClinicUI.ReportFailure("Framing the press", error); }
            }
            // The compact pressure strip also works from the player's viewpoint.
            _modal = GameBridge.SetModalUI(Modal, true);
            if (!_modal) throw new InvalidOperationException("Player camera is unavailable.");
        }

        private bool Frame(Transform model, Camera camera)
        {
            var from = camera.transform.position;
            var rotation = camera.transform.rotation;
            var eye = model.TransformPoint(PressMachine.Eye);
            var look = Quaternion.LookRotation(model.TransformPoint(PressMachine.Focus) - eye, model.up);
            // Use the local native camera lifecycle to suppress the hotbar and
            // return to the player's view. Never stop another mod's camera.
            var shot = new CutsceneBuilder("schedule2:press")
                .WithName("Pill Press").WithDuration(PressStroke.Timeout + 1)
                .WithInitialCamera(from, rotation).WithFov(PressMachine.FieldOfView)
                .WithCameraUpdate(frame =>
                {
                    if (frame.Elapsed >= .26f)
                    {
                        frame.Camera.SetPositionAndRotation(eye, look);
                        return;
                    }
                    float ease = Mathf.SmoothStep(0, 1, frame.Elapsed / .26f);
                    frame.Camera.SetPositionAndRotation(Vector3.Lerp(from, eye, ease),
                        Quaternion.Slerp(rotation, look, ease));
                })
                .OnEnded(_ => { if (_current == this) _cancel = true; }).Build();
            if (shot.Play())
            {
                _view = shot;
                return true;
            }
            shot.Dispose();
            _cancel = false;
            return false;
        }

        private void Build(string product)
        {
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1800;
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            // Leave the entire work surface open. No duplicate machine or
            // modal card. The scale mirrors the needle on the real machine.
            var rail = Strip("Pressure", _root.transform, 0, 145, 328, 12, Ink);
            rail.anchorMin = rail.anchorMax = new Vector2(.5f, 0);
            const float width = 320;
            Strip("Track", rail, 0, 0, width, 4, new Color32(159, 159, 155, 255));
            Strip("Quick cycle", rail, width * ((PressStroke.GreenStart + PressStroke.GreenEnd) / 2 - .5f),
                0, width * (PressStroke.GreenEnd - PressStroke.GreenStart), 8, Green);
            _needle = Strip("Needle", rail, -width / 2, 0, 8, 24, Ink);
            Strip("Edge", _needle, 0, 0, 4, 20, Color.white);
            _pull = _keyboard ? "Hold left mouse to pull" : "Hold Confirm to pull";
            _action = Caption(rail, "", 0, 33, 440, 22);
            Caption(rail, product, 0, -30, 430, 18);
            var cancel = Caption(_root.transform, _keyboard ? "Esc    Cancel" : "Back    Cancel", 0, 0, 180, 19);
            cancel.rectTransform.anchorMin = cancel.rectTransform.anchorMax = Vector2.zero;
            cancel.rectTransform.anchoredPosition = new Vector2(114, 55);
        }

        private void Draw()
        {
            // The pointer stays put during the return, but the ram keeps moving.
            // Entering Returning can also trigger a strike at unchanged pressure.
            var state = (_stroke.Pressure, _stroke.Travel, _stroke.Phase, _stroke.InGreen);
            if (_shown is { } previous && previous == state) return;
            if (_machine != null)
            {
                try { _machine.Move(_stroke); }
                catch (Exception error)
                {
                    ClinicUI.ReportFailure("Moving the press handle", error);
                    _machine.Dispose();
                    _machine = null;
                }
            }
            if (_shown?.Pressure != state.Pressure)
                _needle.anchoredPosition = new Vector2(320 * (state.Pressure - .5f), 0);
            if (_shown?.InGreen != state.InGreen) _action.color = state.InGreen ? Green : Color.white;
            string hint = state.Phase switch
            {
                PressPhase.AwaitRelease => _keyboard ? "Release left mouse" : "Release Confirm",
                PressPhase.Ready => _pull,
                PressPhase.Returning => state.InGreen ? "Perfect!   45 min" : "Pressed   60 min",
                _ when state.InGreen => "Release now!",
                _ when state.Pressure > PressStroke.GreenEnd => _keyboard ? "Drag up or release for 60 min" : "Release for 60 min",
                _ => "Release in green for 45 min"
            };
            if (_hint != hint) _action.text = _hint = hint;
            _shown = state;
        }

        private static RectTransform Strip(string name, Transform parent, float x, float y,
            float width, float height, Color color)
        {
            var rect = ClinicUI.Panel(name, parent, color);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        private static Text Caption(Transform parent, string text, float x, float y, float width, int size)
        {
            var label = ClinicUI.Label("Press hint", parent, text, size, Color.white, TextAnchor.MiddleCenter);
            label.supportRichText = false;
            label.fontStyle = FontStyle.Bold;
            label.rectTransform.sizeDelta = new Vector2(width, size + 10);
            label.rectTransform.anchoredPosition = new Vector2(x, y);
            ClinicUI.Fit(label, 14);
            try { OutlineText(label); }
            catch (Exception error) { ClinicUI.ReportFailure("Outlining press hints", error); }
            return label;
        }

        private static void OutlineText(Text label)
        {
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            outline.effectColor = Ink;
        }
    }
}
