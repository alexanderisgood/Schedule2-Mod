using System.Linq;
using Schedule2.Core.Effects;
using Schedule2.Core.Opioids;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Schedule2.Products
{
    internal sealed class EffectOverlay
    {
        private readonly EffectPlan _plan;
        private readonly EffectLook _look;
        private readonly Image _tint, _pattern;
        private readonly Image? _reaction;
        private readonly Color _reactionColor, _shade;
        private readonly CanvasGroup _card, _feedback;
        private readonly Text _message;
        private readonly Sprite _vignette, _ink;
        private readonly Text? _warning;

        internal EffectOverlay(Transform parent, EffectPlan plan, EffectArt art, int cuts)
        {
            _plan = plan;
            _look = EffectLook.For(plan.Activity.Kind);
            _shade = plan.Accent != null && (plan.Main.IsOpioid || plan.Accent.IsOpioid)
                ? Color.Lerp(_look.Shade, EffectLook.For(plan.Accent.Kind).Shade, plan.AccentStrength * .38f)
                : _look.Shade;
            var root = new GameObject("Schedule 2 perception");
            root.transform.SetParent(parent, false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 7;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.matchWidthOrHeight = .76f;
            var screen = root.transform;

            _vignette = Texture(null);
            _ink = plan.Activity.Kind is EffectKind.Warmth or EffectKind.SlowPulse or EffectKind.Relief
                ? _vignette : Texture(plan.Activity.Kind);
            _tint = Layer(screen, "Edge wash", _vignette);
            _pattern = Layer(screen, "Highlights", _ink);
            if (cuts > 0 && Random.value < OpioidEconomyRules.CutSideEffectChance(cuts))
            {
                string title;
                (title, _reactionColor) = Random.Range(0, 3) switch
                {
                    0 => ("Cold sweat", new Color(.22f, .45f, .53f, .38f)),
                    1 => ("Tunnel vision", new Color(.07f, .07f, .12f, .66f)),
                    _ => ("Lightheaded", new Color(.56f, .41f, .21f, .40f))
                };
                _reaction = Layer(screen, title, _vignette);
                _warning = Caption(title, screen, 22, TextAnchor.MiddleCenter);
                ClinicUI.Stretch(_warning.rectTransform, new Vector2(.26f, .725f), new Vector2(.74f, .775f));
            }

            // Native font and a short-lived two-line hint. Nothing here accepts input.
            bool clinic = plan.Main.IsOpioid;
            var card = Card(screen, "Effect", clinic ? 490 : 544, 74, .846f, out _card);
            if (clinic)
            {
                var line = ClinicUI.Panel("Accent", card, _look.Light);
                Bounds(line, 9, 14, 4, 46);
            }
            else
            {
                var icon = Layer(card, "Product emblem", art.Icon(_look.Icon));
                icon.color = Color.white;
                icon.preserveAspect = true;
                Bounds(icon.rectTransform, 12, 9, 56, 56);
            }
            string name = plan.Activity.Name;
            if (plan.Accent is { IsOpioid: false } accent && !plan.Main.IsOpioid)
                name += "   +   " + accent.Name;
            var heading = Caption(name, card, 23, TextAnchor.MiddleLeft);
            heading.color = _look.Light;
            Bounds(heading.rectTransform, clinic ? 26 : 80, 35, 451, 32);
            var hint = Caption(plan.Activity.Hint, card, 17, TextAnchor.MiddleLeft);
            hint.fontStyle = FontStyle.Normal;
            Bounds(hint.rectTransform, clinic ? 26 : 80, 8, 451, 29);
            var feedback = Card(screen, "Response", 262, 38, .255f, out _feedback);
            _message = Caption("", feedback, 19, TextAnchor.MiddleCenter);
            _message.color = _look.Light;
            Bounds(_message.rectTransform, 8, 0, 246, 38);
        }

        private static RectTransform Card(Transform screen, string name, float width, float height, float center,
            out CanvasGroup group)
        {
            var panel = ClinicUI.Panel(name, screen, new Color(.055f, .058f, .075f, .87f));
            ClinicUI.Round(panel.GetComponent<Image>());
            panel.anchorMin = panel.anchorMax = new Vector2(.5f, center);
            panel.sizeDelta = new Vector2(width, height);
            panel.anchoredPosition = Vector2.zero;
            group = panel.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
            group.interactable = group.blocksRaycasts = false;
            return panel;
        }

        private static void Bounds(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
        }

        private static Text Caption(string text, Transform parent, int size, TextAnchor anchor)
        {
            var label = ClinicUI.Label("Caption", parent, text, size, Color.white, anchor);
            label.fontStyle = FontStyle.Bold;
            label.supportRichText = false;
            ClinicUI.Fit(label, 13);
            return label;
        }

        private static Image Layer(Transform parent, string name, Sprite sprite)
        {
            var rect = ClinicUI.Panel(name, parent, Color.clear);
            ClinicUI.Stretch(rect, Vector2.zero, Vector2.one);
            var layer = rect.GetComponent<Image>();
            layer.sprite = sprite;
            return layer;
        }

        internal void Draw(float time, EffectStage stage, bool reduced)
        {
            float level = _plan.Level(time);
            float world = _plan.WorldLevel(time);
            var kind = _plan.Activity.Kind;
            bool night = kind == EffectKind.ShadowTag || kind == EffectKind.AlleyCats;
            float pulse = reduced ? 0 : stage.Pulse;
            if (_plan.Main.IsOpioid)
            {
                float edge = kind switch
                {
                    EffectKind.Warmth => .09f,
                    EffectKind.SlowPulse => .07f,
                    EffectKind.Relief => .085f,
                    _ => .13f
                };
                _tint.color = Alpha(_shade, level * (edge + (reduced ? 0 : .045f * stage.EdgePulse)));
                _pattern.color = Alpha(new Color(.055f, .042f, .052f),
                    reduced ? 0 : stage.Response.Pose * (kind == EffectKind.HeavyLids ? .46f : .32f));
            }
            else
            {
                _tint.color = Alpha(_shade, (night ? .52f : .32f) * level + .05f * pulse * world);
                DrawPattern(kind, time, reduced, pulse, world, level, stage.Groove);
            }
            if (_reaction != null && _warning != null)
            {
                _reaction.color = Alpha(_reactionColor, Mathf.Min(_reactionColor.a, _plan.Main.IsOpioid ? .2f : 1f) *
                    EffectPlan.Ease(time / .8f) * EffectPlan.Ease((6 - time) / 3));
                _warning.color = Alpha(new Color(1, .86f, .69f),
                    EffectPlan.Ease(time / .28f) * EffectPlan.Ease((3.7f - time) / .65f));
            }
            float remaining = _plan.Seconds - time;
            float hintSeconds = _plan.Main.IsOpioid ? 3.25f : 4.8f;
            _card.alpha = EffectPlan.Ease(time / .27f) * EffectPlan.Ease(Mathf.Min(hintSeconds - time, remaining) / .74f);
            _feedback.alpha = stage.FeedbackAlpha * EffectPlan.Ease(remaining);
            if (_message.text != stage.Feedback) _message.text = stage.Feedback;
        }

        private void DrawPattern(EffectKind kind, float time, bool reduced, float pulse, float world,
            float level, float groove)
        {
            if (!reduced)
            {
                float sway = Mathf.Sin(time * (kind == EffectKind.Bloom ? .57f : 1.16f));
                Color light = kind switch
                {
                    EffectKind.Bloom or EffectKind.DanceFloor or EffectKind.Pinball =>
                        Color.HSVToRGB(Mathf.Repeat(time * .077f + .67f, 1), .6f, 1),
                    EffectKind.AlleyCats => new Color(.82f, .58f, 1f),
                    _ => _look.Light
                };
                _pattern.rectTransform.localScale = Vector3.one * (1.082f + .056f * sway);
                float tilt = kind is EffectKind.Bloom or EffectKind.Pinball ? 2.4f * sway : 0;
                _pattern.rectTransform.localRotation = Quaternion.Euler(0, 0, tilt);
                _pattern.color = Alpha(light, (.31f + groove * .17f + .059f * sway) * level +
                    .122f * pulse * world);
            }
            else _pattern.color = Color.clear;
        }

        internal void Dispose()
        {
            if (_ink != _vignette) Release(_ink);
            Release(_vignette);
            static void Release(Sprite sprite)
            {
                if (sprite == null) return;
                Object.Destroy(sprite.texture);
                Object.Destroy(sprite);
            }
        }

        private static Color Alpha(Color color, float opacity) => new Color(color.r, color.g, color.b, opacity);

        // Bake each mask once. The center stays transparent for aiming and interacting.
        private static Sprite Texture(EffectKind? kind)
        {
            const int w = 224, h = 144;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + .5f) / w * 2 - 1;
                float v = (y + .5f) / h * 2 - 1;
                float r = Mathf.Sqrt(u * u + v * v);
                float edge = EffectPlan.Ease((r - (kind == null ? .36f : .59f)) / (kind == null ? .78f : .58f));
                float opacity = kind == null ? edge : edge * Pattern(kind.Value, r, u, v);
                pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(opacity)));
            }
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "Schedule 2 " + (kind?.ToString() ?? "shade"),
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var upload = typeof(Texture2D).GetMethods().First(method => method.Name == "SetPixels32" &&
                method.GetParameters().Length == 2 && method.GetParameters()[1].ParameterType == typeof(int));
            upload.Invoke(texture, new[] { GameBridge.UnityArray(upload.GetParameters()[0].ParameterType, pixels), (object)0 });
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100);
        }

        private static float Pattern(EffectKind kind, float r, float x, float y)
        {
            float a = Mathf.Atan2(y, x);
            static float Line(float phase) => Mathf.Pow(.5f + .5f * Mathf.Cos(phase), 7);
            return kind switch
            {
                // Upper lid curves farther into the corners. The center of the
                // screen stays clear even at the deepest point of the nod.
                EffectKind.HeavyLids or EffectKind.FentLean =>
                    EffectPlan.Ease((y + .17f * x * x - .61f) / .37f) +
                    .65f * EffectPlan.Ease((-y + .14f * x * x - .76f) / .28f),
                EffectKind.Bubbles => Line(29 * r + 2.1f * Mathf.Sin(a * 11) + 2 * y),
                EffectKind.MoonBoots => Line(29 * a) * (.57f + .43f * Mathf.Cos(a * 7 + r * 9)),
                EffectKind.SnowGlobe => Line(24 * a + 1.77f * Mathf.Sin(39 * r)) * .72f + Line(18 * a) * .37f,
                EffectKind.AlleyCats => Line(21 * (Mathf.Abs(y) + .33f * x * x)) * .66f,
                EffectKind.ShadowTag => Line(31 * (y + .31f * Mathf.Sin(x * 26) * Line(x * 10))) * .6f,
                EffectKind.Bloom => .15f + .62f * Line(39 * r + 3.36f * Mathf.Cos(a * 12)) +
                    .41f * Line(18 * a + r * 11),
                EffectKind.Pinball => Line(37 * r + 1.24f * Mathf.Sin(6 * a)),
                EffectKind.DanceFloor => Line(77 * x) * EffectPlan.Ease((Mathf.Abs(y) - .46f +
                    .26f * Mathf.Cos(19 * x)) * 4),
                _ => Line(27 * r - 1.26f * Mathf.Cos(12 * a) + .63f * Mathf.Cos(24 * a)) * .78f
            };
        }
    }
}
