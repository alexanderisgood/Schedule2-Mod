using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Form = Schedule2.Arcade.ArcadeShapes.Form;
using Ink = Schedule2.Arcade.ArcadeShapes.Ink;
using Object = UnityEngine.Object;

namespace Schedule2.Arcade
{
    // A single bounded scene pool for the flash, flying sparks, smoke and moving flames.
    // All animation is clocked by the module. There are no timers on game-owned objects.
    internal sealed class ArcadeFx : IDisposable
    {
        private const int Limit = 320;
        private readonly System.Random _random = new(9181);
        private readonly List<Piece> _live = new(Limit);
        private readonly Stack<Piece> _pool = new(Limit);
        private readonly GameObject _root = new("Schedule 2 effects");
        internal readonly ArcadeShapes Art = new();
        private Light? _light;
        private float _glow;
        private readonly Light?[] _flicker = new Light?[2];
        private readonly float[] _heat = new float[2];
        private readonly Transform?[] _sources = new Transform?[2];
        internal int Active => _live.Count;
        internal int Created => _live.Count + _pool.Count;

        private sealed class Piece
        {
            internal readonly Transform Node;
            internal readonly MeshFilter Filter;
            internal readonly MeshRenderer View;
            internal Transform? Follow;
            internal Vector3 Start, Velocity, Size;
            internal Quaternion Facing;
            internal Form Shape;
            internal Ink Color;
            internal float Age, Duration, Gravity, Spin;
            internal bool Ember;

            internal Piece(Transform parent)
            {
                var go = new GameObject("Arcade particle");
                Node = go.transform;
                Node.SetParent(parent, false);
                Filter = go.AddComponent<MeshFilter>();
                View = go.AddComponent<MeshRenderer>();
                View.shadowCastingMode = ShadowCastingMode.Off;
                View.receiveShadows = false;
            }
        }

        private float Range(float min, float max) => min + (max - min) * (float)_random.NextDouble();

        private Vector3 Around(float angle, float y) =>
            new Vector3(Mathf.Sin(angle), y, Mathf.Cos(angle)).normalized;

        private void Emit(Form shape, Ink color, Vector3 at, Vector3 move, Vector3 size, float seconds,
            float gravity = 0, float delay = 0, Transform? follow = null, bool ember = false,
            Quaternion? facing = null, float spin = 0)
        {
            if (_live.Count >= Limit) return;
            var p = _pool.Count > 0 ? _pool.Pop() : new Piece(_root.transform);
            _live.Add(p);
            p.Shape = shape;
            p.Color = color;
            p.Filter.sharedMesh = Art.Shape(shape);
            p.View.sharedMaterial = Art.Paint(color);
            p.Follow = follow;
            p.Start = follow == null ? at : at - follow.position;
            p.Velocity = move;
            p.Size = size;
            p.Duration = seconds;
            p.Gravity = gravity;
            p.Spin = spin;
            p.Facing = facing ?? Quaternion.identity;
            p.Ember = ember;
            p.Age = -delay;
            p.View.enabled = delay <= 0;
            if (p.View.enabled) Animate(p);
        }

        private void Animate(Piece p)
        {
            float t = p.Age / p.Duration;
            bool dart = p.Shape == Form.Dart;
            bool puff = p.Shape == Form.Puff;
            float age = p.Age;
            float travel = puff ? age * (1f - .38f * t) : age;
            var position = p.Start + travel * p.Velocity + Vector3.down * (.5f * p.Gravity * age * age);
            if (p.Follow != null) position += p.Follow.position;
            Quaternion pose = p.Facing;
            if (dart && p.Velocity.sqrMagnitude > .001f)
                pose = Quaternion.FromToRotation(Vector3.up, p.Velocity - Vector3.up * (p.Gravity * age));
            else if (p.Spin != 0) pose *= Quaternion.Euler(p.Spin * age, -p.Spin * age * .65f, 0);
            float size = 1f - t * t;
            if (p.Shape == Form.Wave)
            {
                float wave = .07f + .93f * (1f - (1f-t) * (1f-t));
                p.Node.localScale = new Vector3(wave, 1f-t, wave) * p.Size.x;
            }
            else
            {
                if (puff)
                {
                    // Large soft-cornered volumes swell quickly then break into smaller clouds.
                    size *= .23f + .94f * Mathf.Min(1f, t * (p.Ember ? 5f : 2.6f));
                    if (p.Ember)
                    {
                        var color = t > .83f ? Ink.Coal : t > .64f ? Ink.Red : t > .39f ? Ink.Orange :
                            t > .21f ? Ink.Gold : p.Color;
                        if (p.Color != color)
                        {
                            p.Color = color;
                            p.View.sharedMaterial = Art.Paint(color);
                        }
                    }
                }
                else if (p.Shape == Form.Tongue) size *= .44f + .66f * Mathf.Sin(t * Mathf.PI);
                p.Node.localScale = p.Size * size;
            }
            p.Node.SetPositionAndRotation(position, pose);
        }

        internal void Step(float delta)
        {
            for (int i = 0; i < _flicker.Length; i++)
            {
                var lamp = _flicker[i];
                if (lamp == null || _heat[i] <= 0) continue;
                _heat[i] -= delta;
                if (_heat[i] <= 0)
                {
                    lamp.enabled = false;
                    _sources[i] = null;
                }
                else lamp.intensity = (.89f + .11f * Mathf.Sin(_heat[i] * 26f)) *
                    (i == 1 ? 2.75f : 1.72f) * Mathf.Min(1, _heat[i] * 5f);
            }
            if (_light != null && _glow > 0)
            {
                _glow = Mathf.Max(0f, _glow - delta * 6f);
                _light.intensity = 6f * _glow * _glow;
                if (_glow <= 0) _light.enabled = false;
            }
            for (int i = _live.Count - 1; i >= 0; --i)
            {
                var p = _live[i];
                p.Age += delta;
                if (p.Age >= p.Duration || (p.Follow is not null &&
                    (p.Follow == null || !p.Follow.gameObject.activeInHierarchy)))
                {
                    p.View.enabled = false;
                    p.Follow = null;
                    _pool.Push(p);
                    _live[i] = _live[_live.Count - 1];
                    _live.RemoveAt(_live.Count - 1);
                }
                else if (p.Age >= 0)
                {
                    if (!p.View.enabled) p.View.enabled = true;
                    Animate(p);
                }
            }
        }

        internal void Streak(Vector3 start, Vector3 end)
        {
            var delta = end - start;
            if (delta.sqrMagnitude < .002f) return;
            // Draw only the last visible stretch of a fast-moving glint.
            if (delta.magnitude > 5f) delta = delta.normalized * 5f;
            Emit(Form.Dart, Ink.Lemon, end - delta * .5f, Vector3.zero,
                new Vector3(.016f, delta.magnitude * .5f, .016f), .061f,
                facing: Quaternion.FromToRotation(Vector3.up, delta));
        }

        internal void Trail(Vector3 p, Vector3 forward, float progress)
        {
            float size = .28f + .72f * progress;
            Emit(Form.Dart, Ink.Glint, p, forward * 2f, new Vector3(.076f,.34f,.076f)*size, .067f);
            Emit(Form.Puff, Ink.Gold, p - forward * .13f, Vector3.zero, Vector3.one*(.105f*size), .118f);
            if (progress > .1f)
                Emit(Form.Puff, Ink.Haze, p - forward * .08f, Vector3.up*.47f,
                    Vector3.one * (Range(.071f,.129f)*progress), .38f, spin: 82f);
        }

        internal void Ricochet(Vector3 p, Vector3 normal)
        {
            Emit(Form.Puff, Ink.Glint, p, normal*.6f, Vector3.one*.095f, .083f);
            for (int i = 0; i < 6; ++i)
            {
                var dir = (normal + Around(Range(0,6.28f), Range(-.3f,1.8f))).normalized;
                Emit(Form.Dart, i % 2 == 0 ? Ink.Gold : Ink.Lemon, p, dir*Range(1.3f,3.6f),
                    new Vector3(.015f,.078f,.015f), Range(.11f,.23f), 7f);
            }
            Emit(Form.Puff,Ink.Haze,p,normal*.33f+Vector3.up*.55f,Vector3.one*.105f,.39f, spin:76f);
        }

        internal void Burst(Vector3 p, Vector3 normal, bool vehicle)
        {
            float k = vehicle ? .80f : 1f;
            Vector3 up = normal.sqrMagnitude > .01f ? normal.normalized : Vector3.up;
            var ring = Quaternion.FromToRotation(Vector3.up, up);
            Glow(p + Vector3.up * .52f, k);
            Emit(Form.Wave, Ink.Gold, p + up*.05f, Vector3.zero, Vector3.one*(3.48f*k), .34f, facing:ring);
            Emit(Form.Wave, Ink.Glint, p + up*.09f, Vector3.zero, Vector3.one*(2.25f*k), .18f, facing:ring);
            Emit(Form.Puff, Ink.Glint, p, Vector3.up*1.9f, Vector3.one*1.34f*k, .28f);
            Emit(Form.Puff, Ink.Lemon, p, Vector3.up*3.6f, Vector3.one*1.26f*k, .82f,
                ember:true, spin:76f);
            for (int i = 0; i < 12; i++)
            {
                float angle = (i + Range(-.3f,.3f)) * .5236f;
                Vector3 dir = Around(angle, Range(.01f,1.25f));
                var center = p + dir * Range(.22f,.69f)*k;
                Emit(Form.Puff, i%3 == 0 ? Ink.Glint : Ink.Lemon, center,
                    (dir*Range(2.2f,3.6f)+Vector3.up*1.4f)*k,
                    new Vector3(1,1.22f,1) * (Range(.57f,1.11f)*k), Range(.44f,.88f),
                    delay: Range(.015f,.16f), ember:true, spin:Range(-84,84));
                Emit(Form.Puff, i%3 == 0 ? Ink.Smoke : Ink.Coal, center+dir*.32f,
                    dir*(1.32f*k)+Vector3.up*Range(1.75f,3.40f), Vector3.one * Range(.59f,1.03f)*k,
                    Range(1.20f,1.92f), delay:Range(.13f,.46f), spin:Range(-74,74));
                Emit(Form.Dart, i%2 == 0 ? Ink.Glint : Ink.Gold, center, dir*Range(8.0f,13.5f),
                    new Vector3(.114f,Range(.66f,1.43f),.114f)*k, Range(.19f,.31f));
            }
            for (int i = 0; i < 29; ++i)
            {
                Vector3 velocity = Around(Range(0,6.28f),Range(.05f,2.4f))*Range(3.2f,9.6f)*k;
                if (i%4 == 0)
                    Emit(Form.Box, i%8 == 0 ? Ink.Coal : Ink.Steel, p, velocity,
                        new Vector3(.085f,.16f,.044f),Range(.48f,.89f),14f,spin:Range(320,600));
                else
                    Emit(Form.Dart, i%2 == 0 ? Ink.Gold : Ink.Lemon, p, velocity,
                        new Vector3(.024f,Range(.08f,.21f),.024f),Range(.46f,.96f),11f,Range(0,.11f));
            }
        }

        private void Glow(Vector3 p, float amount)
        {
            if (_light == null)
            {
                var go = new GameObject("Heat glow");
                go.transform.SetParent(_root.transform, false);
                _light = go.AddComponent<Light>();
                _light.type = LightType.Point;
                _light.shadows = LightShadows.None;
                _light.range = 8f;
                _light.color = new Color(1f, .49f, .105f);
            }
            _glow = amount;
            _light.enabled = true;
            _light.intensity = 6f * amount;
            _light.transform.position = p;
        }

        internal void Fire(Transform target, Vector3 origin, bool vehicle, bool smoke, int pulse)
        {
            // Distribute consecutive tongues around the silhouette even when targets move.
            // Keep only one local glow per type, independent of crowd size.
            int slot = vehicle ? 1 : 0;
            if (_sources[slot] == null || _sources[slot] == target)
            {
                var lamp = _flicker[slot];
                if (lamp == null)
                {
                    var go = new GameObject("Flicker");
                    go.transform.SetParent(_root.transform, false);
                    lamp = _flicker[slot] = go.AddComponent<Light>();
                    lamp.type = LightType.Point;
                    lamp.shadows = LightShadows.None;
                    lamp.color = new Color(1f, .38f, .065f);
                    lamp.range = vehicle ? 4.5f : 3.2f;
                }
                if (slot == 0 || smoke)
                    lamp.transform.position = origin + Vector3.up * .20f;
                lamp.enabled = true;
                _sources[slot] = target;
                _heat[slot] = .35f;
            }
            float k = vehicle ? 1.62f : 1f;
            float altitude = vehicle ? .23f : Range(-.37f,.23f);
            Vector3 offset = Around(pulse*2.39996f,0)*Range(.26f,.38f)*k;
            Vector3 p = origin + offset + Vector3.up*altitude;
            var motion = new Vector3(Range(-.11f,.11f),1.24f,Range(-.11f,.11f))*k;
            var tilt = Quaternion.Euler(Range(-18,18),Range(0,360),Range(-18,18));
            Emit(Form.Tongue, Ink.Orange, p, motion, new Vector3(.196f,.45f,.195f)*k,.48f,
                follow:target,facing:tilt);
            Emit(Form.Tongue, Ink.Lemon, p+offset*.31f, motion*.78f, new Vector3(.125f,.305f,.125f)*k,.36f,
                follow:target,facing:tilt);
            if (smoke)
            {
                Emit(Form.Puff, vehicle ? Ink.Coal : Ink.Smoke, p+Vector3.up*(.58f*k), motion*1.53f,
                    Vector3.one*(.235f*k), .78f, spin:100f);
                Emit(Form.Dart, Ink.Gold, p, motion*2.1f, new Vector3(.022f,.072f,.022f)*k, .57f);
            }
        }

        public void Dispose()
        {
            if (_root != null) Object.Destroy(_root);
            _live.Clear();
            _pool.Clear();
            Art.Dispose();
        }
    }
}
