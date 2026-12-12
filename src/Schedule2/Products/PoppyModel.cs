using System;
using System.Collections.Generic;
using S1API.Logging;
using Schedule2.Core.Clinic;
using UnityEngine;

namespace Schedule2.Products
{
    // Visuals only. The pot owns all placement, interactions and growth state.
    internal sealed class PoppyModel : IDisposable
    {
        private static readonly Log Logger = new Log("Schedule2.Poppies");
        private static readonly Dictionary<PoppySeed, Appearance> Styles = new();
        private static GameObject? _flowerPrefab;
        internal PoppySeed Seed => _style.Seed;
        private readonly Appearance _style;
        private readonly GameObject _plant;
        private readonly MeshFilter _filter;
        private readonly List<GameObject> _harvestHeads = new();
        private bool _disposed;

        internal static PoppyModel Create(Transform soilAnchor, int variety = 0) =>
            new PoppyModel(soilAnchor, variety switch
            {
                (int)PoppySeed.Longbloom => PoppySeed.Longbloom,
                (int)PoppySeed.Earlybird => PoppySeed.Earlybird,
                _ => PoppySeed.Common
            });

        private static Appearance StyleFor(PoppySeed seed)
        {
            if (!Styles.TryGetValue(seed, out var style))
                Styles[seed] = style = new Appearance(seed);
            return style;
        }

        private PoppyModel(Transform soilAnchor, PoppySeed seed)
        {
            _style = StyleFor(seed);
            _style.Users++;
            _plant = new GameObject(seed + " poppy") { layer = soilAnchor.gameObject.layer };
            try
            {
                // Native stages are different objects. Keep the same heading as they swap.
                _plant.transform.SetParent(soilAnchor, false);
                _filter = _plant.AddComponent<MeshFilter>();
                _plant.AddComponent<MeshRenderer>().sharedMaterial = _style.Material;
                SetGrowth(0);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // All varieties yield the same inventory item. Keep its scale on a child
        // because stored and station item templates reset the visual root.
        internal static GameObject? FlowerPrefab()
        {
            if (_flowerPrefab != null) return _flowerPrefab;
            GameObject? prefab = null;
            try
            {
                var style = StyleFor(PoppySeed.Common);
                prefab = new GameObject("Poppy Flower");
                prefab.transform.SetParent(OpioidConsumption.PrefabStorage, false);
                style.CreateFlower(prefab.transform, .63f);
                return _flowerPrefab = prefab;
            }
            catch (Exception ex)
            {
                if (prefab != null) UnityEngine.Object.Destroy(prefab);
                Logger.Warning($"Could not create the stored flower: {ex.GetBaseException().Message}");
                return null;
            }
        }

        internal GameObject AttachHarvestFlower(Transform harvestable)
        {
            var head = _style.CreateFlower(harvestable, .45f);
            _harvestHeads.Add(head);
            return head;
        }

        internal void SetGrowth(float progress, float bloomAt = .88f)
        {
            if (_disposed || _plant == null) return;
            float t = Mathf.Clamp01(progress);
            var stage = t < .37f ? PoppyGeometry.Stage.Rosette :
                t < bloomAt ? PoppyGeometry.Stage.Bud : PoppyGeometry.Stage.Flower;
            Mesh mesh = _style.MeshFor(stage);
            if (_filter.sharedMesh != mesh) _filter.sharedMesh = mesh;
            float spread = Mathf.Lerp(.27f, 1f, Mathf.Clamp01(t * 1.45f));
            float height = Mathf.Lerp(.27f, 1f, t);
            _plant.transform.localScale = new Vector3(spread, height, spread);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var head in _harvestHeads)
                if (head != null) UnityEngine.Object.Destroy(head);
            _harvestHeads.Clear();
            if (_plant != null) UnityEngine.Object.Destroy(_plant);
            // The stored flower lives across scenes under the persistent prefab root.
            if (--_style.Users != 0 || (Seed == PoppySeed.Common && _flowerPrefab != null)) return;
            Styles.Remove(Seed);
            _style.Dispose();
        }

        private sealed class Appearance : IDisposable
        {
            private readonly Dictionary<PoppyGeometry.Stage, Mesh> _meshes = new();
            private readonly Texture2D _palette;
            internal readonly PoppySeed Seed;
            internal readonly Material Material;
            internal int Users;

            internal Appearance(PoppySeed seed)
            {
                Seed = seed;
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")
                    ?? throw new InvalidOperationException("No supported plant shader is available.");
                Material = new Material(shader) { name = seed + " poppy palette" };
                var petal = seed switch
                {
                    PoppySeed.Earlybird => new Color(.94f, .49f, .26f),
                    PoppySeed.Longbloom => new Color(.65f, .42f, .69f),
                    _ => new Color(.79f, .19f, .23f)
                };
                Color[] swatches =
                {
                    new Color(.34f, .48f, .27f), new Color(.26f, .43f, .32f),
                    new Color(.36f, .54f, .39f), new Color(.51f, .61f, .34f),
                    petal, Color.Lerp(petal, new Color(1f, .86f, .76f), .23f),
                    new Color(.19f, .13f, .19f), new Color(.93f, .72f, .32f)
                };
                _palette = new Texture2D(swatches.Length, 1, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                for (int i = 0; i < swatches.Length; i++) _palette.SetPixel(i, 0, swatches[i]);
                _palette.Apply(false, true);
                Material.SetTexture(Material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex", _palette);
                if (Material.HasProperty("_Smoothness")) Material.SetFloat("_Smoothness", .08f);
                if (Material.HasProperty("_Glossiness")) Material.SetFloat("_Glossiness", .08f);
            }

            internal GameObject CreateFlower(Transform anchor, float scale)
            {
                Mesh mesh = MeshFor(PoppyGeometry.Stage.HarvestHead);
                var head = new GameObject(Seed + " harvest flower") { layer = anchor.gameObject.layer };
                head.transform.SetParent(anchor, false);
                head.transform.localScale = Vector3.one * scale;
                head.AddComponent<MeshFilter>().sharedMesh = mesh;
                head.AddComponent<MeshRenderer>().sharedMaterial = Material;
                return head;
            }

            internal Mesh MeshFor(PoppyGeometry.Stage stage)
            {
                if (_meshes.TryGetValue(stage, out var cached) && cached != null) return cached;
                var corners = new PoppyGeometry(Seed, stage).Corners;
                var vertices = new Vector3[corners.Count];
                var uv = new Vector2[corners.Count];
                var indices = new int[corners.Count];
                float step = 1f / _palette.width;
                for (int i = 0; i < corners.Count; i++)
                {
                    var (point, paint) = corners[i];
                    vertices[i] = new Vector3(point.X, point.Y, point.Z);
                    uv[i] = new Vector2(((int)paint + .5f) * step, .5f);
                    indices[i] = i;
                }
                var mesh = new Mesh { name = Seed + " poppy " + stage };
                try
                {
                    GameBridge.SetUnityArray(mesh, "vertices", vertices);
                    GameBridge.SetUnityArray(mesh, "uv", uv);
                    GameBridge.SetUnityArray(mesh, "triangles", indices);
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    return _meshes[stage] = mesh;
                }
                catch
                {
                    UnityEngine.Object.Destroy(mesh);
                    throw;
                }
            }

            public void Dispose()
            {
                foreach (var mesh in _meshes.Values) UnityEngine.Object.Destroy(mesh);
                UnityEngine.Object.Destroy(Material);
                UnityEngine.Object.Destroy(_palette);
            }
        }
    }
}
