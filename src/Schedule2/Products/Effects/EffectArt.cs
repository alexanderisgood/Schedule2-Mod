using System;
using Schedule2.Core.Effects;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Products
{
    // Order matches the six columns of assets/textures/effect_marks.svg, top row first.
    internal enum EffectMark
    {
        Bubble, Dot, Spark, Ring, Streak, Glow, Star, Chevron, Snow, Crystal, Cat, Moth,
        Ghost, Foot, Pulse, Flower, Mandala, Butterfly, Ball, Target, Bolt, Tile, Note,
        DiscoBall, Heart, EmptyHeart, Plus, Smile, Rays, Twinkle
    }

    internal readonly struct EffectLook
    {
        internal readonly EffectMark Icon;
        internal readonly Color Light, Shade;

        private EffectLook(EffectMark icon, int light, int shade)
        {
            Icon = icon;
            Light = FromHex(light);
            Shade = FromHex(shade);
        }

        private static Color FromHex(int rgb) =>
            new Color((rgb >> 16) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

        internal static EffectLook For(EffectKind kind) => kind switch
        {
            EffectKind.Warmth => new(EffectMark.Glow, 0xffd0aa, 0xbe703d),
            EffectKind.SlowPulse => new(EffectMark.Pulse, 0xf8cea8, 0x805339),
            EffectKind.Relief => new(EffectMark.Plus, 0xb9e6de, 0x275356),
            EffectKind.HeavyLids => new(EffectMark.Ring, 0xdec2ac, 0x311f28),
            EffectKind.FentLean => new(EffectMark.Chevron, 0xbed2df, 0x192832),
            EffectKind.Bubbles => new(EffectMark.Bubble, 0xffb7fa, 0x6128a2),
            EffectKind.MoonBoots => new(EffectMark.Star, 0xffdf71, 0x5636ae),
            EffectKind.SnowGlobe => new(EffectMark.Snow, 0x94f4ff, 0x2578b6),
            EffectKind.AlleyCats => new(EffectMark.Cat, 0xffb76f, 0x3d1558),
            EffectKind.ShadowTag => new(EffectMark.Ghost, 0x54f7ee, 0x051427),
            EffectKind.Bloom => new(EffectMark.Flower, 0xfdbaff, 0x9636c5),
            EffectKind.Pinball => new(EffectMark.Ball, 0xbffd49, 0x3233a7),
            EffectKind.DanceFloor => new(EffectMark.DiscoBall, 0x77fff5, 0x81268e),
            EffectKind.SweetLeaf => new(EffectMark.Heart, 0xb3ff9b, 0x278552),
            EffectKind.DiscoBud => new(EffectMark.Note, 0xd9baff, 0x813498),
            EffectKind.Wonderland => new(EffectMark.Flower, 0xffbc6f, 0x481992),
            EffectKind.NeonHaze => new(EffectMark.Bolt, 0xc3ff49, 0x422079),
            EffectKind.FairyRing => new(EffectMark.Butterfly, 0xffbfe4, 0x318b71),
            EffectKind.Kaleidoscope => new(EffectMark.Crystal, 0xacfaff, 0x6e3bba),
            EffectKind.Heartbeat => new(EffectMark.Heart, 0xff84bb, 0x990844),
            EffectKind.Aurora => new(EffectMark.Star, 0x6bffcf, 0x123c62),
            EffectKind.Stardust => new(EffectMark.Twinkle, 0xffdc9a, 0x34205e),
            EffectKind.Pulsewave => new(EffectMark.Note, 0x66eaff, 0x392284),
            _ => new(EffectMark.Heart, 0xffacc2, 0xc32d5c)
        };
    }

    // Each sprite is a temporary, depth-tested mark in the local scene. No colliders,
    // network objects, light sources or persistent changes to the game's renderers.
    internal sealed class EffectArt : IDisposable
    {
        private const int Cell = 192;
        private const int Capacity = 96;
        private readonly Sprite?[] _icons = new Sprite?[30];
        private readonly SpriteRenderer?[] _pool = new SpriteRenderer?[Capacity];
        private readonly Transform?[] _locations = new Transform?[Capacity];
        private readonly Transform _parent;
        private Sprite? _sheet;
        private Texture2D? _texture;
        private EffectModel? _model;
        private bool _modelUnavailable;
        private int _used, _last;
        private float _level;
        private Vector3 _eye, _forward;

        internal EffectArt(Transform parent) => _parent = parent;

        internal Sprite Icon(EffectMark mark)
        {
            // Clinic effects never need the world sprite atlas.
            if (_texture == null)
            {
                _sheet = S1API.Utils.ImageUtils.LoadImageFromResource(typeof(EffectArt).Assembly,
                    "Schedule2.Resources.Effects.marks.png", Cell, FilterMode.Bilinear)
                    ?? throw new InvalidOperationException("Effect artwork was not loaded.");
                _texture = _sheet.texture;
                _texture.wrapMode = TextureWrapMode.Clamp;
            }
            int i = (int)mark;
            return _icons[i] ??= Sprite.Create(_texture, new Rect(i % 6 * Cell, (4 - i / 6) * Cell,
                Cell, Cell), new Vector2(.5f, .5f), Cell);
        }

        internal void Begin(Vector3 eye, Vector3 forward, float level)
        {
            _used = 0;
            _level = level;
            _eye = eye;
            _forward = forward;
        }

        internal void Draw(EffectMark mark, Vector3 position, Quaternion orientation, float width,
            Color color, float opacity, float aspect = 1)
        {
            float depth = Vector3.Dot(position - _eye, _forward);
            if (depth < .18f || _used >= Capacity || width < .003f) return;
            float alpha = opacity * _level * EffectPlan.Ease((depth - .18f) / (.16f + .58f * width));
            if (alpha < .008f) return;
            int i = _used++;
            var renderer = _pool[i];
            if (renderer == null)
            {
                var go = new GameObject("Local glimmer");
                _locations[i] = go.transform;
                go.transform.SetParent(_parent, false);
                _pool[i] = renderer = go.AddComponent<SpriteRenderer>();
            }
            else if (i >= _last) renderer.enabled = true;
            var location = _locations[i]!;
            location.SetPositionAndRotation(position, orientation);
            location.localScale = new Vector3(width, width * aspect, 1);
            renderer.sprite = Icon(mark);
            color.a = Mathf.Min(1, alpha);
            renderer.color = color;
        }

        internal bool Model(bool disco, Vector3 position, Quaternion rotation, float size)
        {
            if (_modelUnavailable) return false;
            if (_level < .005f || size < .01f) return true;
            try
            {
                _model ??= new EffectModel(disco);
                _model.Draw(_parent, position, rotation, size * Mathf.Sqrt(_level));
                return true;
            }
            catch (Exception error)
            {
                _modelUnavailable = true;
                UI.ClinicUI.ReportFailure("Drawing solid effect, using sprite fallback", error);
                return false;
            }
        }

        internal void End()
        {
            _model?.End();
            for (int i = _used; i < _last; i++) _pool[i]!.enabled = false;
            _last = _used;
        }

        public void Dispose()
        {
            _model?.Dispose();
            foreach (var icon in _icons) if (icon != null) Object.Destroy(icon);
            if (_sheet != null) Object.Destroy(_sheet);
            if (_texture != null) Object.Destroy(_texture);
        }
    }
}
