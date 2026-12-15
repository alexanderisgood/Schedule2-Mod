using System.Linq;
using Schedule2.Core.Logistics;
using Schedule2.Logistics;
using S1API.Logging;
using UnityEngine;

namespace Schedule2.Properties
{
    internal sealed class BunkerGarageSite
    {
        internal const float Radius = 16f;
        internal const float WallHeight = 3.88f;
        internal const float BunkerWall = 11.50f;
        internal const float LiftWidth = GarageLayout.LiftWidth;
        internal const float LiftLength = GarageLayout.LiftLength;
        internal const int BayCount = GarageLayout.BayCount;
        private readonly float[][] _bayHeadings = new float[GarageLayout.Floors][];

        internal readonly Vector3 Floor;
        internal readonly Vector3 Surface;
        internal readonly Quaternion Facing;
        internal readonly Bounds ShaftCut;
        internal readonly string TerrainName;
        internal readonly Vector3 Approach;
        internal readonly Vector3 RoadConnection;
        internal readonly float ApronLength;
        private readonly Terrain _terrain;
        private static readonly Log Logger = new Log("Schedule2.Bunker");

        private BunkerGarageSite(BunkerSite bunker, Terrain terrain, Vector3 floor, Vector3 surface, Quaternion facing,
            Bounds shaftCut, Vector3 approach, Vector3 road, float apronLength)
        {
            _terrain = terrain;
            TerrainName = terrain.name;
            Floor = floor;
            Surface = surface;
            Facing = facing;
            ShaftCut = shaftCut;
            Approach = approach;
            RoadConnection = road;
            ApronLength = apronLength;
            for (int stop = 1; stop <= GarageLayout.Floors; stop++)
                _bayHeadings[stop - 1] = GarageLayout.BayHeadings(facing.eulerAngles.y,
                    Quaternion.LookRotation(-CorridorDirection(bunker, stop)).eulerAngles.y);
        }

        internal Vector3 ToSurface(Vector3 local) => Surface + Facing * local;
        internal Vector3 Landing(int stop) => stop == 0 ? Surface :
            Floor + Vector3.down * GarageLayout.BelowFirst(stop);
        internal Vector3 LiftPoint(int stop, float depth) => Landing(stop) + Facing * Vector3.forward * depth;
        internal int FloorAt(Vector3 point)
        {
            int stop = GarageLayout.NearestFloor(Floor.y - point.y);
            return Mathf.Abs(point.y - Landing(stop).y) < 1.45f &&
                Vector3.ProjectOnPlane(point - Floor, Vector3.up).sqrMagnitude < Radius * Radius ? stop : 0;
        }
        internal bool IsGarageFloor(Vector3 point) => FloorAt(point) != 0;
        internal bool IsLiftShaft(Vector3 point)
        {
            var local = Quaternion.Inverse(Facing) * (point - Surface);
            return Mathf.Abs(local.x) < LiftWidth / 2f && Mathf.Abs(local.z) < LiftLength / 2f &&
                point.y >= Landing(GarageLayout.Floors).y - .25f && point.y <= Surface.y + 1.65f;
        }
        internal float Ground(Vector3 point) => _terrain.SampleHeight(point) + _terrain.transform.position.y;
        internal bool OverlapsEntranceFoliage(Vector3 point)
        {
            Vector3 local = Quaternion.Inverse(Facing) * (point - Surface);
            return Mathf.Abs(local.y) < 5f && (Mathf.Abs(local.x) < 7.25f && Mathf.Abs(local.z) < 8.35f ||
                Mathf.Abs(local.x) < 4.75f && local.z >= 5f && local.z < ApronLength + .8f);
        }
        internal bool OverlapsEntranceGroundCover(Vector3 point)
        {
            Vector3 local = Quaternion.Inverse(Facing) * (point - Surface);
            return Mathf.Abs(local.x) <= 4.1f && local.z >= -5.7f && local.z <= ApronLength + .55f;
        }
        internal Vector3 CorridorStart(BunkerSite bunker, int stop = 1) => bunker.At(new Vector3(0f,
            (GarageLayout.Floors - stop) * BunkerSite.FloorRise,
            BunkerWall + (stop == 3 ? GarageLayout.BottomTurn : -.42f)));
        internal Vector3 CorridorDirection(BunkerSite bunker, int stop) =>
            Vector3.ProjectOnPlane(Landing(stop) - CorridorStart(bunker, stop), Vector3.up).normalized;
        internal Vector3 CorridorEnd(BunkerSite bunker, int stop) =>
            Landing(stop) - CorridorDirection(bunker, stop) * (Radius - .65f);

        internal Quaternion BayFacing(int index) => Quaternion.Euler(0f,
            _bayHeadings[index / GarageLayout.BaysPerFloor][index % GarageLayout.BaysPerFloor], 0f);
        internal Vector3 BayPosition(int index) => Landing(GarageLayout.FloorForBay(index + 1)) +
            BayFacing(index) * (Vector3.forward * GarageLayout.BayRadius);

        internal Bounds NavigationBounds(BunkerSite bunker)
        {
            Vector3 minimum = bunker.At(new Vector3(-13.2f, -1.6f, -11.7f));
            Vector3 maximum = new Vector3(Mathf.Max(Floor.x + Radius, bunker.Basement.x + 13.2f) + .4f,
                Floor.y + WallHeight + .25f, Floor.z + Radius + .4f);
            minimum.x = Mathf.Min(minimum.x, Floor.x - Radius - .4f);
            var bounds = new Bounds();
            bounds.SetMinMax(minimum, maximum);
            return bounds;
        }

        internal bool ContainsUnderground(Vector3 point, BunkerSite bunker)
        {
            if (point.y < Landing(GarageLayout.Floors).y - .35f || point.y >= Surface.y - .23f) return false;
            Vector3 local = point - Floor;
            if (local.y < WallHeight)
            {
                int stop = Mathf.Clamp(1 + Mathf.CeilToInt((-local.y - .35f) / BunkerSite.FloorRise), 1, GarageLayout.Floors);
                Vector3 start = CorridorStart(bunker, stop);
                Vector3 connection = point - start;
                var direction = CorridorDirection(bunker, stop);
                if (stop == GarageLayout.Floors)
                {
                    var p = bunker.InteriorOffset(point);
                    if (Mathf.Abs(p.x) < 1.9f && p.z >= BunkerWall - .2f &&
                        p.z <= BunkerWall + GarageLayout.BottomTurn) return true;
                }
                float along = Vector3.Dot(connection, direction);
                if (new Vector2(local.x, local.z).sqrMagnitude < (Radius + .18f) * (Radius + .18f) ||
                    (Vector3.Dot(connection, bunker.Facing * Vector3.forward) >= 0f &&
                    along < Vector3.Distance(start, CorridorEnd(bunker, stop)) &&
                    Mathf.Abs(Vector3.Dot(connection, Vector3.Cross(Vector3.up, direction))) < 1.9f)) return true;
            }
            local = Quaternion.Inverse(Facing) * (point - Surface);
            return Mathf.Abs(local.x) < LiftWidth * .5f && Mathf.Abs(local.z) < LiftLength * .5f;
        }

        internal static BunkerGarageSite? Find(BunkerSite bunker)
        {
            var terrains = typeof(Terrain).GetProperty("activeTerrains")?.GetValue(null);
            var candidates = terrains == null ? System.Array.Empty<Terrain>() :
                DispatchNative.Items(terrains).OfType<Terrain>().Where(item => item != null).ToArray();
            var terrain = candidates.FirstOrDefault(item => item.name == bunker.TerrainName);
            if (terrain == null || terrain.terrainData == null)
            {
                Logger.Warning("The motor pool survey could not find Main Terrain. Active terrains: " +
                    string.Join(", ", candidates.Select(item => item.name)));
                return null;
            }
            var origin = terrain.transform.position;
            var size = terrain.terrainData.size;
            int resolution = terrain.terrainData.holesResolution;
            if (resolution <= 0) return null;
            float cellX = size.x / resolution, cellZ = size.z / resolution;
            BunkerGarageSite? best = null;
            float bestScore = float.PositiveInfinity;
            int covered = 0, approaches = 0, clear = 0;
            for (int offset = 32; offset <= 58; offset += 2)
            for (int lateral = -22; lateral <= 22; lateral += 2)
            {
                Vector3 floor = bunker.At(new Vector3(lateral, 2f * BunkerSite.FloorRise, offset));
                Vector3 surface = floor;
                surface.y = Height(floor) + .12f;
                if (surface.y < floor.y + WallHeight + .12f ||
                    floor.x - 8f < origin.x || floor.x + 8f >= origin.x + size.x ||
                    floor.z - 8f < origin.z || floor.z + 8f >= origin.z + size.z) continue;
                covered++;
                var roads = DispatchNative.NearbyRoads(surface).ToArray();
                if (roads.Length == 0) roads = new[] { DispatchNative.RoadPoint(surface) };
                Vector3 road = roads.OrderBy(point => HorizontalDelta(point, surface).sqrMagnitude).First();
                Vector3 toRoad = HorizontalDelta(road, surface);
                for (int heading = 0; heading < 4; heading++)
                {
                    var facing = Quaternion.Euler(0f, heading * 90f, 0f);
                    Vector3 forward = facing * Vector3.forward;
                    float roadDepth = Vector3.Dot(toRoad, forward);
                    // Keep the headhouse and its apron clear of the travel lane.
                    if (roadDepth < 9.4f || roadDepth > 17.5f ||
                        (toRoad - roadDepth * forward).sqrMagnitude > 3.5f * 3.5f) continue;
                    float apronLength = Mathf.Min(12f, roadDepth - 2.9f);
                    var approach = surface + forward * apronLength;
                    approach.y = Height(approach) + .025f;
                    if (Mathf.Abs(approach.y - surface.y) > 2.2f) continue;
                    approaches++;
                    if (!ClearFootprint(terrain, surface, facing, apronLength)) continue;
                    clear++;
                    float roadDistance = Vector3.Distance(approach, road);
                    float score = roadDistance + Mathf.Abs(approach.y - surface.y) * 4f + (offset - 32) * .38f +
                        Mathf.Abs(lateral) * .25f;
                    if (score >= bestScore) continue;

                    var extents = heading % 2 == 0
                        ? new Vector3(LiftWidth / 2f, 0f, LiftLength / 2f)
                        : new Vector3(LiftLength / 2f, 0f, LiftWidth / 2f);
                    // Determine the actual cells the terrain mask will open, including partial edge cells.
                    var min = surface - extents;
                    var max = surface + extents;
                    min.x = origin.x + Mathf.Floor((min.x - origin.x) / cellX) * cellX + .01f;
                    min.z = origin.z + Mathf.Floor((min.z - origin.z) / cellZ) * cellZ + .01f;
                    max.x = origin.x + Mathf.Ceil((max.x - origin.x) / cellX) * cellX - .01f;
                    max.z = origin.z + Mathf.Ceil((max.z - origin.z) / cellZ) * cellZ - .01f;
                    min.y = surface.y - 3f;
                    max.y = surface.y + 3f;
                    var cut = new Bounds();
                    cut.SetMinMax(min, max);
                    best = new BunkerGarageSite(bunker, terrain, floor, surface, facing, cut, approach, road, apronLength);
                    bestScore = score;
                }
            }
            Logger.Msg($"Motor pool survey: {covered} plots with grade clearance, {approaches} driveway grades, {clear} clear approaches.");
            return best;

            float Height(Vector3 point) => terrain.SampleHeight(point) + origin.y;
        }

        private static Vector3 HorizontalDelta(Vector3 point, Vector3 origin) =>
            Vector3.ProjectOnPlane(point - origin, Vector3.up);

        private static bool ClearFootprint(Terrain terrain, Vector3 surface, Quaternion facing, float apronLength)
        {
            foreach (float z in new[] { -5f, 0f, 5f, (apronLength + 5f) / 2f, apronLength })
            foreach (float x in new[] { -3f, 0f, 3f })
            {
                var point = surface + facing * new Vector3(x, 0f, z);
                float ground = terrain.SampleHeight(point) + terrain.transform.position.y;
                bool building = z <= 5f;
                if (building && (Mathf.Abs(ground - surface.y) > .95f ||
                    Physics.Raycast(new Vector3(point.x, ground + 3.65f, point.z), Vector3.down,
                        out var hit, 3.55f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    hit.collider.gameObject != terrain.gameObject)) return false;

                if (Physics.CheckBox(new Vector3(point.x, ground + 1.38f, point.z),
                    new Vector3(.44f, .77f, .44f), facing,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            }
            return true;
        }
    }
}
