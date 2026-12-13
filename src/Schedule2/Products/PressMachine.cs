using System;
using System.Collections.Generic;
using Schedule2.Core.Lab;
using Schedule2.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Products
{
    // Dimensions are in the imported pill_press mesh's local space. The ram
    // telescopes out of its fixed sleeve. The crank pivots on the existing hub.
    internal sealed class PressMachine : IDisposable
    {
        internal static readonly Vector3 Eye = new(-.61f, 1.65f, 1.26f);
        internal static readonly Vector3 Focus = new(-.035f, 1.37f, .09f);
        internal const float FieldOfView = 46;
        private static readonly Vector3 Die = new(.151f, 1.127f, .118f);
        private static readonly Vector3 Axle = new(-.211f, 1.431f, -.079f);
        private const float Start = -122f, Arc = 244f;
        private enum Paint { Iron, Rubber, Steel, Chrome, Brass, Yellow, Paper, Red, Green, Pink }
        private static readonly int[] Colors = { 0x28323a, 0x181b24, 0x667481, 0xc0d1d7, 0xb16a27,
            0xffb637, 0xfff6d9, 0xfa523c, 0x43d267, 0xff8f86 };
        private readonly List<Object> _resources = new();
        private readonly List<Vector3> _points = new();
        private readonly List<Vector2> _uv = new();
        private readonly Transform _root, _lever, _needle, _ram, _tablets;
        private readonly Material _paint;
        private bool _struck;
        private float _height = 1;

        internal PressMachine(Transform model)
        {
            _root = Node(model, "Press mechanism", Vector3.zero);
            try
            {
                _paint = Finish();
                var gauge = Node(_root, "Pressure dial", new Vector3(-.45f, 1.433f, -.022f));
                gauge.localRotation = Quaternion.Euler(-11, -9, 0);
                Cylinder(Vector3.zero, Vector3.down, 0, .278f, .026f, Paint.Steel);
                Cylinder(Vector3.zero, Vector3.down, .164f, .202f, .036f, Paint.Brass);
                Cylinder(Vector3.zero, Vector3.forward, -.052f, .026f, .146f, Paint.Iron, 32);
                Cylinder(Vector3.zero, Vector3.forward, .025f, .04f, .14f, Paint.Chrome, 32);
                Cylinder(Vector3.zero, Vector3.forward, .04f, .043f, .132f, Paint.Rubber, 32);
                Cylinder(Vector3.zero, Vector3.forward, .043f, .045f, .125f, Paint.Iron, 32);
                for (int i = 0; i < 64; i++)
                {
                    Vector3 a = Ray(i / 64f);
                    Vector3 b = Ray((i + 1) / 64f);
                    var z = Vector3.forward * .046f;
                    Paint color = i < PressStroke.GreenStart * 64 ? Paint.Steel :
                        i < PressStroke.GreenEnd * 64 ? Paint.Green : Paint.Red;
                    Quad(z + a * .093f, z + a * .115f, z + b * .115f, z + b * .093f, color);
                    if (i % 2 == 0)
                        Cylinder(z + Vector3.forward * .002f, a, i % 8 == 0 ? .072f : .084f, .093f,
                            i % 8 == 0 ? .0031f : .0015f, Paint.Paper, 4);
                }
                Mount(gauge);
                _needle = Node(gauge, "Pressure", new Vector3(0, 0, .054f));
                Cylinder(Vector3.zero, Vector3.up, -.026f, .106f, .005f, Paint.Yellow, 6);
                Cylinder(Vector3.zero, Vector3.forward, -.005f, .008f, .015f, Paint.Iron);
                Cylinder(Vector3.zero, Vector3.forward, .008f, .01f, .007f, Paint.Brass);
                Mount(_needle);

                _lever = Node(_root, "Lever", Axle);
                Cylinder(Vector3.zero, Vector3.left, -.021f, .055f, .055f, Paint.Iron, 8);
                Cylinder(Vector3.zero, Vector3.left, .055f, .063f, .035f, Paint.Chrome, 6);
                var socket = Vector3.left * .024f;
                Cylinder(socket, Vector3.forward, 0, .13f, .03f, Paint.Brass, 8);
                Cylinder(socket, Vector3.forward, .13f, .458f, .019f, Paint.Chrome, 8);
                var grip = socket + Vector3.forward * .452f;
                Cylinder(grip, Vector3.left, -.026f, .204f, .037f, Paint.Iron);
                Cylinder(grip, Vector3.left, -.032f, -.012f, .044f, Paint.Yellow);
                Cylinder(grip, Vector3.left, .19f, .213f, .044f, Paint.Yellow);
                for (int i = 0; i < 8; i++)
                    Cylinder(grip, Vector3.left, i * .024f, i * .024f + .016f, .04f, Paint.Rubber);
                Mount(_lever);

                _ram = Node(_root, "Punch", Die + Vector3.up * .119f);
                Cylinder(Vector3.zero, Vector3.up, 0, .014f, .075f, Paint.Chrome, 10);
                Cylinder(Vector3.zero, Vector3.up, .014f, .027f, .063f, Paint.Iron, 10);
                Cylinder(Vector3.zero, Vector3.up, .027f, .143f, .033f, Paint.Chrome, 8);
                Cylinder(Vector3.zero, Vector3.up, .04f, .055f, .038f, Paint.Brass, 8);
                Mount(_ram);
                _tablets = Node(_root, "Die inserts", Die);
                foreach (float x in new[] { -.023f, .023f })
                foreach (float z in new[] { -.023f, .023f })
                {
                    var seat = new Vector3(x, 0, z);
                    Cylinder(seat, Vector3.up, .001f, .023f, .02f, Paint.Pink, 10);
                    Cylinder(seat, Vector3.up, .023f, .026f, .018f, Paint.Paper, 10);
                    Cylinder(seat + Vector3.up * .026f, Vector3.right, -.014f, .014f, .0016f, Paint.Pink, 4);
                }
                Mount(_tablets);
            }
            catch { Dispose(); throw; }
        }

        private static Vector3 Ray(float t) => Quaternion.AngleAxis(Start + t * Arc, Vector3.forward) * Vector3.up;

        internal void Move(PressStroke stroke)
        {
            if (_root == null) return;
            float travel = stroke.Travel;
            _lever.localRotation = Quaternion.Euler(Mathf.Lerp(-39, 21, travel), 0, 0);
            _needle.localRotation = Quaternion.AngleAxis(Start + Arc * stroke.Pressure, Vector3.forward);
            float gap = Mathf.Lerp(.119f, .012f, travel);
            _ram.localPosition = Die + Vector3.up * gap;
            _height = Mathf.Min(_height, gap / .027f);
            _tablets.localScale = new Vector3(1, _height, 1);
            if (stroke.Phase != PressPhase.Returning) return;
            if (travel >= .97f && !_struck)
            {
                _struck = true;
                try { Strike(); }
                catch (Exception error) { ClinicUI.ReportFailure("Playing press sound", error); }
            }
            // Slide the stamped pieces out over the lip as the punch lifts.
            if (_struck)
                _tablets.localPosition = Die + new Vector3(0, -.117f, .18f) * (1 - travel);
        }

        private void Strike()
        {
            const int rate = 22050;
            var samples = new float[rate / 4];
            var noise = new System.Random(91);
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)rate;
                float ring = Mathf.Sin(t * 4781) * .18f + Mathf.Sin(t * 7923) * .1f;
                samples[i] = .41f * Mathf.Sin(t * 660) * Mathf.Exp(-35 * t) + ring * Mathf.Exp(-22 * t)
                    + ((float)noise.NextDouble() - .5f) * Mathf.Exp(-138 * t);
            }
            var audio = _root.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = .8f;
            audio.volume = .28f;
            audio.clip = Keep(PcmAudio.Create("Press strike", samples, rate));
            audio.Play();
        }

        private T Keep<T>(T value) where T : Object { _resources.Add(value); return value; }

        private static Transform Node(Transform parent, string name, Vector3 position)
        {
            var node = new GameObject(name) { layer = parent.gameObject.layer }.transform;
            node.SetParent(parent, false);
            node.localPosition = position;
            return node;
        }

        private Material Finish()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")
                ?? throw new InvalidOperationException("Press shader missing.");
            var paint = Keep(new Material(shader) { name = "Press enamel" });
            var map = Keep(new Texture2D(Colors.Length, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point });
            for (int i = 0; i < Colors.Length; i++)
            {
                int c = Colors[i];
                map.SetPixel(i, 0, new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255));
            }
            map.Apply(false, true);
            paint.SetTexture(paint.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex", map);
            if (paint.HasProperty("_EmissionMap") && paint.HasProperty("_EmissionColor"))
            {
                paint.SetTexture("_EmissionMap", map);
                paint.SetColor("_EmissionColor", Color.white * .23f);
                paint.EnableKeyword("_EMISSION");
            }
            return paint;
        }

        private void Mount(Transform node)
        {
            var mesh = Keep(new Mesh { name = node.name });
            int[] indices = new int[_points.Count];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
            GameBridge.SetUnityArray(mesh, "vertices", _points.ToArray());
            GameBridge.SetUnityArray(mesh, "uv", _uv.ToArray());
            GameBridge.SetUnityArray(mesh, "triangles", indices);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            node.gameObject.AddComponent<MeshRenderer>().sharedMaterial = _paint;
            _points.Clear();
            _uv.Clear();
        }

        private void Cylinder(Vector3 origin, Vector3 axis, float start, float end, float radius,
            Paint paint, int sides = 12)
        {
            var side = Vector3.Cross(Mathf.Abs(axis.y) > .9f ? Vector3.right : Vector3.up, axis).normalized * radius;
            var a = origin + axis * start;
            var b = origin + axis * end;
            for (int i = 0; i < sides; i++)
            {
                var u = Quaternion.AngleAxis(i * 360f / sides, axis) * side;
                var v = Quaternion.AngleAxis((i + 1) * 360f / sides, axis) * side;
                Quad(a + u, a + v, b + v, b + u, paint);
                Triangle(a, a + v, a + u, paint);
                Triangle(b, b + u, b + v, paint);
            }
        }

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Paint paint)
        {
            Triangle(a, b, c, paint);
            Triangle(a, c, d, paint);
        }

        private void Triangle(Vector3 a, Vector3 b, Vector3 c, Paint paint)
        {
            _points.Add(a); _points.Add(b); _points.Add(c);
            var uv = new Vector2(((int)paint + .5f) / Colors.Length, .5f);
            _uv.Add(uv); _uv.Add(uv); _uv.Add(uv);
        }

        public void Dispose()
        {
            if (_root != null) { _root.gameObject.SetActive(false); Object.Destroy(_root.gameObject); }
            foreach (var resource in _resources) if (resource != null) Object.Destroy(resource);
            _resources.Clear();
        }
    }
}
