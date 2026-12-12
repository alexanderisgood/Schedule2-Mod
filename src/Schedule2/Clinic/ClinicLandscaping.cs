using System;
using System.Collections.Generic;
using System.Reflection;
using S1API.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Schedule2.Clinic
{
    internal sealed class ClinicLandscaping : IDisposable
    {
        private static readonly Log Logger = new Log("Schedule2.Clinic");
        private static readonly PropertyInfo? ActiveTerrains = typeof(Terrain).GetProperty("activeTerrains");
        private static readonly PropertyInfo? TreeInstances = typeof(TerrainData).GetProperty("treeInstances");
        private static readonly MethodInfo? GetSupportedLayers = typeof(TerrainData).GetMethod("GetSupportedLayers",
            new[] { typeof(int), typeof(int), typeof(int), typeof(int) });
        private static readonly MethodInfo? GetRoots = typeof(Scene).GetMethod("GetRootGameObjects", Type.EmptyTypes);
        private static readonly MemberInfo? TreePosition =
            (MemberInfo?)typeof(TreeInstance).GetField("position") ?? typeof(TreeInstance).GetProperty("position");
        private readonly ClinicInstancedTrees _instancedTrees = new ClinicInstancedTrees();
        private readonly List<GameObject> _hiddenObjects = new List<GameObject>();
        private readonly List<(Terrain Terrain, TerrainData Data, object Instances)> _terrainTrees =
            new List<(Terrain, TerrainData, object)>();
        private readonly List<(Terrain Terrain, TerrainData Data, int X, int Z, int Layer, int[,] Removed)> _terrainDetails = new();

        internal void ClearFor(ClinicSite site)
        {
            foreach (GameObject obj in site.DisplacedLandscaping)
                Hide(obj);
            if (!site.AdjustLandscaping) return;
            ClearTrees(site.Position, point => WithinPlot(point, site), "clinic");
            var inverse = Quaternion.Inverse(site.Facing);
            ClearGroundCover(site.Position, 7.5f, point =>
            {
                Vector3 local = inverse * (point - site.Position);
                // Include grass blades that lean across the slab and steps.
                return Mathf.Abs(local.x) <= 5.35f && Mathf.Abs(local.z) <= 3.35f ||
                    Mathf.Abs(local.x) <= 1.5f && local.z >= -5.03f && local.z < -3f;
            }, "clinic");
        }

        internal void ClearGroundCover(Vector3 position, float radius, Func<Vector3, bool> overlaps, string location)
        {
            try
            {
                int removed = 0;
                if (ActiveTerrains?.GetValue(null) is IEnumerable<Terrain> terrains)
                    foreach (Terrain terrain in terrains)
                        removed += ClearTerrainDetails(terrain, position, radius, overlaps);
                Logger.Msg($"Cleared {removed} grass density samples at the {location}.");
            }
            catch (Exception exception)
            {
                Logger.Warning($"Could not clear grass at the {location}: {exception.GetBaseException().Message}");
            }
        }

        internal void ClearTrees(Vector3 position, Func<Vector3, bool> overlaps, string location,
            Func<Vector3, bool>? onPaving = null)
        {
            var scene = SceneManager.GetSceneByName("Main");
            if (GetRoots?.Invoke(scene, null) is IEnumerable<GameObject> roots)
                foreach (GameObject root in roots)
                    ClearSceneTrees(root.transform, overlaps, onPaving);

            int removedTrees = 0;
            try
            {
                if (ActiveTerrains?.GetValue(null) is IEnumerable<Terrain> terrains)
                    foreach (Terrain terrain in terrains)
                        removedTrees += ClearTerrainTrees(terrain, position, overlaps);
            }
            catch (Exception exception)
            {
                Logger.Warning($"Could not clear terrain trees at the {location}: {exception.GetBaseException().Message}");
            }

            _instancedTrees.ClearFor(overlaps, onPaving);
            Logger.Msg($"Cleared {_hiddenObjects.Count} landscaping objects and {removedTrees} terrain trees at the {location}.");
        }

        private void ClearSceneTrees(Transform node, Func<Vector3, bool> overlaps, Func<Vector3, bool>? onPaving)
        {
            if (!node.gameObject.activeInHierarchy) return;
            var point = node.position;
            if (overlaps(point))
            {
                // Westville keeps the sound collider separate from its tree.
                // At the motor pool it otherwise remains inside the open lift
                // doorway and occupies the van's corner even on a clear apron.
                if (GameBridge.MapTreeSound(node) is { } sound &&
                    node.GetComponent<Collider>() is { } audio && audio.attachedRigidbody == null)
                {
                    Hide(sound.gameObject);
                    Logger.Msg($"Cleared tree sound on the building plot at {point:F2}.");
                    return;
                }
                bool paving = onPaving?.Invoke(point) == true;
                // Pump 03 meets the rock seam at the LOD0 collider. Its pivot is
                // below the paving. Hide the one rock, including its distant LODs,
                // while this entrance is installed. Dispose restores the group.
                if (paving && node.name == "Rock3_LOD0" && node.parent is { } rock &&
                    rock.name == "Rock3 (20)" && rock.parent?.name == "Rocks" &&
                    rock.parent.parent?.name == "Hyland Point")
                {
                    Hide(rock.gameObject);
                    return;
                }
                if (ClinicSite.IsLandscapePropName(node.name) || paving && IsGroundProp(node.name))
                {
                    Hide(node.gameObject);
                    return;
                }
            }
            for (int index = 0; index < node.childCount; index++)
                ClearSceneTrees(node.GetChild(index), overlaps, onPaving);
        }

        private static bool IsGroundProp(string name)
        {
            int end = name.IndexOfAny(new[] { ' ', '_', '(', '.' });
            string kind = (end < 0 ? name : name.Substring(0, end)).ToLowerInvariant();
            return kind is "rock" or "stone" or "pebble" or "grass" or "tuft";
        }

        private int ClearTerrainTrees(Terrain terrain, Vector3 position, Func<Vector3, bool> overlaps)
        {
            if (terrain == null || terrain.gameObject.scene.name != "Main" ||
                TreeInstances == null || TreePosition == null) return 0;
            TerrainData data = terrain.terrainData;
            if (data == null || data.treeInstanceCount == 0) return 0;
            Vector3 origin = terrain.transform.position;
            Vector3 size = data.size;
            const float margin = 14f;
            if (position.x < origin.x - margin || position.x > origin.x + size.x + margin ||
                position.z < origin.z - margin || position.z > origin.z + size.z + margin) return 0;

            if (TreeInstances.GetValue(data) is not IEnumerable<TreeInstance> original) return 0;
            var remaining = new List<TreeInstance>(data.treeInstanceCount);
            int removed = 0;
            foreach (TreeInstance tree in original)
            {
                object? value = TreePosition is FieldInfo field ? field.GetValue(tree) : ((PropertyInfo)TreePosition).GetValue(tree);
                if (value is Vector3 normalized && overlaps(origin + Vector3.Scale(normalized, size)))
                    removed++;
                else
                    remaining.Add(tree);
            }
            if (removed == 0) return 0;

            TreeInstance[] trees = remaining.ToArray();
            // The setter accepts TreeInstance[] on Mono and an IL2CPP array on native Windows.
            object? replacement = TreeInstances.PropertyType.IsArray ? trees :
                Activator.CreateInstance(TreeInstances.PropertyType, new object[] { trees });
            _terrainTrees.Add((terrain, data, original));
            TreeInstances.SetValue(data, replacement);
            terrain.Flush();
            return removed;
        }

        private int ClearTerrainDetails(Terrain terrain, Vector3 position, float radius, Func<Vector3, bool> overlaps)
        {
            if (terrain == null || terrain.gameObject.scene.name != "Main") return 0;
            TerrainData data = terrain.terrainData;
            if (data == null || data.detailWidth == 0 || data.detailHeight == 0) return 0;

            Vector3 origin = terrain.GetPosition();
            float cellWidth = data.size.x / data.detailWidth;
            float cellDepth = data.size.z / data.detailHeight;
            int x = Mathf.Max(0, Mathf.FloorToInt((position.x - radius - origin.x) / cellWidth));
            int z = Mathf.Max(0, Mathf.FloorToInt((position.z - radius - origin.z) / cellDepth));
            int width = Mathf.Min(data.detailWidth, Mathf.CeilToInt((position.x + radius - origin.x) / cellWidth)) - x;
            int height = Mathf.Min(data.detailHeight, Mathf.CeilToInt((position.z + radius - origin.z) / cellDepth)) - z;
            if (width <= 0 || height <= 0) return 0;

            var layers = GetSupportedLayers?.Invoke(data, new object[] { x, z, width, height }) as IEnumerable<int>
                ?? throw new MissingMethodException("TerrainData.GetSupportedLayers");
            int removed = 0;
            foreach (int layer in layers)
            {
                int[,] densities = ClinicTerrainDetailLayer.Read(data, x, z, width, height, layer);
                int[,] cleared = new int[height, width];
                int layerCount = 0;
                for (int row = 0; row < height; row++)
                for (int column = 0; column < width; column++)
                {
                    int density = densities[row, column];
                    if (density == 0) continue;
                    var world = origin + new Vector3((x + column + 0.5f) * cellWidth, 0f, (z + row + 0.5f) * cellDepth);
                    if (!overlaps(world)) continue;
                    cleared[row, column] = density;
                    densities[row, column] = 0;
                    layerCount++;
                }
                if (layerCount == 0) continue;
                ClinicTerrainDetailLayer.Write(data, x, z, layer, densities);
                _terrainDetails.Add((terrain, data, x, z, layer, cleared));
                removed += layerCount;
            }
            if (removed > 0) terrain.Flush();
            return removed;
        }

        internal static bool WithinPlot(Vector3 world, ClinicSite site)
        {
            Vector3 local = Quaternion.Inverse(site.Facing) * (world - site.Position);
            return Mathf.Abs(local.x) < 7.45f && Mathf.Abs(local.y) < 2.2f && local.z > -5.25f && local.z < 5.7f;
        }

        private void Hide(GameObject obj)
        {
            if (obj == null || !obj.activeSelf) return;
            _hiddenObjects.Add(obj);
            obj.SetActive(false);
        }

        public void Dispose()
        {
            _instancedTrees.Dispose();
            foreach (var entry in _terrainDetails)
            {
                if (entry.Terrain == null || entry.Data == null || entry.Terrain.terrainData != entry.Data) continue;
                try
                {
                    int height = entry.Removed.GetLength(0);
                    int width = entry.Removed.GetLength(1);
                    int[,] current = ClinicTerrainDetailLayer.Read(entry.Data, entry.X, entry.Z, width, height, entry.Layer);
                    for (int z = 0; z < height; z++)
                    for (int x = 0; x < width; x++)
                        if (current[z, x] == 0 && entry.Removed[z, x] != 0)
                            current[z, x] = entry.Removed[z, x];
                    ClinicTerrainDetailLayer.Write(entry.Data, entry.X, entry.Z, entry.Layer, current);
                    entry.Terrain.Flush();
                }
                catch (Exception exception)
                {
                    Logger.Warning($"Could not restore the clinic ground cover: {exception.GetBaseException().Message}");
                }
            }
            _terrainDetails.Clear();
            for (int index = _terrainTrees.Count - 1; index >= 0; index--)
            {
                var entry = _terrainTrees[index];
                if (entry.Data != null) TreeInstances?.SetValue(entry.Data, entry.Instances);
                if (entry.Terrain != null) entry.Terrain.Flush();
            }
            _terrainTrees.Clear();
            foreach (GameObject obj in _hiddenObjects)
                if (obj != null) obj.SetActive(true);
            _hiddenObjects.Clear();
        }
    }
}
