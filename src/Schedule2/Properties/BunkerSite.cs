using System;
using S1API.Map;
using S1API.Property;
using UnityEngine;
using UnityEngine.AI;

namespace Schedule2.Properties
{
    internal readonly struct BunkerSite
    {
        internal const float FloorRise = Core.Logistics.BunkerLayout.Rise;
        internal const float ShaftOffset = -9.60f;
        internal const float SurfaceDeck = .10f;
        internal const float BunkerDeck = 2f * FloorRise - ExcavationDepth;
        private const float ExcavationDepth = 15f;
        private const float LowestFloorHeight = -19f;

        private static readonly float[] Setbacks = { 4f, 5f, 7f, 9f, 11f, 14f, 17f, 21f, 25f, 30f, 36f, 43f, 52f };
        private static readonly float[] FootprintX = { -2.26f, 0f, 2.26f };
        private static readonly float[] FootprintZ = { -1.57f, 0f, 1.57f };
        private static readonly float[] DoorAngles = { 0f, 90f, -90f, 180f };
        private static readonly Vector3 PumpStationShaft = new(99f, 3.99f, -124.50f);
        private const string PumpStationTerrain = "Main Terrain";
        private static readonly Quaternion ReverseEntrance = Quaternion.Euler(0f, 180f, 0f);

        private BunkerSite(Vector3 position, Quaternion facing, Vector3 approach, string? terrain = null,
            Bounds shaftCut = default)
        {
            Position = position;
            Facing = facing;
            Approach = approach;
            TerrainName = terrain;
            ShaftCut = shaftCut;
        }

        internal Vector3 Position { get; }
        internal Quaternion Facing { get; }
        internal Quaternion EntranceFacing => Facing * ReverseEntrance;
        internal Vector3 Approach { get; }
        internal string? TerrainName { get; }
        internal Bounds ShaftCut { get; }
        internal Vector3 Basement => Position - Vector3.up * ExcavationDepth -
            (TerrainName == null ? Vector3.zero : Facing * new Vector3(0f, 0f, ShaftOffset));
        internal Vector3 UpperLanding => At(new Vector3(0f, FloorRise * 2 + .06f, -7.2f));
        internal Vector3 At(Vector3 offset) => Basement + Facing * offset;
        internal Vector3 InteriorOffset(Vector3 worldPosition) => Quaternion.Inverse(Facing) * (worldPosition - Basement);

        internal bool ContainsInterior(Vector3 worldPosition)
        {
            var offset = InteriorOffset(worldPosition);
            return Mathf.Abs(offset.x) < 13.5f && Mathf.Abs(offset.z) < 12f &&
                offset.y >= -.25f && offset.y < 3 * FloorRise;
        }

        internal static BunkerSite PumpStation
        {
            get
            {
                // The surveyed plot and interior grid are fixed so existing saves keep their furniture coordinates.
                var approach = PumpStationShaft + ReverseEntrance * Vector3.back * 5.08f;
                var cut = new Bounds(PumpStationShaft, new Vector3(3f, 2f, 3f));
                return new BunkerSite(PumpStationShaft, Quaternion.identity, approach, PumpStationTerrain, cut);
            }
        }

        internal static bool TryFindLegacy(PropertyWrapper warehouse, out BunkerSite site)
        {
            var anchors = new[] {
                DeliveryLocation.GetByName("West Warehouse Wharf")?.CustomerStandPoint?.position,
                DeliveryLocation.GetByName("Behind the shipping containers at the docks")?.CustomerStandPoint?.position,
                warehouse.ExteriorSpawnPosition,
                DeliveryLocation.GetByName("Behind the construction site")?.CustomerStandPoint?.position,
                DeliveryLocation.GetByName("Brick warehouse at the docks")?.CustomerStandPoint?.position
            };
            foreach (Vector3? anchor in anchors)
            {
                if (anchor is not { } center) continue;
                foreach (float distance in Setbacks)
                for (int direction = 0; direction < 16; direction++)
                {
                    float heading = direction * 22.5f;
                    var candidate = center + Quaternion.Euler(0, heading, 0) * Vector3.forward * distance;
                    // Align the lift with the street grid and try the side facing the approach first.
                    foreach (float offset in DoorAngles)
                    {
                        var facing = Quaternion.Euler(0, Mathf.Round(heading / 90f) * 90f + offset, 0);
                        if (CheckPlot(candidate, facing, out site) == 0) return true;
                    }
                }
            }

            site = default;
            return false;
        }

        private static int CheckPlot(Vector3 center, Quaternion facing, out BunkerSite site)
        {
            site = default;
            if (Mathf.Abs(center.x) > 240f || Mathf.Abs(center.z) > 240f) return 1;
            float min = float.PositiveInfinity;
            float max = float.NegativeInfinity;
            foreach (float x in FootprintX)
            foreach (float z in FootprintZ)
            {
                if (!Ground(center + facing * new Vector3(x, 0f, z), out var sample)) return 2;
                if (IsTraffic(sample.collider)) return 6;
                if (sample.normal.y < .91f || Mathf.Abs(sample.point.y - center.y) > 1.72f) return 2;
                min = Mathf.Min(min, sample.point.y);
                max = Mathf.Max(max, sample.point.y);
            }

            // Keep B3 clear of the base game's deep-water recovery while the roof stays buried.
            if (max - min > .4f || max - .035f - ExcavationDepth < LowestFloorHeight) return 2;
            center.y = max - .035f;
            if (OverlapsParking(center, facing)) return 6;
            if (Physics.CheckBox(center + Vector3.up * 1.72f, new Vector3(2.34f, 1.51f, 1.62f), facing,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return 3;
            // Existing property floors and conflicting underground geometry make a plot unsuitable.
            if (Physics.CheckBox(center + Vector3.down * (ExcavationDepth - 6.15f), new Vector3(13.1f, 6.12f, 11.65f), facing,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return 4;

            Vector3 approach = center + facing * new Vector3(0, 0, -2.65f);
            if (!Ground(approach, out var entry) || max - entry.point.y < -.18f || max - entry.point.y > .24f)
                return 5;
            if (IsTraffic(entry.collider)) return 6;
            if (!NavMesh.SamplePosition(entry.point, out var path, 1.15f, NavMesh.AllAreas) ||
                (path.position - entry.point).sqrMagnitude > .9f ||
                Physics.CheckBox(entry.point + Vector3.up * 1.1f, new Vector3(.68f, .92f, .42f), facing,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return 5;

            site = new BunkerSite(center, facing, entry.point);
            return 0;
        }

        private static bool IsTraffic(Collider collider)
        {
            if (collider == null || collider.attachedRigidbody != null) return true;
            for (Transform part = collider.transform; part != null; part = part.parent)
            {
                if (Clinic.ClinicSite.IsTrafficSurface(part.name) ||
                    part.name.Equals("Roads", StringComparison.OrdinalIgnoreCase) ||
                    part.name.Contains("Loading Bay", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool OverlapsParking(Vector3 center, Quaternion facing)
        {
            var inverse = Quaternion.Inverse(facing);
            foreach (var lot in ParkingLotRegistry.GetAll())
            {
                if (lot.EntryPointPosition is { } entry && Blocks(entry)) return true;
                for (int index = 0; index < lot.ParkingSpotsCount; index++)
                {
                    var spot = lot.GetSpot(index)?.AlignmentPoint;
                    if (spot != null && Blocks(spot.position)) return true;
                }
            }
            return false;

            bool Blocks(Vector3 point)
            {
                var offset = inverse * (point - center);
                return Mathf.Abs(offset.y) < 1.5f && Mathf.Abs(offset.x) < 3.9f &&
                    offset.z is > -4.25f and < 3.1f;
            }
        }

        private static bool Ground(Vector3 point, out RaycastHit hit) =>
            Physics.Raycast(point + Vector3.up * 2.05f, Vector3.down, out hit, 4f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }
}
