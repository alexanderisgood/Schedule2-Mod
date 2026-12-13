using Schedule2.Core.Effects;
using UnityEngine;

namespace Schedule2.Products
{
    internal sealed partial class EffectStage
    {
        private float _visitor;

        private void DrawHybrid(HybridShow show)
        {
            if (show.Step(_dt, _speed, _jump, _reduced))
            {
                var cue = _plan.Activity.Kind switch
                {
                    EffectKind.SweetLeaf => EffectCue.Love,
                    EffectKind.Wonderland => show.Alternate ? EffectCue.Pop : EffectCue.Purr,
                    EffectKind.NeonHaze => EffectCue.Spring,
                    EffectKind.FairyRing => EffectCue.Petals,
                    EffectKind.Kaleidoscope or EffectKind.Aurora => EffectCue.Ice,
                    EffectKind.Heartbeat => EffectCue.Heartbeat,
                    EffectKind.Stardust => EffectCue.Bumper,
                    _ => EffectCue.Chord
                };
                _audio.Play(cue, Notes[_sequence++ % 4], .66f);
                if (!_reduced)
                {
                    float height = _plan.Activity.Kind switch
                    {
                        EffectKind.Aurora => .24f,
                        EffectKind.FairyRing or EffectKind.Pulsewave => -.29f,
                        EffectKind.Wonderland or EffectKind.Stardust => 0,
                        _ => -.13f
                    };
                    for (int side = -1; side <= 1; side += 2)
                        Burst(_look.Icon, View(1.6f, side * .44f, height), 4, .116f, White, .72f, .84f, -.62f);
                }
            }

            float t = show.Phase, lift = show.Flourish;
            bool alt = show.Alternate;
            switch (_plan.Activity.Kind)
            {
                case EffectKind.SweetLeaf: ButterflyVines(t, lift, alt); break;
                case EffectKind.DiscoBud: DancingBuds(t, lift, alt); break;
                case EffectKind.Wonderland: LookingGlass(t, lift, alt); break;
                case EffectKind.NeonHaze: NeonLanes(t, lift, alt); break;
                case EffectKind.FairyRing: FlowerCircle(t, lift, alt); break;
                case EffectKind.Kaleidoscope: MirroredFacets(t, lift, alt); break;
                case EffectKind.Heartbeat: TwinHearts(t, lift, alt); break;
                case EffectKind.Aurora: NorthernLights(t, lift, alt); break;
                case EffectKind.Stardust: SpiralGalaxies(t, lift, alt); break;
                case EffectKind.Pulsewave: SoundWaves(t, lift, alt); break;
            }
        }

        // Angular sizes stay small across the depth layers. These are ordinary
        // depth-tested sprites from the shared pool, so nearby walls occlude them.
        private void Glimmer(EffectMark mark, float x, float y, float width, Color color,
            float alpha = 1, float spin = 0, float aspect = 1, float depth = 1.6f) =>
            Face(mark, View(depth, x, y), depth * width, color, alpha, spin, aspect);

        private void ButterflyVines(float t, float lift, bool alt)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (.5f + .027f * Mathf.Sin(t + side));
                float top = .08f + .09f * lift;
                int count = _reduced ? 3 : 5;
                Glimmer(EffectMark.Tile, x, top - .22f, .008f, _look.Light, .64f, aspect: 60);
                for (int i = 0; i < count; ++i)
                {
                    int leaf = i % 2 == 0 ? side : -side;
                    Glimmer(EffectMark.Heart, x + leaf * .027f, top - .07f - i * .32f / count,
                        .069f, _look.Light, .86f, -leaf * 54);
                }
                Glimmer(EffectMark.Flower, x, top, .124f, White, spin: t * side * 12, depth: 1.54f);
                float wing = .73f + .27f * Mathf.Cos(t * 9);
                Glimmer(alt ? EffectMark.Moth : EffectMark.Butterfly, x - side * (.1f + .06f * Mathf.Cos(t)),
                    top + .092f * Mathf.Sin(2 * t + side), .107f * wing, White,
                    spin: 20 * Mathf.Sin(t * 2), aspect: 1 / wing, depth: 1.45f);
            }
        }

        private void DancingBuds(float t, float lift, bool alt)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float beat = Mathf.Sin(t * 5 + side);
                float x = side * .46f + .047f * beat;
                float y = -.19f + .059f * Mathf.Abs(beat) + .14f * lift;
                for (int foot = -1; foot <= 1; foot += 2)
                    Glimmer(EffectMark.Foot, x + .052f * foot, y - .105f + .02f * beat * foot,
                        .047f, _look.Light, spin: foot * -33);
                Glimmer(alt ? EffectMark.DiscoBall : EffectMark.Flower, x, y, .171f, White, spin: beat * 19);
                if (!alt) Glimmer(EffectMark.Smile, x, y, .089f, White, spin: beat * 19, depth: 1.54f);
                int notes = _reduced ? 2 : 5;
                for (int i = 0; i < notes; i++)
                {
                    float u = Mathf.Repeat(t * .45f + i / (float)notes, 1);
                    Glimmer(EffectMark.Note, x + side * .114f * Mathf.Sin(7 * u), y + .1f + .37f * u,
                        .061f, Hue(.09f * t + .8f * u), Mathf.Sin(u * Mathf.PI), 40 * u - 20);
                }
            }
        }

        private void LookingGlass(float t, float lift, bool alt)
        {
            _visitor = Mathf.MoveTowards(_visitor, _sequence % 2, _dt * (_reduced ? 1 : 1.8f));
            for (int side = -1; side <= 1; side += 2)
            {
                float reveal = EffectPlan.Ease(side < 0 ? 1 - _visitor : _visitor);
                float x = side * .46f, y = .058f * Mathf.Sin(t + side);
                float size = .25f + .046f * lift;
                Glimmer(EffectMark.Mandala, x, y, size * 1.24f, _look.Light, .68f, side * t * 14);
                Glimmer(EffectMark.Ring, x, y, size, White, .72f, -side * t * 24);
                Glimmer(alt ? EffectMark.Ghost : EffectMark.Cat, x, y, size * reveal * .82f,
                    White, reveal, 8 * Mathf.Sin(t * 2), depth: 1.48f);
                if (!_reduced)
                    for (int i = 0; i < 4; i++)
                    {
                        float a = i * Mathf.PI / 2 + side * t;
                        Glimmer(EffectMark.Twinkle, x + size * .59f * Mathf.Cos(a),
                            y + size * .59f * Mathf.Sin(a), .042f, White);
                    }
            }
        }

        private void NeonLanes(float t, float lift, bool alt)
        {
            int count = _reduced ? 4 : 8;
            for (int i = 0; i < count; i++)
            {
                float u = Mathf.Repeat(.29f * t + i / (float)count, 1);
                float alpha = Mathf.Sin(u * Mathf.PI);
                float d = u * u;
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * (.22f + d * .52f) + .051f * Mathf.Sin(1.45f * t - u * 2);
                    float y = -.1f - .31f * d + .076f * lift;
                    Glimmer(alt ? EffectMark.Bolt : EffectMark.Chevron, x, y, .035f + .117f * d,
                        side < 0 ? _look.Light : Hue(.88f - .16f * d), alpha, side * 56, depth: 3 - 2 * d);
                }
            }
        }

        private void FlowerCircle(float t, float lift, bool alt)
        {
            int count = _reduced ? 6 : 12;
            for (int i = 0; i < count; i++)
            {
                float a = i * 2 * Mathf.PI / count + .55f * t;
                float z = Mathf.Sin(a);
                float x = .445f * Mathf.Cos(a);
                float y = -.325f + .062f * z + .091f * lift;
                Glimmer(alt ? EffectMark.Star : EffectMark.Flower, x, y, .075f + .013f * z,
                    White, .9f, 18 * z, depth: 1.83f - .46f * z);
                if (i % 3 != 0) continue;
                float flap = .72f + .28f * Mathf.Sin(9 * t + i);
                Glimmer(alt ? EffectMark.Moth : EffectMark.Butterfly, x, y + .066f + .12f * lift * Mathf.Abs(x),
                    .067f * flap, White, spin: 22 * z, aspect: 1 / flap, depth: 1.74f - .46f * z);
            }
        }

        private void MirroredFacets(float t, float lift, bool alt)
        {
            int sectors = _reduced ? 4 : 8;
            for (int i = 0; i < sectors; i++)
            {
                float axis = i * 2 * Mathf.PI / sectors + .23f * t;
                float spread = .13f + .067f * Mathf.Sin(1.6f * t) + .073f * lift;
                for (int side = -1; side <= 1; side += 2)
                {
                    float a = axis + side * spread;
                    float r = .333f + .065f * lift;
                    Glimmer(alt ? EffectMark.Snow : EffectMark.Crystal, r * Mathf.Cos(a), r * Mathf.Sin(a),
                        .068f, Hue(.066f * t + i * .126f, .46f), .95f, a * Mathf.Rad2Deg - 90 + side * 26, 1.45f);
                }
                Glimmer(EffectMark.Spark, .44f * Mathf.Cos(axis), .44f * Mathf.Sin(axis),
                    .054f, _look.Light, spin: -axis * Mathf.Rad2Deg);
            }
        }

        private void TwinHearts(float t, float lift, bool alt)
        {
            float beat = Mathf.Repeat(t, 1);
            float pump = EffectPlan.Ease(1 - Mathf.Abs(beat - .2f) * 6) +
                .66f * EffectPlan.Ease(1 - Mathf.Abs(beat - .48f) * 7);
            for (int side = -1; side <= 1; side += 2)
            {
                float size = .125f + .033f * pump + .047f * lift;
                Glimmer(EffectMark.Heart, side * .434f, -.185f, size, White);
                Glimmer(EffectMark.EmptyHeart, side * .434f, -.185f, size * (1.13f + .32f * beat),
                    _look.Light, 1 - beat);
                Glimmer(EffectMark.Pulse, side * .174f, -.185f, .36f, _look.Light, .86f,
                    aspect: .24f + .14f * pump);
                Glimmer(alt ? EffectMark.Note : EffectMark.Spark, side * .36f * beat, -.185f, .069f,
                    White, Mathf.Sin(beat * Mathf.PI), depth: 1.5f);
            }
        }

        private void NorthernLights(float t, float lift, bool alt)
        {
            int count = _reduced ? 10 : 20;
            for (int i = 0; i < count; i++)
            {
                float u = i / (count - 1f), x = 1.46f * (u - .5f);
                float wave = Mathf.Sin(t * 1.1f + x * 7) + .45f * Mathf.Cos(x * 16 - t);
                float y = .384f + wave * .047f + .05f * lift;
                var color = Hue((alt ? .855f : .49f) + .117f * wave, .69f);
                float width = 3.6f / count;
                Glimmer(EffectMark.Glow, x, y, width, color, .9f, wave * 9, (.45f + .18f * lift) / width);
                if (i % 3 == 0)
                    Glimmer(EffectMark.Twinkle, x, y - .12f + .14f * lift, .044f, White,
                        .73f + .18f * wave, t * 19, depth: 1.49f);
            }
        }

        private void SpiralGalaxies(float t, float lift, bool alt)
        {
            int count = _reduced ? 6 : 12;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * .476f, y = .124f * Mathf.Sin(.7f * t + side);
                Glimmer(EffectMark.Glow, x, y, .31f, _look.Light, .58f);
                Glimmer(alt ? EffectMark.Ball : EffectMark.Star, x, y, .101f, White, spin: side * t * 13, depth: 1.5f);
                for (int i = 0; i < count; ++i)
                {
                    float u = (i / 2) * 2f / count;
                    float a = side * (t + u * 4.8f) + (i % 2) * Mathf.PI;
                    float radius = .071f + u * (.12f + .087f * lift);
                    Glimmer(alt ? EffectMark.Dot : EffectMark.Twinkle, x + radius * Mathf.Cos(a),
                        y + .67f * radius * Mathf.Sin(a), .025f + .022f * u, Hue(.135f + u * .66f, .48f),
                        spin: a * Mathf.Rad2Deg, depth: 1.57f + .25f * Mathf.Sin(a));
                }
            }
        }

        private void SoundWaves(float t, float lift, bool alt)
        {
            int count = _reduced ? 8 : 16;
            for (int i = 0; i < count; i++)
            {
                float u = i / (count - 1f), x = 1.3f * (u - .5f);
                float wave = Mathf.Sin(13 * x - t * 3.8f);
                float amp = .037f + .043f * (.5f + .5f * Mathf.Cos(8 * x + 2 * t)) + .058f * lift;
                Glimmer(EffectMark.Tile, x, -.293f, .024f, Hue(.5f + .36f * u), .82f,
                    aspect: 1 + Mathf.Abs(wave) * amp * 84);
                Glimmer(alt ? EffectMark.Note : EffectMark.Dot, x, -.293f + wave * amp, .046f,
                    _look.Light, .96f, wave * 17, depth: 1.5f);
            }
        }
    }
}
