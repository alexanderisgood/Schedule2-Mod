using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Schedule2.Boards
{
    internal sealed partial class BoostArt : IDisposable
    {
        private static readonly Vector3 Nozzle = new(0, .093f, -.535f);
        private static readonly Vector3 Pivot = new(0, 0, -.105f);
        private readonly List<Object> _resources = new();
        private readonly List<TrailRenderer> _trails = new();
        private readonly Transform _root;
        private readonly Material _finish;
        private readonly Transform? _engine, _jet, _charge;
        private readonly Light? _glow;
        private Vector3 _lastPoint;
        private float _tilt = -1f, _shownCharge;
        private bool _burning;

        internal BoostArt(Transform anchor, bool ride)
        {
            _root = Node(anchor, "Afterburner");
            try
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")
                    ?? throw new InvalidOperationException("Missing board shader.");
                _finish = Keep(new Material(shader) { name = "Afterburner enamel" });
                _finish.SetTexture(_finish.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex", Palette(false));
                _finish.SetFloat(_finish.HasProperty("_Smoothness") ? "_Smoothness" : "_Glossiness", .32f);
                if (_finish.HasProperty("_EmissionMap") && _finish.HasProperty("_EmissionColor"))
                {
                    _finish.SetTexture("_EmissionMap", Palette(true));
                    _finish.SetColor("_EmissionColor", Color.white * 1.45f);
                    _finish.EnableKeyword("_EMISSION");
                }

                var body = new Model();
                body.Board();
                if (!ride) body.Turbine(Nozzle);
                Attach(_root, body, ride);
                if (!ride) return;

                _engine = Node(_root, "Vectoring turbine");
                var engine = new Model();
                engine.Turbine(Pivot);
                Attach(_engine, engine, true);
                _charge = Node(_root, "Charge rails");
                _charge.localPosition = Vector3.back * .23f;
                var rails = new Model();
                rails.Charge();
                Attach(_charge, rails, false);

                _jet = Node(_engine, "Exhaust");
                _jet.localPosition = Pivot;
                var plume = new Model();
                plume.Flame(Vector3.zero, .57f);
                Attach(_jet, plume, false);
                _glow = Node(_jet, "Heat").gameObject.AddComponent<Light>();
                _glow.type = LightType.Point;
                _glow.shadows = LightShadows.None;
                _glow.range = 2.4f;
                _glow.color = new Color(1, .41f, .09f);
                _jet.gameObject.SetActive(false);

                // Leave old points in world space to fade after the flame cuts out.
                var edge = Ribbon(Ink.Ice, Ink.Mint, Ink.Blue);
                Trail(_engine, edge, -.069f, .035f, .32f);
                Trail(_engine, edge, .069f, .035f, .32f);
                Trail(_engine, Ribbon(Ink.Hot, Ink.Gold, Ink.Ember), 0, .076f, .21f);
                Step(false, 1);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private static Transform Node(Transform anchor, string name)
        {
            var go = new GameObject(name) { layer = anchor.gameObject.layer };
            go.transform.SetParent(anchor, false);
            return go.transform;
        }

        private T Keep<T>(T resource) where T : Object
        {
            _resources.Add(resource);
            return resource;
        }

        private Texture2D Palette(bool emission)
        {
            var palette = Keep(new Texture2D(Swatches.Length, 1, TextureFormat.RGBA32, false)
            {
                name = emission ? "Afterburner glow" : "Afterburner paint",
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            });
            for (int i = 0; i < Swatches.Length; ++i)
            {
                Color color = ColorOf((Ink)i);
                if (emission && i < (int)Ink.Mint) color *= i >= (int)Ink.Orange ? .33f : .025f;
                palette.SetPixel(i, 0, color);
            }
            palette.Apply(false, true);
            return palette;
        }

        private void Attach(Transform node, Model geometry, bool shadows)
        {
            var mesh = Keep(new Mesh { name = node.name });
            geometry.Upload(mesh);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _finish;
            if (shadows) return;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private Material Ribbon(Ink head, Ink middle, Ink tail)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent")
                ?? _finish.shader;
            var material = Keep(new Material(shader) { name = "Afterburner " + middle });
            var ramp = Keep(new Texture2D(32, 16, TextureFormat.RGBA32, false)
            {
                name = "Afterburner ribbon", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            });
            for (int x = 0; x < 32; ++x)
            {
                float age = x / 31f;
                Color tint = Color.Lerp(ColorOf(middle), ColorOf(tail), age);
                for (int y = 0; y < 16; ++y)
                {
                    float core = 1f - Mathf.Abs(y / 7.5f - 1f);
                    Color ink = Color.Lerp(tint, ColorOf(head), core * core * (1f - age));
                    ink.a = Mathf.Min(1f, core * 2.3f) * (1f - age * age);
                    ramp.SetPixel(x, y, ink);
                }
            }
            ramp.Apply(false, true);
            material.SetTexture(material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex", ramp);
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1);
            if (material.HasProperty("_Mode")) material.SetFloat("_Mode", 2);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        private void Trail(Transform engine, Material ribbon, float x, float width, float duration)
        {
            var at = Node(engine, "Ion wake");
            at.localPosition = Pivot + new Vector3(x, 0, x == 0 ? -.16f : .04f);
            var line = at.gameObject.AddComponent<TrailRenderer>();
            line.emitting = false;
            line.sharedMaterial = ribbon;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.minVertexDistance = .042f;
            line.time = duration;
            line.startWidth = width;
            line.endWidth = 0;
            line.numCornerVertices = 2;
            _trails.Add(line);
        }

        internal void Step(bool boosting, float charge, float lift = 0f)
        {
            float target = Mathf.Clamp01(lift);
            float scale = Mathf.Clamp(charge, .001f, 1f);
            // The deck follows its parent. At rest even the native transform
            // reads can sleep while Unity fades the last points of the trail.
            if (!boosting && !_burning && target == _tilt && scale == _shownCharge) return;
            if (_root == null || _engine == null || _jet == null || _charge == null || _glow == null) return;
            if (target != _tilt)
            {
                // Slide the pivot past the kick before pointing the bell at the ground.
                _tilt = boosting || target >= _tilt ? target : Mathf.MoveTowards(_tilt, target, Time.deltaTime * 5f);
                _engine.localPosition = Nozzle - Pivot + Vector3.back * (.107f * _tilt);
                _engine.localRotation = Quaternion.Euler(-90f * _tilt, 0, 0);
                _glow.transform.localPosition = Vector3.back * Mathf.Lerp(.22f, .038f, _tilt);
            }
            if (scale != _shownCharge)
            {
                _charge.localScale = new Vector3(1, 1, scale);
                _shownCharge = scale;
            }
            if (boosting)
            {
                var point = _engine.position;
                if (!_burning || (point - _lastPoint).sqrMagnitude > 36f)
                    foreach (var line in _trails) line.Clear();
                _lastPoint = point;
            }
            if (boosting != _burning)
            {
                _jet.gameObject.SetActive(boosting);
                foreach (var line in _trails) line.emitting = boosting;
                _burning = boosting;
            }
            if (!boosting) return;
            float t = Time.time;
            float flicker = Mathf.Sin(t * 63f) * .14f + Mathf.Sin(t * 37f) * .12f;
            _jet.localScale = new Vector3(1 - flicker * .6f, 1 - flicker * .6f, 1 + flicker);
            _jet.localRotation = Quaternion.Euler(Mathf.Sin(t * 33f) * 4f, Mathf.Sin(t * 47f) * 3f, t * 320f);
            _glow.intensity = 1.9f + flicker * 2f;
        }

        public void Dispose()
        {
            if (_root != null) Object.Destroy(_root.gameObject);
            foreach (var resource in _resources)
                if (resource != null) Object.Destroy(resource);
            _resources.Clear();
            _trails.Clear();
        }
    }
}
