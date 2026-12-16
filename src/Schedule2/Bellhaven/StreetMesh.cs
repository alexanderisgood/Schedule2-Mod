using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Bellhaven
{
    // Flat faces share a point-filtered palette. Split spatially so Unity can cull
    // distant blocks. Individual window panes, roof tiles and railings cost no objects.
    internal sealed partial class StreetMesh : IDisposable
    {
        private const int Ink = 0, Slate = 1, Steel = 2, Chalk = 3, Glass = 4, Wood = 5, Oak = 6,
            Sand = 7, Red = 8, Copper = 9, Mustard = 10, Teal = 11, Turquoise = 12, Jade = 13,
            Leaf = 14, Lime = 15, Plum = 16, Berry = 17, Blue = 18, Denim = 19, Road = 20,
            Paving = 21, Stone = 22, Cream = 23, Warm = 24, Pink = 25, Ice = 26, Lemon = 27,
            Moss = 28, Grass = 29, Straw = 30, Blush = 31, Mauve = 32, Terracotta = 33,
            Tar = 34, Rust = 35, Khaki = 36, Sea = 37, Wave = 38, Shallows = 39,
            Pine = 40, Apple = 41, Tile = 42, Brick = 43, Clay = 44, Mortar = 45, Gold = 46,
            Mint = 47, Lilac = 48, Pebble = 49, Canvas = 50, Powder = 51, Bark = 52, Rock = 53,
            Aqua = 54, Sky = 55, Magenta = 56, Wine = 57, Delft = 58, Truffle = 59;
        private static readonly int[] Palette =
        {
            0x202739,0x394658,0x788692,0xf2e6cc,0x315970,0x74483a,0xbc7950,
            0xd8ae7d,0xac4439,0xe16c45,0xe3aa3d,0x186164,0x3ea7a2,0x28614c,
            0x56904d,0x9abb5a,0x4a375c,0xb64668,0x41688e,0x678aa4,0x4e555e,
            0xc0b7a4,0x928c82,0xffdaa1,0xffbf68,0xff5480,0x76fbdf,0xffea82,
            0x81975a,0x9cac64,0xd5bd77,0xde9178,0x967087,0xab503a,0x3c4553,0x924338,
            0xc1a480,0x225573,0x59a8ac,0x347e8b,0x204845,0x79a544,0x526677,0xa45944,
            0xbd7759,0xb4a08a,0xf4ad31,0x85b499,0xc790bc,0x7a7777,0xe1cda4,0x74969c,
            0x664035,0x565669,0x459e9f,0x84c6d7,0xcc5583,0x6e3154,0x2c4973,0x473643
        };

        private readonly Transform _root;
        private readonly List<Object> _assets = new();
        private readonly Material _paint;
        private readonly Material _glow;
        private readonly List<Vector3> _lampSites = new();
        private readonly List<Light> _lights = new();
        private readonly float[] _distance = new float[4];
        private readonly Vector3[] _nearest = new Vector3[4];
        private Vector3 _lastPlayer = Vector3.positiveInfinity;
        private readonly List<(Vector3 at, Vector3 normal, GameObject obj, bool visible)> _signs = new();
        internal StreetMesh(Transform root)
        {
            _root = root;
            for (int i = 0; i < _batches.Length; i++) _batches[i] = new Batch();
            ReadFinishes();
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")
                ?? throw new InvalidOperationException("Missing world shader");
            _paint = new Material(shader) { name = "Bellhaven • enamel" };
            _assets.Add(_paint);
            var colors = new Texture2D(Palette.Length, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var lamps = new Texture2D(Palette.Length, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            _assets.Add(colors);
            _assets.Add(lamps);
            for (int i = 0; i < Palette.Length; i++)
            {
                int rgb = Palette[i];
                Color32 c = new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                colors.SetPixel(i, 0, c);
                lamps.SetPixel(i, 0, i >= Warm && i <= Lemon ? (Color)c : Color.black);
            }
            colors.Apply(false, true);
            lamps.Apply(false, true);
            _paint.SetTexture(_paint.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex", colors);
            if (_paint.HasProperty("_Smoothness")) _paint.SetFloat("_Smoothness", .08f);
            if (_paint.HasProperty("_Glossiness")) _paint.SetFloat("_Glossiness", .08f);
            _glow = new Material(_paint) { name = "Bellhaven • marquee" };
            _assets.Add(_glow);
            if (_glow.HasProperty("_EmissionMap") && _glow.HasProperty("_EmissionColor"))
            {
                _glow.EnableKeyword("_EMISSION");
                _glow.SetTexture("_EmissionMap", lamps);
                _glow.SetColor("_EmissionColor", Color.white * 1.25f);
            }
        }

        private Transform Node(string name, Vector3 pos)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(_root, false);
            obj.transform.localPosition = pos;
            return obj.transform;
        }

        private Transform Flush(string name, bool illuminated = true, bool ground = false, bool collisionOnly = false,
            bool holdMasonry = false, bool moving = false, bool castShadows = true)
        {
            Transform? first = null;
            foreach (var batch in _batches)
            {
                if (batch.Vertices.Count == 0 || (holdMasonry && batch.Shared != null)) continue;
                var mesh = new Mesh { name = name };
                _assets.Add(mesh);
                if (batch.Vertices.Count >= 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                GameBridge.SetUnityArray(mesh, "vertices", batch.Vertices.ToArray());
                if (!collisionOnly) GameBridge.SetUnityArray(mesh, "uv", batch.UV.ToArray());
                GameBridge.SetUnityArray(mesh, "triangles", batch.Indices.ToArray());
                mesh.RecalculateBounds();
                var node = Node(name, Vector3.zero);
                first ??= node;
                var go = node.gameObject;
                if (ground) go.AddComponent<MeshCollider>().sharedMesh = mesh;
                if (!collisionOnly)
                {
                    mesh.RecalculateNormals();
                    if (batch.Shared != null) mesh.RecalculateTangents();
                    var filter = go.AddComponent<MeshFilter>();
                    filter.sharedMesh = mesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = batch.Shared ?? (illuminated ? _glow : _paint);
                    renderer.allowOcclusionWhenDynamic = false;
                    if (!castShadows) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (_islandPass)
                    {
                        _islandVisuals.Add(renderer);
                        if (!moving && castShadows && !ground)
                            _blocks.Add(new Block(renderer,filter,mesh,DistantMesh(batch,name)));
                    }
                    if (!ground) mesh.UploadMeshData(true);
                }
                batch.Vertices.Clear();
                batch.UV.Clear();
                batch.Indices.Clear();
                batch.Detail.Clear();
            }
            return first ?? throw new InvalidOperationException("Empty Bellhaven mesh " + name);
        }

        // Use the same street-local frame for a shop, all of its trim, text
        // and physics. Mesh vertices remain batched in island coordinates.
        private Quaternion _basis = Quaternion.identity;
        private Vector3 _pivot;
        private void Frame(float x=0, float z=0, float yaw=0, float y=0)
        {
            _pivot = new Vector3(x,y,z);
            _basis = Quaternion.Euler(0,yaw,0);
        }
        private Vector3 WorldPoint(float x,float y,float z) => _pivot + _basis * new Vector3(x,y,z);
        private void LightAt(float x,float y,float z) => _lampSites.Add(WorldPoint(x,y,z));

        private Transform Solid(string name, Vector3 pos, Vector3 size)
        {
            var node = Node(name, _pivot + _basis * pos);
            node.localRotation = _basis;
            node.gameObject.AddComponent<BoxCollider>().size = size;
            return node;
        }

        private void Box(float x, float y, float z, float w, float h, float d, int c, bool solid = false,
            float yaw = 0, float roll = 0, float pitch = 0, Finish finish = Finish.Paint, bool bottom = true)
        {
            int start = _batches[0].Vertices.Count;
            var o = WorldPoint(x, y, z);
            var rot = pitch == 0 && yaw == 0 && roll == 0 ? _basis : _basis * Quaternion.Euler(pitch, yaw, roll);
            var r = rot * new Vector3(w * .5f, 0, 0);
            var u = rot * new Vector3(0, h * .5f, 0);
            var f = rot * new Vector3(0, 0, d * .5f);
            Face(c, o-r-u-f, o-r+u-f, o+r+u-f, o+r-u-f, finish);
            Face(c, o+r-u+f, o+r+u+f, o-r+u+f, o-r-u+f, finish);
            Face(c, o+r-u-f, o+r+u-f, o+r+u+f, o+r-u+f, finish);
            Face(c, o-r-u+f, o-r+u+f, o-r+u-f, o-r-u-f, finish);
            Face(c, o-r+u-f, o-r+u+f, o+r+u+f, o+r+u-f, finish);
            if (bottom) Face(c, o-r-u+f, o-r-u-f, o+r-u-f, o+r-u+f, finish);
            if (!solid && finish == Finish.Paint && Mathf.Max(w*h,Mathf.Max(w*d,h*d))<.26f)
                _batches[0].Detail.Add((start,_batches[0].Vertices.Count));
            if (solid) Solid("Bellhaven structure", new Vector3(x,y,z), new Vector3(w, h, d)).localRotation = rot;
        }

        private void Drum(float x, float y, float z, float radius, float top, float h, int c, int sides = 10, bool bottom = true)
        {
            int start = _batches[0].Vertices.Count;
            var a = WorldPoint(x, y, z);
            var b = a + Vector3.up * h;
            Vector3 prev = Vector3.right;
            for (int i = 1; i <= sides; i++)
            {
                float angle = i * Mathf.PI * 2 / sides;
                var next = i == sides ? Vector3.right : new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                if (top == 0) Face(c, a + prev * radius, b, a + next * radius);
                else
                {
                    if (radius == 0) Face(c, a, b + prev * top, b + next * top);
                    else Face(c, a + prev * radius, b + prev * top, b + next * top, a + next * radius);
                }
                // A fan from the rim needs two fewer triangles per cap. Leave
                // off the underside of structures rooted in ground or seabed.
                if (i > 1 && i < sides)
                {
                    if (top > 0) Face(c, b + Vector3.right * top, b + next * top, b + prev * top);
                    if (bottom && radius > 0) Face(c, a + Vector3.right * radius, a + prev * radius, a + next * radius);
                }
                prev = next;
            }
            if (radius<.36f && top<.36f && h<1.1f)
                _batches[0].Detail.Add((start,_batches[0].Vertices.Count));
        }

        private void Label(float x, float y, float z, float w, float h, string text, int front = -1, bool side = false)
        {
            var face = Properties.BunkerGarage.Lettering(_root, text, WorldPoint(x, y, z),
                _basis * Quaternion.Euler(0, (front < 0 ? 0 : 180) + (side ? 90 : 0), 0), new Vector2(w, h), text.ToUpperInvariant());
            if (face == null) return;
            var obj = face.transform.parent.gameObject;
            _signs.Add((obj.transform.position, -obj.transform.forward, obj, false));
            obj.SetActive(false);
        }

        // Share four shadowless lamps across the entire island.
        private bool _outOfRange;

        internal void Refresh(Vector3 player)
        {
            bool distant = player.x < Core.Bellhaven.BellhavenPlan.RoadStart - 75;
            if (distant && _outOfRange) return;
            if ((player - _lastPlayer).sqrMagnitude < 1) return;
            _outOfRange = distant;
            _lastPlayer = player;
            RefreshBlocks(player);
            for (int i=0; i<_signs.Count; i++)
            {
                var (at, normal, sign, visible) = _signs[i];
                var delta = player-at;
                float range = visible ? 43 : 40;
                bool show = delta.sqrMagnitude < range*range && Vector3.Dot(delta,normal)>-1.5f;
                if (show == visible || sign == null) continue;
                sign.SetActive(show);
                _signs[i] = (at, normal, sign, show);
            }
            var local = player - _root.position;
            int active = 0;
            foreach (var pos in _lampSites)
            {
                float distance = (pos - local).sqrMagnitude;
                if (distance > 21 * 21) continue;
                int i = active;
                while (i > 0 && distance < _distance[i - 1])
                {
                    if (i < _lights.Count)
                    {
                        _nearest[i] = _nearest[i-1];
                        _distance[i] = _distance[i-1];
                    }
                    i--;
                }
                if (i == _lights.Count) continue;
                _nearest[i] = pos;
                _distance[i] = distance;
                if (active < _lights.Count) active++;
            }
            for (int i = 0; i < active; i++)
            {
                var light = _lights[i];
                if (light.transform.localPosition != _nearest[i]) light.transform.localPosition = _nearest[i];
                if (!light.enabled) light.enabled = true;
            }
            for (int i=active; i<_lights.Count; i++)
                if (_lights[i].enabled) _lights[i].enabled = false;
        }

        public void Dispose()
        {
            foreach (var item in _assets) if (item != null) Object.Destroy(item);
            _assets.Clear();
        }
    }
}
