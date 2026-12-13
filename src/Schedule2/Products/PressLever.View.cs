using S1API.Input;
using Schedule2.Core.Lab;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Schedule2.Products
{
    internal sealed partial class PressLever
    {
        private static readonly Color Ink = new Color32(18, 29, 35, 255);
        private static readonly Color Steel = new Color32(75, 102, 113, 255);
        private static readonly Color Chrome = new Color32(188, 213, 216, 255);
        private static readonly Color Gold = new Color32(255, 187, 74, 255);
        private static readonly Color Green = new Color32(114, 236, 151, 255);
        private const float GaugeBase = 37, GaugeHeight = 110, GaugeX = 266;
        private static readonly Vector2 Axle = new(88, 128);
        private readonly RectTransform[] _tablets = new RectTransform[3];
        private RectTransform _arm = null!, _rod = null!, _ram = null!, _pin = null!, _plate = null!;
        private RectTransform _fill = null!, _pointer = null!;
        private Text _pressure = null!, _prompt = null!, _hint = null!;
        private string _key = "Interact";
        private int _percent = -1;
        private float _tabletHeight = 10;

        private void Build(string productName)
        {
            // No raycaster, cursor changes or modal camera registration. Leave the
            // station, reticle and native hotbar visible while the lever moves.
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            bool keyboard = Controls.GetCurrentInputDeviceIsKeyboardMouse();
            if (keyboard) _key = "Interact (E)";
            var card = Part(_root.transform, "Pill press", 0, 0, 360, 344, Ink, round: true);
            card.anchorMin = card.anchorMax = new Vector2(.97f, .52f);
            card.pivot = new Vector2(1, .5f);
            card.anchoredPosition = Vector2.zero;
            var shadow = card.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(3, -5);
            shadow.effectColor = new Color(0, 0, 0, .35f);
            Label(card, "PILL PRESS", 20, 316, 170, 18, Gold, TextAnchor.MiddleLeft);
            Label(card, keyboard ? "Esc   Cancel" : "Back   Cancel", 208, 316, 132, 15, Chrome, TextAnchor.MiddleRight);
            Label(card, productName, 20, 282, 320, 24, ClinicUI.Sheet, TextAnchor.MiddleLeft);
            var machine = Part(card, "Press", 180, 163, 328, 182, new Color32(33, 52, 61, 255), round: true);
            BuildMachine(machine);
            BuildGauge(machine);
            _prompt = Label(card, "", 12, 49, 336, 22, ClinicUI.Sheet);
            _hint = Label(card, "", 12, 22, 336, 16, Chrome);
        }

        private void BuildMachine(RectTransform panel)
        {
            foreach (float x in new[] { 33f, 149f })
            {
                Part(panel, "Column", x, 86, 15, 132, Steel);
                Part(panel, "Highlight", x - 3, 86, 4, 132, Chrome);
                Part(panel, "Foot", x, 10, 28, 10, Ink, true);
            }
            Part(panel, "Base", 91, 22, 164, 20, Steel, true);
            _plate = Part(panel, "Plate", 91, 34, 97, 9, Chrome);
            for (int i = 0; i < _tablets.Length; i++)
            {
                var tablet = Part(_plate, "Tablet", 29.5f + 19 * i, 9, 16, 10, Gold, true);
                tablet.pivot = new Vector2(.5f, 0);
                _tablets[i] = tablet;
            }
            Part(panel, "Housing", 91, 134, 164, 40, Steel, true);
            Part(panel, "Ridge", 91, 148, 152, 3, Chrome);
            foreach (float x in new[] { 33f, 149f })
                Part(panel, "Bolt", x, 134, 11, 11, Ink, true);
            _ram = Part(panel, "Plunger", 91, 99, 0, 0, Color.clear);
            Part(_ram, "Shaft", 0, -9, 22, 25, Chrome);
            Part(_ram, "Shading", 7, -9, 4, 25, Steel);
            Part(_ram, "Shoe", 0, -20, 64, 13, Steel, true);
            Part(_ram, "Face", 0, -25, 62, 4, Chrome);

            _arm = Part(panel, "Lever", Axle.x, Axle.y, 111, 11, Chrome);
            _arm.pivot = new Vector2(0, .5f);
            Part(_arm, "Grip", 102, 5.5f, 37, 19, Gold, true);
            Part(_arm, "Grip shine", 102, 10, 26, 3, ClinicUI.Sheet);
            Part(panel, "Hub", Axle.x, Axle.y, 24, 24, Ink, true);
            Part(panel, "Axle", Axle.x, Axle.y, 14, 14, Chrome, true);
            _rod = Part(panel, "Link", 0, 0, 45, 10, Gold);
            _rod.pivot = new Vector2(0, .5f);
            Part(_rod, "Lower pin", 0, 5, 13, 13, Ink, true);
            _pin = Part(panel, "Crank pin", 0, 0, 15, 15, Ink, true);
            Part(_pin, "Cap", 7.5f, 7.5f, 8, 8, Gold, true);
        }

        private void BuildGauge(RectTransform panel)
        {
            Part(panel, "Divider", 210, 91, 2, 154, Steel);
            Label(panel, "Pressure", 214, 165, 104, 16, Chrome);
            Part(panel, "Channel", GaugeX, GaugeBase + GaugeHeight / 2, 28, GaugeHeight + 6, Ink, true);
            _fill = Part(panel, "Pressure", GaugeX, GaugeBase, 22, 0, Gold);
            _fill.pivot = new Vector2(.5f, 0);
            const float mid = (PressStroke.GreenStart + PressStroke.GreenEnd) / 2;
            Part(panel, "Precision", GaugeX, GaugeBase + GaugeHeight * mid, 32,
                GaugeHeight * (PressStroke.GreenEnd - PressStroke.GreenStart), Green, true);
            for (int i = 0; i <= 10; i++)
                Part(panel, "Tick", GaugeX + 27, GaugeBase + GaugeHeight * i / 10, i % 5 == 0 ? 15 : 8, 2, Chrome);
            _pointer = Part(panel, "Indicator", GaugeX, GaugeBase, 44, 7, Ink);
            Part(_pointer, "Needle", 22, 3.5f, 41, 3, Color.white);
            _pressure = Label(panel, "", 214, 18, 104, 19, ClinicUI.Sheet);
        }

        private void Draw()
        {
            // A pin on the lever drives a fixed-length link. Constrain its lower
            // end to the vertical slide so the joints stay together at every angle.
            float angle = Mathf.Lerp(21, -36, _stroke.Travel);
            float radians = angle * Mathf.Deg2Rad;
            _arm.localRotation = Quaternion.Euler(0, 0, angle);
            var pin = Axle + new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * 26;
            _pin.anchoredPosition = pin;
            float dx = pin.x - 91;
            float dy = Mathf.Sqrt(45 * 45 - dx * dx);
            _ram.anchoredPosition = _rod.anchoredPosition = new Vector2(91, pin.y - dy);
            _rod.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
            // The plate yields slightly on contact. The tablets keep their new
            // profile when the plunger lifts away.
            float gap = _ram.anchoredPosition.y - 27 - 38.5f;
            float give = Mathf.Max(0, 10 - gap) * .25f;
            _plate.anchoredPosition = new Vector2(91, 34 - give);
            _tabletHeight = Mathf.Clamp(gap + give, 5, _tabletHeight);
            foreach (var tablet in _tablets) tablet.sizeDelta = new Vector2(16, _tabletHeight);

            float height = GaugeHeight * _stroke.Pressure;
            _fill.sizeDelta = new Vector2(22, height);
            _pointer.anchoredPosition = new Vector2(GaugeX, GaugeBase + height);
            int percent = Mathf.RoundToInt(_stroke.Pressure * 100);
            if (percent != _percent)
            {
                _percent = percent;
                _pressure.text = $"{percent}%";
            }
            _pressure.color = _prompt.color = _stroke.InGreen ? Green : ClinicUI.Sheet;
            _prompt.text = _stroke.Phase switch
            {
                PressPhase.AwaitRelease => "Let go of " + _key,
                PressPhase.Ready => "Hold " + _key,
                PressPhase.Returning => _stroke.InGreen ? "Precision stroke!" : "Normal stroke",
                _ when _stroke.InGreen => "Release now!",
                _ when _stroke.Pressure > PressStroke.GreenEnd => "Release for a normal stroke",
                _ => "Keep holding"
            };
            _hint.text = _stroke.Phase switch
            {
                PressPhase.AwaitRelease => "Then hold again to pull the lever.",
                PressPhase.Returning => "Lever returning",
                _ when _stroke.Pressure > PressStroke.GreenEnd => "You still get the full batch.",
                _ => "Release in green to save 15 min."
            };
        }

        private static RectTransform Part(Transform parent, string name, float x, float y,
            float width, float height, Color color, bool round = false)
        {
            var rect = ClinicUI.Panel(name, parent, color);
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
            if (round) ClinicUI.Round(rect.GetComponent<Image>());
            return rect;
        }

        private static Text Label(Transform parent, string text, float left, float y, float width,
            int size, Color color, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var label = ClinicUI.Label("Press text", parent, text, size, color, align);
            label.supportRichText = false;
            label.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(label, 13);
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.sizeDelta = new Vector2(width, size + 10);
            rect.anchoredPosition = new Vector2(left + width / 2, y);
            return label;
        }
    }
}
