using Schedule2.Core.Effects;
using UnityEngine;

namespace Schedule2.Products
{
    internal sealed partial class EffectStage
    {
        private struct Tile
        {
            internal Vector3 Point;
            internal Quaternion Rotation;
            internal int Key;
            internal float Radius;
        }

        private const float Spacing = .855f;
        private readonly DanceBeat _beat = new();
        private readonly Tile[] _tiles = new Tile[49];
        private int _tileCount;
        private float _layoutAt;
        private Vector3 _mirrorBall, _mirrorTarget, _layoutCenter;

        private void DanceFloor()
        {
            _beat.Step(_time, _dt, _moving, _jump);
            float groove = _beat.Groove;
            float kick = (1 - _beat.Phase) * (1 - _beat.Phase);
            int beat = _beat.Index;
            if (_beat.Downbeat)
            {
                _audio.Play(EffectCue.Kick, 1, .31f + groove * .45f);
                if (groove > .12f && beat % 2 == 1) _audio.Play(EffectCue.Clap, 1, .48f);
                if (groove > .43f && beat % 2 == 0)
                    _audio.Play(EffectCue.Chord, Notes[(beat / 4) % 4], .5f * groove);
                _pulse = .21f + .53f * groove;
            }
            if (_beat.Hit)
            {
                _audio.Play(EffectCue.Bumper, Notes[(_beat.Streak - 1) % Notes.Length], .77f);
                Burst(EffectMark.Note, View(2.7f, 0, .15f), 11, .226f, Hue(.19f * beat), 2.15f, 1.12f, 1);
                Burst(EffectMark.Spark, View(2.7f, 0, .15f), 10, .18f, White, 2.68f);
                Respond(_beat.Streak == 8 ? "Disco fever!" : $"On beat!   ×{_beat.Streak}");
            }

            // Snap to world coordinates, then project onto the pavement, ramps and
            // stairs. The grid under a walking player never scrolls with the camera.
            Vector3 center = _feet + _flat * 2.39f;
            if (_time >= _layoutAt && (_layoutAt == 0 || (center - _layoutCenter).sqrMagnitude > .37f))
            {
                _mirrorTarget = InSight(View(3.28f, .23f, .27f), .41f);
                if (_layoutAt == 0) _mirrorBall = _mirrorTarget;
                _layoutAt = _time + .245f;
                _layoutCenter = center;
                _tileCount = 0;
                int cx = Mathf.RoundToInt(center.x / Spacing);
                int cz = Mathf.RoundToInt(center.z / Spacing);
                for (int z = cz - 3; z <= cz + 3; z++)
                for (int x = cx - 3; x <= cx + 3; x++)
                {
                    var tilePoint = new Vector3(x * Spacing, _feet.y, z * Spacing);
                    if (!Floor(tilePoint, out var ground)) continue;
                    ref var tile = ref _tiles[_tileCount++];
                    tile.Point = ground.point + ground.normal * .025f;
                    tile.Rotation = Surface(ground.normal, Vector3.forward);
                    tile.Key = 3 * x + 5 * z;
                    tile.Radius = Vector3.Distance(center, tilePoint);
                }
            }
            for (int i = 0; i < _tileCount; ++i)
            {
                ref var tile = ref _tiles[i];
                float ring = EffectPlan.Ease((2.8f + 1.3f * groove - tile.Radius) / 1.21f);
                float glow = .5f + .5f * Mathf.Cos(tile.Key * 1.51f + _time * 3.14f);
                _art.Draw(EffectMark.Tile, tile.Point, tile.Rotation,
                    Spacing * (.955f + .074f * kick), Hue(tile.Key * .116f + _time * .085f, .79f),
                    ring * (.22f + .39f * glow + .16f * kick + .13f * groove));
            }
            // Keep the mirror ball out of the player's face in tight spaces.
            _mirrorBall = Vector3.Lerp(_mirrorBall, _mirrorTarget, 1 - Mathf.Exp(-9 * _dt));
            float depth = Vector3.Dot(_mirrorBall - _eye, _forward);
            float scale = EffectPlan.Ease((depth - .62f) / 1.73f);
            if (scale < .035f) return;
            Vector3 p = _mirrorBall + Up * (.074f * scale * Mathf.Sin(_time * 2));
            Face(EffectMark.Rays, p + _forward * .09f, (1.16f + kick * .37f) * scale, Hue(.21f * _time, .48f),
                _reduced ? .28f : .6f, _time * (_reduced ? 8 : 42));
            float diameter = (.534f + .048f * kick) * scale;
            if (!_reduced)
                Face(EffectMark.Ring, p, diameter * (1.2f + .83f * (1 - _beat.Phase)),
                    White, .21f + .52f * _beat.Phase, _time * 45);
            if (!_art.Model(true, p, Quaternion.Euler(12, _time * (_reduced ? 15 : 59), 13), diameter))
                Face(EffectMark.DiscoBall, p, diameter, White, 1, 8 * Mathf.Sin(_time * 2));
            else
            {
                Face(EffectMark.Spark, p + ((_right + _up) * .16f - _forward * .21f) * scale,
                    (.14f + .084f * kick) * scale, White, .8f, -13);
                Face(EffectMark.Twinkle, p - (_right + _up + _forward) * (.18f * scale), .143f * scale, White, .9f);
            }
            for (int i = 0; i < (_reduced ? 3 : 7); i++)
            {
                float t = _time * 1.83f + i * 1.72f;
                var note = p + (_right * (.98f * Mathf.Sin(t)) + Up * (.36f * Mathf.Cos(t * 1.8f))
                             + _flat * .51f * Mathf.Cos(t)) * scale;
                Face(i % 2 == 0 ? EffectMark.Note : EffectMark.Twinkle, note, (.146f + .055f * kick) * scale,
                    Hue(i * .144f + _time * .121f, .5f), .82f, 27 * Mathf.Cos(t));
            }
        }

        private Transform? _friend;
        private float _friendAt;

        private void HeartToHeart(Transform? friend, float friendship)
        {
            // Wait for the fade-in before triggering the first greeting or it will be silent.
            if (_time < .32f) friend = null;
            if (friend != _friend)
            {
                _friend = friend;
                _friendAt = _time;
                if (_friend != null && _time >= _soundAt)
                {
                    _soundAt = _time + 1.55f;
                    _audio.Play(EffectCue.Love, .83f + .315f * friendship, .85f);
                    _pulse = 1;
                    Burst(EffectMark.Heart, friend!.position + Up * 1.96f, 8, .135f, White, .82f, 1.24f, -.21f);
                }
            }
            if (friend != null)
            {
                Vector3 head = friend.position + Up * 2.13f;
                float distance = Vector3.Distance(_eye, head);
                int hearts = Mathf.RoundToInt(5 * Mathf.Clamp01(friendship));
                float width = Mathf.Clamp(.052f * distance, .157f, .38f);
                for (int i = 0; i < 5; ++i)
                {
                    float reveal = EffectPlan.Ease((_time - _friendAt - .064f * i) / .25f);
                    float bob = Mathf.Sin(_time * 3 + i * .9f);
                    Vector3 p = head + _right * ((i - 2) * width) + Up * (width * .055f * bob);
                    Face(i < hearts ? EffectMark.Heart : EffectMark.EmptyHeart, p,
                        width * (.94f + .06f * bob) * reveal, White, .98f);
                }
                for (int i = 0; i < 6; ++i)
                {
                    float t = Mathf.Repeat(_time * .61f + i / 6f, 1);
                    float arc = Mathf.Sin(t * Mathf.PI);
                    var p = Vector3.Lerp(View(.89f, -.33f, -.26f), head, t) -
                            _right * (arc * .53f) + Up * (.14f * Mathf.Sin(7 * t));
                    Face(EffectMark.Heart, p, .095f * arc, White, .87f * arc, 21 * Mathf.Sin(i + _time));
                }
            }
            // Always give a response, even on an empty street. A jump sends out a
            // wave of hearts without changing any NPC's relationship or AI.
            if (_jump && _time >= _next)
            {
                _next = _time + 1.3f;
                Burst(EffectMark.Heart, View(2.12f, 0, -.21f), 11, .18f, White, 1.82f, 1.54f, -.46f);
                _audio.Play(EffectCue.Love, 1.12f, .59f);
                _pulse = 1;
            }
            for (int i = 0; i < (_reduced ? 4 : 10); i++)
            {
                float t = Mathf.Repeat(_time * .223f + i * .584f, 1);
                float x = ((i % 2 == 0) ? -1 : 1) * (.34f + .32f * Mathf.Abs(Mathf.Sin(i * 3.9f + t * 2.1f)));
                var p = View(1.73f + .48f * (i % 3), x, -.5f + 1.05f * t);
                float size = .14f + .033f * (i % 4);
                float alpha = Mathf.Sin(t * Mathf.PI);
                Face(i % 5 == 0 ? EffectMark.Smile : EffectMark.Heart, p, size, White, .82f * alpha,
                    14 * Mathf.Cos(i + _time * 2));
                Face(EffectMark.Twinkle, p + _right * size * .57f, size * .56f, _look.Light, alpha);
            }
        }
    }
}
