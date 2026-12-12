using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Schedule2.Arcade
{
    // Closed low-poly meshes with baked colour ramps. No dependency on game VFX prefabs.
    internal sealed class ArcadeShapes : IDisposable
    {
        internal enum Form { Puff, Dart, Tongue, Wave, Box }
        internal enum Ink { Glint, Lemon, Gold, Orange, Red, Coal, Smoke, Haze, Steel, Aqua }

        private readonly Dictionary<Form, Mesh> _shapes = new();
        private readonly Dictionary<Ink, Material> _paints = new();
        private readonly List<Texture2D> _ramps = new();
        private static readonly Color32[] Colors =
        {
            new(255, 253, 216, 255), new(255, 227, 90, 255), new(255, 164, 28, 255),
            new(255, 93, 18, 255), new(202, 49, 24, 255), new(50, 42, 51, 255),
            new(79, 73, 83, 255), new(125, 123, 128, 255), new(87, 98, 110, 255), new(76, 251, 236, 255)
        };

        internal Material Paint(Ink ink)
        {
            if (_paints.TryGetValue(ink, out var paint) && paint != null) return paint;
            bool lit = ink >= Ink.Coal && ink <= Ink.Steel;
            bool flame = ink >= Ink.Lemon && ink <= Ink.Red;
            var shader = lit ? null : Shader.Find("Universal Render Pipeline/Unlit") ??
                Shader.Find(flame ? "Unlit/Texture" : "Unlit/Color");
            bool emissive = !lit && shader == null;
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null) throw new InvalidOperationException("Arcade effect shaders unavailable.");
            paint = new Material(shader) { name = "Schedule 2 " + ink };
            Color color = Colors[(int)ink];
            if (ink is Ink.Coal or Ink.Smoke or Ink.Haze)
            {
                color.a = ink == Ink.Haze ? .32f : ink == Ink.Smoke ? .50f : .76f;
                if (paint.HasProperty("_Surface")) paint.SetFloat("_Surface", 1);
                if (paint.HasProperty("_Mode")) paint.SetFloat("_Mode", 2);
                paint.SetOverrideTag("RenderType", "Transparent");
                paint.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                paint.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                paint.SetInt("_ZWrite", 0);
                paint.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                paint.EnableKeyword("_ALPHABLEND_ON");
                paint.renderQueue = (int)RenderQueue.Transparent;
            }
            if (flame)
            {
                var ramp = new Texture2D(1, 16, TextureFormat.RGBA32, false)
                    { name = "Fire " + ink, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                _ramps.Add(ramp);
                Color baseColor = Colors[Math.Max(0, (int)ink - 2)];
                Color tip = ink == Ink.Red ? new Color32(104,27,26,255) : Colors[(int)ink + 1];
                for (int i = 0; i < 16; ++i)
                {
                    float t = i / 15f;
                    ramp.SetPixel(0, i, t < .53f ? Color.Lerp(baseColor, color, t * 1.89f) :
                        Color.Lerp(color, tip, (t - .53f) * 2.13f));
                }
                ramp.Apply(false, true);
                paint.SetTexture(paint.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex", ramp);
            }
            string tint = paint.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
            if (paint.HasProperty(tint)) paint.SetColor(tint, flame ? Color.white : color);
            if (paint.HasProperty("_Smoothness")) paint.SetFloat("_Smoothness", .06f);
            if (paint.HasProperty("_Glossiness")) paint.SetFloat("_Glossiness", .06f);
            if (emissive && paint.HasProperty("_EmissionColor"))
            {
                paint.EnableKeyword("_EMISSION");
                paint.SetColor("_EmissionColor", color.linear * .9f);
            }
            return _paints[ink] = paint;
        }

        internal Mesh Shape(Form form)
        {
            if (_shapes.TryGetValue(form, out var cached) && cached != null) return cached;
            var corners = new List<Vector3>();
            void Face(Vector3 a, Vector3 b, Vector3 c)
            {
                corners.Add(a);
                corners.Add(b);
                corners.Add(c);
            }

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Face(a, b, c);
                Face(c, d, a);
            }

            if (form == Form.Wave)
            {
                const int sections = 38;
                Vector3 Edge(int i) => new(Mathf.Sin(i * 2f * Mathf.PI / sections), 0,
                    Mathf.Cos(i * 2f * Mathf.PI / sections));
                for (int i = 0; i < sections; ++i)
                {
                    // Brief gaps let the expanding ring break up before it vanishes.
                    if (i % 9 == 6) continue;
                    var a = Edge(i);
                    var b = Edge(i + 1);
                    var c = a * .948f + Vector3.up * .025f;
                    var d = b * .948f + Vector3.up * .025f;
                    Quad(a, b, d, c);
                    Quad(c, d, b, a);
                }
            }
            else if (form == Form.Box)
            {
                for (int i = 0; i < 3; ++i)
                {
                    var r = i == 0 ? Quaternion.identity : i == 1 ? Quaternion.Euler(0,90,0) : Quaternion.Euler(90,0,0);
                    var a = r * new Vector3(1, 1, 1);
                    var b = r * new Vector3(-1, 1, 1);
                    var c = r * new Vector3(-1, -1, 1);
                    var d = r * new Vector3(1, -1, 1);
                    Quad(a, b, c, d);
                    Quad(-d, -c, -b, -a);
                }
            }
            else
            {
                int count = form == Form.Puff ? 8 : 5;
                float low = form == Form.Dart ? -.26f : -.45f;
                float high = form == Form.Dart ? -.14f : .36f;
                Vector3 Vertex(int i, bool upper)
                {
                    float a = (i + (upper ? .42f : 0f)) * 2f * Mathf.PI / count;
                    float w = upper && form == Form.Tongue ? .51f : .91f + .09f * Mathf.Sin(i * 13.1f);
                    return new Vector3(w * Mathf.Sin(a), upper ? high : low, w * Mathf.Cos(a));
                }
                var tip = form == Form.Tongue ? new Vector3(.52f, 1.35f, -.12f) : Vector3.up;
                for (int i = 0; i < count; ++i)
                {
                    var a = Vertex(i, false);
                    var b = Vertex((i + 1) % count, false);
                    var c = Vertex((i + 1) % count, true);
                    var d = Vertex(i, true);
                    Face(a, Vector3.down, b);
                    Quad(a, b, c, d);
                    Face(d, c, tip);
                }
            }

            var vertices = corners.ToArray();
            var indices = new int[vertices.Length];
            var uv = new Vector2[vertices.Length];
            for (int i = 0; i < indices.Length; ++i)
            {
                indices[i] = i;
                uv[i] = new Vector2(.5f, .5f + .5f * vertices[i].y);
            }
            var mesh = new Mesh { name = "Schedule 2 " + form };
            _shapes[form] = mesh;
            GameBridge.SetUnityArray(mesh, "vertices", vertices);
            GameBridge.SetUnityArray(mesh, "uv", uv);
            GameBridge.SetUnityArray(mesh, "triangles", indices);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Dispose()
        {
            foreach (var mesh in _shapes.Values) if (mesh != null) Object.Destroy(mesh);
            foreach (var paint in _paints.Values) if (paint != null) Object.Destroy(paint);
            foreach (var ramp in _ramps) if (ramp != null) Object.Destroy(ramp);
            _ramps.Clear();
            _shapes.Clear();
            _paints.Clear();
        }
    }
}
