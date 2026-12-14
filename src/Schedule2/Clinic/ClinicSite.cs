using System;
using System.Collections.Generic;
using System.Reflection;
using S1API.Map;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Schedule2.Clinic
{
    internal readonly struct ClinicSite
    {
        private const int Layers = Physics.DefaultRaycastLayers;
        private const float EntryDepth = 3.4f;
        private const float FloorHeight = 0.015f;
        internal const float FoundationWidth = 10.08f;
        internal const float FoundationLength = 6.08f;
        internal const float StepHeight = 0.17f;
        private const int MaxEntrySteps = 4;
        // The two loaders expose different array types for the same Unity method.
        private static readonly PropertyInfo? ActiveTerrains = typeof(Terrain).GetProperty("activeTerrains");
        private static readonly MethodInfo? OverlapBox = typeof(Physics).GetMethod("OverlapBox",
            new[] { typeof(Vector3), typeof(Vector3), typeof(Quaternion), typeof(int), typeof(QueryTriggerInteraction) });
        private static readonly MethodInfo? RaycastAll = typeof(Physics).GetMethod("RaycastAll",
            new[] { typeof(Vector3), typeof(Vector3), typeof(float), typeof(int), typeof(QueryTriggerInteraction) });
        // Public frontages near the west-side residential street and the motel block.
        private static readonly (Vector3 Entrance, float Yaw, string Address)[] StorefrontPlots =
        {
            (new Vector3(-160.25f, -3.88f, 76.75f), 270f, "Westville · opposite the Community Centre"),
            (new Vector3(-160.25f, -3.88f, 71.25f), 270f, "Westville · opposite Top Tattoo"),
            (new Vector3(-160.25f, -3.88f, 66.25f), 270f, "Westville · toward the waterfront"),
            (new Vector3(-74.45f, -3.88f, 72.20f), 20f, "Westville · near the motel"),
            (new Vector3(-55.85f, -3.88f, 58.85f), 200f, "Westville · near the Pawn Shop")
        };
        private static readonly float[] FrontageOffsets = { 0f, -1.25f, 1.25f, -2.5f, 2.5f, -4.5f, 4.5f, -6.5f, 6.5f };
        private static readonly float[] Setbacks = { 0f, 0.6f, 1.25f, 2f };
        private static readonly Vector3[] Footprint =
        {
            Vector3.zero,
            new Vector3(-4.95f, 0f, -2.9f), new Vector3(0f, 0f, -2.9f), new Vector3(4.95f, 0f, -2.9f),
            new Vector3(-4.95f, 0f, 0f), new Vector3(4.95f, 0f, 0f),
            new Vector3(-4.95f, 0f, 2.9f), new Vector3(0f, 0f, 2.9f), new Vector3(4.95f, 0f, 2.9f)
        };

        private ClinicSite(Vector3 position, Quaternion facing, string address, float entryRise, float foundationDepth,
            bool adjustLandscaping, IReadOnlyList<GameObject> displacedLandscaping)
        {
            Position = position;
            Facing = facing;
            Address = address;
            EntryRise = entryRise;
            FoundationDepth = foundationDepth;
            AdjustLandscaping = adjustLandscaping;
            DisplacedLandscaping = displacedLandscaping;
        }

        internal Vector3 Position { get; }
        internal Quaternion Facing { get; }
        internal string Address { get; }
        internal float EntryRise { get; }
        internal float FoundationDepth { get; }
        internal bool AdjustLandscaping { get; }
        internal IReadOnlyList<GameObject> DisplacedLandscaping { get; }
        internal Vector3 Entrance => Position + Facing * new Vector3(0f, 0f, -EntryDepth);

        internal bool TryFindSeedDealerSpot(out Vector3 spot, out Vector3? stand)
        {
            spot = default;
            stand = null;
            bool found = false;
            foreach (float side in new[] { 2.8f, -2.8f, 3.65f, -3.65f, 1.8f, -1.8f })
            {
                Vector3 candidate = Position + Facing * new Vector3(side, 0f, -4.05f);
                if (!TryGround(candidate, out float height, out _, minNormalY: .86f)) continue;
                candidate.y = height;
                if (!CheckClearance(candidate + Vector3.up * .98f, new Vector3(.30f, .81f, .30f),
                        Position, Facing, false, null, out _)) continue;
                if (!found)
                {
                    spot = candidate;
                    found = true;
                }
                Vector3 display = candidate + Facing * new Vector3(Mathf.Sign(side) * .85f, 0f, -.15f);
                if (!TryGround(display, out float displayHeight, out _, minNormalY: .89f)) continue;
                display.y = displayHeight;
                if (!CheckClearance(display + Vector3.up * .56f, new Vector3(.54f, .54f, .34f),
                        Position, Facing, false, null, out _)) continue;
                spot = candidate;
                stand = display;
                break;
            }
            return found;
        }

        // A blocked map can require 180 ground, terrain and clearance checks.
        // Keep plot priority deterministic while spreading failed probes over frames.
        internal sealed class Search
        {
            private readonly string[] _blocked = new string[StorefrontPlots.Length];
            private int _candidate;

            internal bool TryFind(out ClinicSite site, out string? reason)
            {
                site = default;
                reason = "the Main scene is still loading";
                if (!SceneManager.GetSceneByName("Main").isLoaded) return false;

                int perPlot = Setbacks.Length * FrontageOffsets.Length;
                int total = StorefrontPlots.Length * perPlot;
                int end = Math.Min(total, _candidate + 4);
                for (; _candidate < end; _candidate++)
                {
                    int index = _candidate / perPlot;
                    var (entrance, yaw, address) = StorefrontPlots[index];
                    var facing = Quaternion.Euler(0f, yaw, 0f);
                    float setback = Setbacks[_candidate % perPlot / FrontageOffsets.Length];
                    float lateral = FrontageOffsets[_candidate % FrontageOffsets.Length];
                    var offset = new Vector3(lateral, 0f, setback);
                    // The first plot is a planted verge between the existing parking wall and the house.
                    if (TryValidate(entrance + facing * offset, facing, address, index == 0, out site, out string condition))
                        return true;
                    if (offset == Vector3.zero) _blocked[index] = $"{address} ({condition})";
                }

                reason = _candidate == total ? string.Join(", ", _blocked) : null;
                return false;
            }
        }

        private static bool TryValidate(Vector3 entrance, Quaternion facing, string address, bool allowLandscaping,
            out ClinicSite site, out string reason)
        {
            site = default;
            Vector3 center = entrance + facing * new Vector3(0f, 0f, EntryDepth);
            if (!TryGround(entrance, out float entryHeight, out reason)) return false;
            float lowest = entryHeight;
            float highest = entryHeight;
            foreach (Vector3 offset in Footprint)
            {
                if (!TryGround(center + facing * offset, out float height, out reason, minNormalY: 0.81f)) return false;
                lowest = Math.Min(lowest, height);
                highest = Math.Max(highest, height);
            }
            highest = HighestTerrainUnderFoundation(center, facing, highest);

            if (highest - lowest > 1.15f || highest + 0.03f - entryHeight > StepHeight * MaxEntrySteps)
            {
                reason = $"the footprint needs a {highest - lowest:F2}-meter foundation and a {highest - entryHeight:F2}-meter entry rise";
                return false;
            }

            center.y = highest + 0.015f;
            var landscaping = new List<GameObject>();
            if (!CheckClearance(center + new Vector3(0f, 1.61f, 0f), new Vector3(5.12f, 1.52f, 3.08f),
                center, facing, allowLandscaping, landscaping, out reason)) return false;

            if (!CheckClearance(center + Vector3.up * 6.15f, new Vector3(0.08f, 3f, 0.08f),
                center, facing, allowLandscaping, landscaping, out reason)) return false;

            Vector3 door = center + facing * new Vector3(0f, 1.22f, -5.18f);
            if (!CheckClearance(door, new Vector3(0.84f, 0.98f, 1.82f), center, facing, allowLandscaping, landscaping,
                out reason)) return false;

            Vector3 approach = center + facing * new Vector3(0f, 0f, -4.8f);
            reason = "the entrance has no nearby walkable approach";
            if (!TryGround(approach, out float approachHeight, out _) || Math.Abs(approachHeight - entryHeight) > 0.22f)
                return false;
            approach.y = approachHeight;
            if (!NavMesh.SamplePosition(approach, out var path, 2.2f, NavMesh.AllAreas) ||
                Math.Abs(path.position.y - approachHeight) > 0.28f)
                return false;

            reason = "the clinic occupies a registered parking space";
            if (OverlapsParking(center, facing)) return false;

            float foundationDepth = Math.Max(0.40f, center.y - lowest + 0.10f);
            site = new ClinicSite(center, facing, address, center.y + FloorHeight - entryHeight, foundationDepth,
                allowLandscaping, landscaping);
            reason = "";
            return true;
        }

        private static float HighestTerrainUnderFoundation(Vector3 center, Quaternion facing, float highest)
        {
            if (ActiveTerrains?.GetValue(null) is not IEnumerable<Terrain> terrains) return highest;

            Vector3 halfWidth = facing * (Vector3.right * (FoundationWidth * 0.5f));
            Vector3 halfLength = facing * (Vector3.forward * (FoundationLength * 0.5f));
            float radiusX = Mathf.Abs(halfWidth.x) + Mathf.Abs(halfLength.x);
            float radiusZ = Mathf.Abs(halfWidth.z) + Mathf.Abs(halfLength.z);
            Quaternion inverse = Quaternion.Inverse(facing);
            foreach (Terrain terrain in terrains)
            {
                if (terrain == null || terrain.gameObject.scene.name != "Main") continue;
                TerrainData data = terrain.terrainData;
                if (data == null || data.heightmapResolution < 2) continue;
                Vector3 origin = terrain.GetPosition();
                int last = data.heightmapResolution - 1;
                float cellWidth = data.size.x / last;
                float cellLength = data.size.z / last;
                Vector3 relative = center - origin;
                int minX = Mathf.Max(0, Mathf.FloorToInt((relative.x - radiusX) / cellWidth));
                int minZ = Mathf.Max(0, Mathf.FloorToInt((relative.z - radiusZ) / cellLength));
                int maxX = Mathf.Min(last, Mathf.CeilToInt((relative.x + radiusX) / cellWidth));
                int maxZ = Mathf.Min(last, Mathf.CeilToInt((relative.z + radiusZ) / cellLength));
                // A cell may cross the slab's edge, so include the vertices on both sides of that edge.
                float edgeWidth = Mathf.Abs(halfWidth.normalized.x) * cellWidth + Mathf.Abs(halfWidth.normalized.z) * cellLength;
                float edgeLength = Mathf.Abs(halfLength.normalized.x) * cellWidth + Mathf.Abs(halfLength.normalized.z) * cellLength;
                for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                {
                    Vector3 local = inverse * new Vector3(x * cellWidth - relative.x, 0, z * cellLength - relative.z);
                    if (Mathf.Abs(local.x) <= FoundationWidth * 0.5f + edgeWidth &&
                        Mathf.Abs(local.z) <= FoundationLength * 0.5f + edgeLength)
                        highest = Mathf.Max(highest, data.GetHeight(x, z) + origin.y);
                }
            }
            return highest;
        }

        private static bool CheckClearance(Vector3 boxCenter, Vector3 halfSize, Vector3 center, Quaternion facing,
            bool allowLandscaping, List<GameObject>? landscaping, out string reason)
        {
            reason = "";
            if (!Physics.CheckBox(boxCenter, halfSize, facing, Layers, QueryTriggerInteraction.Ignore)) return true;
            if (OverlapBox?.Invoke(null, new object[] { boxCenter, halfSize, facing, Layers, QueryTriggerInteraction.Ignore })
                is not IEnumerable<Collider> colliders)
            {
                reason = "the clinic overlaps a scene collider";
                return false;
            }

            foreach (var collider in colliders)
            {
                if (IsCharacter(collider)) continue;
                if (landscaping != null && RecordLandscaping(collider, center, facing, allowLandscaping, landscaping)) continue;
                var obstruction = collider.transform;
                var parent = obstruction.parent;
                reason = $"the clinic overlaps '{parent?.parent?.name}/{parent?.name}/{obstruction.name}' at {collider.bounds.center}";
                return false;
            }
            return true;
        }

        private static bool RecordLandscaping(Collider collider, Vector3 center, Quaternion facing, bool allowLandscaping,
            List<GameObject> landscaping)
        {
            if (!allowLandscaping || collider.attachedRigidbody != null || collider.gameObject.scene.name != "Main")
                return false;

            // Westville's tree audio uses separate colliders centered above the verge.
            if (GameBridge.MapTreeSound(collider.transform) is { } sound)
            {
                if (!landscaping.Contains(sound.gameObject)) landscaping.Add(sound.gameObject);
                return true;
            }

            Transform? plant = null;
            Quaternion toLocal = Quaternion.Inverse(facing);
            for (Transform part = collider.transform; part != null; part = part.parent)
            {
                Vector3 local = toLocal * (part.position - center);
                if (Math.Abs(local.x) > 6.5f || Math.Abs(local.y) > 1.5f || local.z < -4.6f || local.z > 4.6f)
                    break;

                if (IsLandscapePropName(part.name)) plant = part;
            }
            if (plant == null) return false;
            if (!landscaping.Contains(plant.gameObject)) landscaping.Add(plant.gameObject);
            return true;
        }

        internal static bool IsLandscapePropName(string name) =>
            name.StartsWith("Pine", StringComparison.OrdinalIgnoreCase) ||
            name.IndexOf("_Pine", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("_Tree_", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.StartsWith("Conifer", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("Tree", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Tree_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Tree (", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Bush", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Shrub", StringComparison.OrdinalIgnoreCase) ||
            name.IndexOf("_Bush", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("_Shrub", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.StartsWith("Rock_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Rock (", StringComparison.OrdinalIgnoreCase);

        private static bool OverlapsParking(Vector3 center, Quaternion facing)
        {
            Quaternion toLocal = Quaternion.Inverse(facing);
            foreach (var lot in ParkingLotRegistry.GetAll())
            {
                if (lot.EntryPointPosition is { } entry && BlocksParking(entry)) return true;
                for (int index = 0; index < lot.ParkingSpotsCount; index++)
                {
                    var alignment = lot.GetSpot(index)?.AlignmentPoint;
                    if (alignment != null && BlocksParking(alignment.position)) return true;
                }
            }

            return false;

            bool BlocksParking(Vector3 position)
            {
                Vector3 local = toLocal * (position - center);
                return Math.Abs(local.y) < 1.5f && Math.Abs(local.x) < 6.5f && local.z > -5.8f && local.z < 4.6f;
            }
        }

        // A late joiner can already have Vance, Mara or a player standing on the chosen plot.
        // Ignore their colliders in both the clearance boxes and the downward ground probes.
        private static bool IsCharacter(Collider collider)
        {
            for (Transform part = collider.transform; part != null; part = part.parent)
                if (GameBridge.GetNativeComponent(part.gameObject, "ScheduleOne.NPCs.NPC") != null ||
                    GameBridge.GetNativeComponent(part.gameObject, "ScheduleOne.PlayerScripts.Player") != null)
                    return true;
            return false;
        }

        private static bool TryGroundHit(Vector3 point, out RaycastHit hit)
        {
            Vector3 start = point + Vector3.up * 3f;
            if (!Physics.Raycast(start, Vector3.down, out hit, 6f, Layers, QueryTriggerInteraction.Ignore) ||
                hit.collider == null) return false;
            if (IsCharacter(hit.collider))
            {
                if (RaycastAll?.Invoke(null, new object[] { start, Vector3.down, 6f, Layers, QueryTriggerInteraction.Ignore })
                    is not IEnumerable<RaycastHit> hits) return false;
                float nearest = float.PositiveInfinity;
                foreach (var candidate in hits)
                {
                    if (candidate.distance >= nearest || candidate.collider == null || IsCharacter(candidate.collider)) continue;
                    nearest = candidate.distance;
                    hit = candidate;
                }
                if (float.IsPositiveInfinity(nearest)) return false;
            }
            return true;
        }

        private static bool TryGround(Vector3 point, out float height, out string reason, float minNormalY = 0.94f)
        {
            height = 0f;
            if (!TryGroundHit(point, out var hit) || hit.normal.y < minNormalY || hit.collider.attachedRigidbody != null)
            {
                reason = $"no level ground at {point}";
                return false;
            }

            string surface = hit.collider.gameObject.name;
            if (IsTrafficSurface(surface))
            {
                reason = $"'{surface}' below {point} is a traffic surface";
                return false;
            }

            reason = "";
            height = hit.point.y;
            return true;
        }

        internal static bool IsTrafficSurface(string name) =>
            name.StartsWith("Road_", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("Road", StringComparison.OrdinalIgnoreCase) ||
            name.IndexOf("parking", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("asphalt", StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
