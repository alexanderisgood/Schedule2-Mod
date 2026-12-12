using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Schedule2.Products
{
    // These two silhouettes are easy to walk around. Use real facets so the player
    // sees the backs of the crystals, and the mirror tiles turn with the ball.
    internal sealed class EffectModel : IDisposable
    {
        private readonly Mesh _mesh;
        private readonly Material _material;
        private readonly Texture2D _palette;
        private readonly Transform?[] _instances = new Transform?[12];
        private int _count, _previous;

        internal EffectModel(bool disco)
        {
            string name = disco ? "Mirror ball" : "Frost cluster";
            var geometry = new Geometry();
            if (disco) geometry.MirrorBall();
            else geometry.Crystals();
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture") ??
                Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")
                ?? throw new InvalidOperationException("No visible material for " + name);
            _mesh = new Mesh { name = name };
            _material = new Material(shader) { name = name };
            _palette = new Texture2D(geometry.Inks.Length, 1, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name + " swatches"
            };
            try
            {
                geometry.Upload(_mesh, _palette);
                _material.SetTexture(_material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex", _palette);
                if (_material.HasProperty("_EmissionMap"))
                {
                    _material.EnableKeyword("_EMISSION");
                    _material.SetTexture("_EmissionMap", _palette);
                    _material.SetColor("_EmissionColor", Color.white * .76f);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Draw(Transform root, Vector3 at, Quaternion rotation, float size)
        {
            if (size < .012f || _count >= _instances.Length) return;
            var node = _instances[_count];
            if (node == null)
            {
                var go = new GameObject(_mesh.name);
                node = _instances[_count] = go.transform;
                node.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            else if (_count >= _previous) node.gameObject.SetActive(true);
            node.SetPositionAndRotation(at, rotation);
            node.localScale = Vector3.one * size;
            _count++;
        }

        internal void End()
        {
            for (int i = _count; i < _previous; i++) _instances[i]!.gameObject.SetActive(false);
            _previous = _count;
            _count = 0;
        }

        public void Dispose()
        {
            if (_mesh != null) Object.Destroy(_mesh);
            if (_material != null) Object.Destroy(_material);
            if (_palette != null) Object.Destroy(_palette);
        }

        private sealed class Geometry
        {
            internal readonly int[] Inks =
            {
                0x291e47, 0x645db8, 0x869bff, 0xff80d6, 0xffb5ec, 0x96e8ff, 0xe4f8ff, 0xfff7ab,
                0x218ad5, 0x39bfee, 0x65dcff, 0x9ceeff, 0xc7f9ff, 0xe4fcff, 0xffffff, 0x50a7f9
            };
            private readonly List<Vector3> _points = new();
            private readonly List<Vector2> _uv = new();

            private void Face(Vector3 a, Vector3 b, Vector3 c, int ink)
            {
                _points.Add(a); _points.Add(b); _points.Add(c);
                var sample = new Vector2((ink + .5f) / Inks.Length, .5f);
                _uv.Add(sample); _uv.Add(sample); _uv.Add(sample);
            }

            private void Panel(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int ink)
            {
                Face(a, b, c, ink);
                Face(c, d, a, ink);
            }

            internal void Upload(Mesh mesh, Texture2D palette)
            {
                int[] triangles = new int[_points.Count];
                for (int i = 0; i < triangles.Length; ++i) triangles[i] = i;
                GameBridge.SetUnityArray(mesh, "vertices", _points.ToArray());
                GameBridge.SetUnityArray(mesh, "uv", _uv.ToArray());
                GameBridge.SetUnityArray(mesh, "triangles", triangles);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                for (int i = 0; i < Inks.Length; i++)
                {
                    int rgb = Inks[i];
                    palette.SetPixel(i, 0, new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255));
                }
                palette.Apply(false, true);
            }

            internal void Crystals()
            {
                Spire(Vector3.zero, 1, .214f, 0, 5);
                Spire(new Vector3(.086f, 0, .018f), .69f, .132f, -32, 41);
                Spire(new Vector3(-.08f, 0, .038f), .6f, .126f, 36, 72);
                Spire(new Vector3(.02f, 0, -.1f), .51f, .124f, 23, 105);
                Spire(new Vector3(.076f, 0, .098f), .4f, .105f, 35, -62);
            }

            private void Spire(Vector3 origin, float h, float radius, float tilt, float angle)
            {
                var rotate = Quaternion.Euler(0, angle, tilt);
                Vector3 Point(int i, float y, float width)
                {
                    float a = i * Mathf.PI / 3;
                    return origin + rotate * new Vector3(width * Mathf.Cos(a), y, width * Mathf.Sin(a));
                }
                var top = Point(0, h, 0);
                for (int i = 0; i < 6; i++)
                {
                    var a = Point(i, -.045f, radius * .36f);
                    var b = Point(i, h * .708f, radius);
                    var c = Point(i + 1, h * .708f, radius);
                    var d = Point(i + 1, -.045f, radius * .36f);
                    int ink = 8 + (i * 3 + i / 2) % 5;
                    Face(a, b, c, ink);
                    Face(c, d, a, ink == 8 ? 15 : ink - 1);
                    Face(b, top, c, 11 + i % 4);
                }
            }

            internal void MirrorBall()
            {
                const int columns = 18, rows = 10;
                static Vector3 Point(float x, float y, float radius)
                {
                    float lat = Mathf.PI * (y / rows - .5f), lon = Mathf.PI * 2 * x / columns;
                    float ring = radius * Mathf.Cos(lat);
                    return new Vector3(ring * Mathf.Cos(lon), radius * Mathf.Sin(lat), ring * Mathf.Sin(lon));
                }
                var rand = new System.Random(123);
                for (int x = 0; x < columns; x++)
                for (int y = 0; y < rows; y++)
                {
                    Panel(Point(x, y, .491f), Point(x, y + 1, .491f), Point(x + 1, y + 1, .491f),
                        Point(x + 1, y, .491f), 0);
                    int ink = rand.Next(1, 7);
                    if ((x + 3 * y) % 17 == 0) ink = 7;
                    Panel(Point(x + .043f, y + .043f, .505f), Point(x + .043f, y + .957f, .505f),
                        Point(x + .957f, y + .957f, .505f), Point(x + .957f, y + .043f, .505f), ink);
                }
            }
        }
    }
}
