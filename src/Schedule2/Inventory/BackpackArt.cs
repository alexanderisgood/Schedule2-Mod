using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Entities;
using Schedule2.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Inventory
{
    internal static class BackpackArt
    {
        private static readonly int[] Palette = { 0x162532, 0x23414f, 0x356373, 0x50899a, 0xe39737, 0xffca63, 0xdddaca };
        private static readonly List<Wearer> Worn = new();
        private static Mesh? _mesh;
        private static Material? _fabric;
        private static Texture2D? _swatches;

        private static Color32 ColorAt(int index)
        {
            int rgb = Palette[index];
            return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }

        private sealed class Shape
        {
            internal readonly List<Vector3> Points = new();
            internal readonly List<int> Fabric = new();

            private void Face(Vector3 a, Vector3 b, Vector3 c, int color)
            {
                Points.Add(a); Points.Add(b); Points.Add(c);
                Fabric.Add(color);
            }

            // Octagonal panels with bevelled seams. The pocket faces away from the wearer's back.
            private void Panel(int ink, float x, float y, float z, float w, float h, float d, float corner)
            {
                float a = w / 2f, b = h / 2f, bevel = Mathf.Min(corner * .4f, d * .3f);
                var ring = new[] { new Vector2(a - corner, b), new Vector2(-a + corner, b),
                    new Vector2(-a, b - corner), new Vector2(-a, -b + corner), new Vector2(-a + corner, -b),
                    new Vector2(a - corner, -b), new Vector2(a, -b + corner), new Vector2(a, b - corner) };
                Vector3 P(int i, float dz, float trim = 0f) =>
                    new(x + ring[i].x * (1 - trim / a), y + ring[i].y * (1 - trim / b), z + dz);
                for (int i = 0; i < 8; i++)
                {
                    int j = (i + 1) % 8;
                    Vector3 u = P(i, d/2), v = P(j, d/2);
                    Vector3 s = P(i, -d/2 + bevel), t = P(j, -d/2 + bevel);
                    Vector3 m = P(i, -d/2, bevel), n = P(j, -d/2, bevel);
                    Face(new Vector3(x, y, z + d/2), u, v, ink);
                    Face(u, s, t, ink); Face(t, v, u, ink);
                    Face(s, m, n, ink); Face(n, t, s, ink);
                    Face(new Vector3(x, y, z - d/2), n, m, ink);
                }
            }

            internal Shape()
            {
                Panel(0, 0, 0, .055f, .36f, .45f, .11f, .052f);
                Panel(1, 0, 0, 0, .374f, .46f, .14f, .061f);
                Panel(2, 0, 0, -.058f, .363f, .45f, .084f, .051f);
                Panel(0, 0, -.089f, -.103f, .305f, .207f, .04f, .031f);
                Panel(3, 0, -.09f, -.127f, .296f, .195f, .063f, .029f);
                Panel(1, 0, -.045f, -.161f, .275f, .013f, .008f, .003f);
                Panel(5, .093f, -.064f, -.17f, .015f, .045f, .008f, .004f);
                Panel(3, 0, .132f, -.11f, .347f, .139f, .054f, .034f);
                Panel(4, 0, .145f, -.141f, .096f, .045f, .01f, .007f);
                Panel(6, 0, .145f, -.148f, .055f, .012f, .007f, .003f);
                Panel(0, 0, .266f, .04f, .127f, .025f, .032f, .006f);
                foreach (int side in new[] { -1, 1 })
                {
                    Panel(0, side * .051f, .236f, .04f, .026f, .063f, .03f, .006f);
                    Panel(1, side * .184f, -.104f, 0, .061f, .155f, .132f, .022f);
                    Panel(4, side * .184f, -.044f, 0, .064f, .019f, .135f, .006f);
                    Panel(0, side * .095f, .09f, -.142f, .035f, .142f, .015f, .006f);
                    Panel(5, side * .095f, .047f, -.152f, .052f, .042f, .012f, .008f);
                    Panel(0, side * .095f, .047f, -.16f, .034f, .018f, .008f, .003f);
                }
            }
        }

        internal static Sprite Icon()
        {
            var shape = new Shape();
            var rotation = Quaternion.Euler(0f, -48f, 18f);
            return ItemIcon.Render("Courier Backpack", shape.Points.Select(p => rotation * p).ToArray(),
                index => ColorAt(shape.Fabric[index]));
        }

        private static void Prepare()
        {
            if (_mesh != null && _fabric != null) return;
            var shape = new Shape();
            var mesh = new Mesh { name = "Courier canvas" };
            GameBridge.SetUnityArray(mesh, "vertices", shape.Points.ToArray());
            GameBridge.SetUnityArray(mesh, "triangles", Enumerable.Range(0, shape.Points.Count).ToArray());
            GameBridge.SetUnityArray(mesh, "uv", Enumerable.Range(0, shape.Points.Count).Select(i =>
                new Vector2((shape.Fabric[i / 3] + .5f) / Palette.Length, .5f)).ToArray());
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _mesh = mesh;
            _swatches = new Texture2D(Palette.Length, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int i = 0; i < Palette.Length; i++) _swatches.SetPixel(i, 0, ColorAt(i));
            _swatches.Apply(false, true);
            _fabric = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            _fabric.SetTexture(_fabric.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex", _swatches);
            if (_fabric.HasProperty("_Smoothness")) _fabric.SetFloat("_Smoothness", .08f);
        }

        // The mesh is in metres. Some imported skeletons carry a 100x scale,
        // sometimes with different scales on each axis. Follow the animated chest
        // in world space without inheriting a single transform from the rig.
        private sealed class Wearer
        {
            internal readonly Transform Avatar;
            internal readonly GameObject Pack;
            internal bool Seen;
            private readonly Transform? _chest;

            internal Wearer(Transform avatar)
            {
                Avatar = avatar;
                var animator = avatar.GetComponentInChildren<Animator>();
                if (animator != null && animator.isHuman)
                    _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                if (_chest == null)
                    _chest = GameBridge.Hierarchy(avatar).FirstOrDefault(t =>
                        t.name is "Spine2" or "Spine.002" or "Chest" or "mixamorig:Spine2");
                Pack = new GameObject("Courier Backpack") { layer = avatar.gameObject.layer };
                Pack.AddComponent<MeshFilter>().sharedMesh = _mesh;
                Pack.AddComponent<MeshRenderer>().sharedMaterial = _fabric;
                Follow();
            }

            internal void Follow()
            {
                if (Pack == null) return;
                bool visible = Avatar != null && Avatar.gameObject.activeInHierarchy;
                if (Pack.activeSelf != visible) Pack.SetActive(visible);
                if (!visible || Avatar == null) return;
                var center = _chest != null ? _chest.position - Vector3.up * .07f :
                    Avatar.position + Vector3.up * 1.20f;
                Pack.transform.SetPositionAndRotation(center - Avatar.forward * .239f, Avatar.rotation);
            }
        }

        internal static void LateUpdate()
        {
            foreach (var wearer in Worn) wearer.Follow();
        }

        internal static void Refresh()
        {
            foreach (var wearer in Worn) wearer.Seen = false;
            foreach (var player in Player.All)
            {
                if (player == null || player.IsLocal || GameBridge.GetMember(player, "S1Player") is not { } native ||
                    GameBridge.GetMember(native, "Avatar") is not Component avatar || avatar == null ||
                    BackpackModule.Equipped(player) == null) continue;
                var root = avatar.transform;
                var wearer = Worn.Find(w => w.Avatar == root && w.Pack != null);
                if (wearer == null)
                {
                    Prepare();
                    Worn.Add(wearer = new Wearer(root));
                }
                wearer.Seen = true;
            }
            // The unparented visual also needs retiring on disconnect and avatar replacement.
            for (int i = Worn.Count - 1; i >= 0; i--)
            {
                if (Worn[i].Seen) continue;
                if (Worn[i].Pack != null) Object.Destroy(Worn[i].Pack);
                Worn.RemoveAt(i);
            }
        }

        internal static void Clear()
        {
            foreach (var wearer in Worn) if (wearer.Pack != null) Object.Destroy(wearer.Pack);
            Worn.Clear();
            if (_mesh != null) Object.Destroy(_mesh);
            if (_fabric != null) Object.Destroy(_fabric);
            if (_swatches != null) Object.Destroy(_swatches);
        }
    }
}
