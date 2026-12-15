using System;
using System.Collections.Generic;
using Schedule2.Core.Logistics;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Schedule2.Properties
{
    internal sealed class BunkerGarage : IDisposable
    {
        private const int Segments = 32;
        private const float CorridorWidth = 3.20f;
        private readonly Transform _root;
        private readonly Transform[] _floors = new Transform[GarageLayout.Floors];
        private readonly Transform[] _turntables = new Transform[GarageLayout.Floors];
        private readonly Material _concrete;
        private readonly Material _asphalt;
        private readonly Material _steel;
        private readonly Material _teal;
        private readonly Material _yellow;
        private readonly Material _paint;
        private readonly Material _diffuser;
        private readonly List<Object> _resources = new();
        private readonly List<(Light Lamp, int Stop)> _garageLights = new();
        private readonly List<Light> _entranceLights = new();
        private readonly Vector3 _corridorEntrance;
        private bool _entranceLit;
        private int _litFloor;
        private readonly BunkerVehicleLift _lift;

        internal BunkerGarageSite Site { get; }
        internal Transform Interior { get; }
        internal Transform Turntable(int stop) => _turntables[stop - 1];
        internal BunkerVehicleLift Lift => _lift;
        internal Material SignMaterial => _steel;

        internal BunkerGarage(BunkerGarageSite site, BunkerSite bunker, Transform parent, Material? concrete)
        {
            Site = site;
            _corridorEntrance = site.CorridorStart(bunker);
            _root = Child(parent, "Bunker motor pool", Vector3.zero);
            Interior = Child(_root, "Motor pool navigation", Vector3.zero);
            string stage = "materials";
            try
            {
                _concrete = concrete != null ? concrete : Finish("Cast concrete", new Color(.40f, .43f, .42f), null);
                _asphalt = Finish("Epoxy floor", new Color(.32f, .35f, .36f), _concrete);
                _steel = Finish("Painted steel", new Color(.19f, .25f, .27f), _concrete);
                _teal = Finish("Motor pool enamel", new Color(.14f, .44f, .48f), _concrete);
                _yellow = Finish("Safety yellow", new Color(.95f, .70f, .14f), _concrete);
                _paint = Finish("Bay stripes", new Color(.88f, .86f, .75f), _concrete);
                _diffuser = LampFinish("Strip light diffuser", new Color(.88f, .93f, .85f));
                stage = "circular floor and corridor";
                for (int stop = 1; stop <= GarageLayout.Floors; stop++) GarageFloor(bunker, stop);
                stage = "surface driveway";
                var entrance = SurfaceEntrance();
                stage = "vehicle lift";
                _lift = new BunkerVehicleLift(this, _root, entrance, _steel, _yellow, _paint, _asphalt);
            }
            catch (Exception error)
            {
                Dispose();
                throw new InvalidOperationException($"Could not build motor pool {stage} at {site.Surface:F2}", error);
            }
        }

        internal void Refresh(bool owned, Vector3 playerPosition)
        {
            _lift.Refresh(owned);
            // Keep the full connector lit even on plots far from the bunker doorway.
            bool interior = playerPosition.y >= Site.Landing(GarageLayout.Floors).y - 1.2f && playerPosition.y < Site.Surface.y - .45f &&
                ((playerPosition - Site.Floor).sqrMagnitude < 36f * 36f ||
                 (playerPosition - _corridorEntrance).sqrMagnitude < 22f * 22f);
            bool nearEntrance = playerPosition.y > Site.Surface.y - 3.2f &&
                (playerPosition - Site.Surface).sqrMagnitude < 28f * 28f;
#if GARAGE_PLAYTEST
            interior |= BunkerWorld.CompareUnrestrictedRendering;
            nearEntrance |= BunkerWorld.CompareUnrestrictedRendering;
#endif
            // Keep the travelling deck lit without paying for three levels of point lights.
            int floor = interior ? GarageLayout.NearestFloor(Site.Floor.y - playerPosition.y + 1f) : 0;
            if (floor != _litFloor)
            {
                _litFloor = floor;
                foreach (var (lamp, stop) in _garageLights) lamp.enabled = interior && (stop == 0 || stop == floor);
            }
            if (nearEntrance != _entranceLit)
            {
                _entranceLit = nearEntrance;
                foreach (var light in _entranceLights) light.enabled = nearEntrance;
            }
        }
        internal void Tick() => _lift.Tick();
        internal void Remember(Object resource) => _resources.Add(resource);

        public void Dispose()
        {
            _lift?.Dispose();
            Object.Destroy(_root.gameObject);
            foreach (var resource in _resources) Object.Destroy(resource);
        }

        private Material Finish(string name, Color color, Material? reference)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null && reference != null) shader = reference.shader;
            if (shader == null) shader = Shader.Find("Standard");
            var material = new Material(shader) { name = name, color = color };
            Remember(material);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .10f);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", .10f);
            return material;
        }

        internal Material LampFinish(string name, Color color)
        {
            var material = Finish(name, color, _concrete);
            if (material.HasProperty("_EmissionColor")) material.EnableKeyword("_EMISSION");
            SetLampColor(material, color);
            return material;
        }

        internal static void SetLampColor(Material material, Color color)
        {
            material.color = color;
            if (material.HasProperty("_EmissionColor"))
                material.SetColor("_EmissionColor", color.linear * .8f);
        }

        private void GarageFloor(BunkerSite bunker, int stop)
        {
            Vector3 centerPoint = Site.Landing(stop);
            var floor = _floors[stop - 1] = Child(Interior, $"B{stop} motor pool", centerPoint);
            var turntable = _turntables[stop - 1] = Child(_root, $"B{stop} turntable", centerPoint);
            float radius = BunkerGarageSite.Radius;
            float height = BunkerGarageSite.WallHeight;
            var well = new Vector2(BunkerGarageSite.LiftWidth * .5f, BunkerGarageSite.LiftLength * .5f);
            var shaftAngles = new List<float>(128 + 4);
            for (int i = 0; i < 128; i++) shaftAngles.Add(i * (360f / 128));
            foreach (float x in new[] { -well.x, well.x })
            foreach (float z in new[] { -well.y, well.y })
            {
                var direction = Site.Facing * new Vector3(x, 0f, z);
                shaftAngles.Add(Mathf.Repeat(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, 360f));
            }
            shaftAngles.Sort();

            // The steel apron is flush with the floor. Keep it outside the pedestrian
            // bake so staff clear the moving shutters and both projecting call boxes.
            Ring(floor, "Garage floor", 0f, shaftAngles, _asphalt, null);
            Ring(turntable, "Lift apron", 0f, shaftAngles, _steel, well, GarageLayout.TurntableRadius);
            Ring(floor, "Garage ceiling", height, shaftAngles, _concrete, well, ceiling: true);
            // The shallow sump catches objects. Keep it outside the walkable
            // hierarchy or crew take a shortcut through the closed shutters.
            if (stop == GarageLayout.Floors)
                Box(_root, "Lift sump", centerPoint + Vector3.down * .36f, new Vector3(8.9f, .23f, 8.9f), _concrete);
            var liftMarkings = Child(turntable, "Vehicle lift loading lanes", Vector3.zero, Site.Facing);
            var lanes = new Details();
            foreach (float endSign in new[] { -1f, 1f })
            {
                const float stripeWidth = .09f;
                float door = BunkerGarageSite.LiftLength / 2f;
                foreach (float side in new[] { -1f, 1f })
                {
                    lanes.Block(_yellow, new Vector3(side * 1.66f, .012f, endSign * (door + 1.78f)),
                        new Vector3(stripeWidth, .014f, 3.32f));
                    // Two broad chevrons lead drivers from the turning aisle onto the platform.
                    for (int dash = 0; dash < 2; dash++)
                        lanes.Block(_paint, new Vector3(side * .4f, .011f, endSign * (door + 1.22f + dash * .86f)),
                            new Vector3(.94f, .012f, .15f), Quaternion.Euler(0f, -side * endSign * 30f, 0f));
                }
                Light(liftMarkings, new Vector3(0f, height - .19f, endSign * (door + .85f)),
                    8.3f, 2.65f, new Color(1f, .91f, .77f), stop: stop);
            }
            lanes.Install(this, liftMarkings, "Loading guides");
            var trim = new Details();
            var corridorDirection = Site.CorridorDirection(bunker, stop);
            float corridorYaw = Quaternion.LookRotation(corridorDirection).eulerAngles.y;
            for (int i = 0; i < Segments; i++)
            {
                float angle = (i + .5f) * 360f / Segments + corridorYaw;
                Vector3 outward = Radial(angle);
                float chord = 2f * radius * Mathf.Sin(Mathf.PI / Segments);
                float inset = radius * Mathf.Cos(Mathf.PI / Segments);
                var rotation = Quaternion.LookRotation(outward);
                // Shortened walls on either side of the corridor mouth leave the entire walkway clear.
                bool doorway = i == Segments / 2 - 1 || i == Segments / 2;
                if (doorway)
                {
                    Box(floor, "Corridor lintel", outward * inset + Vector3.up * 3.33f,
                        new Vector3(chord + .05f, 1.1f, .32f), _concrete, rotation);
                    Box(floor, "Wall beside corridor", outward * inset + Vector3.up * 1.39f +
                        rotation * Vector3.right * (i == Segments / 2 ? .80f : -.80f),
                        new Vector3(chord - 1.56f, 2.78f, .32f), _concrete, rotation);
                    continue;
                }
                Box(floor, "Faceted retaining wall", outward * inset + Vector3.up * (height * .5f),
                    new Vector3(chord + .08f, height + .08f, .32f), _concrete, rotation);
                Box(floor, "Wall bumper", outward * (inset - .20f) + Vector3.up * .30f,
                    new Vector3(chord + .015f, .14f, .14f), _steel, rotation);
                trim.Block(_teal, outward * (inset - .17f) + Vector3.up * 1.05f,
                    new Vector3(chord, .24f, .03f), rotation);
                trim.Block(_paint, outward * (inset - .17f) + Vector3.up * 1.24f,
                    new Vector3(chord, .055f, .03f), rotation);
                trim.Block(_steel, outward * (inset - .24f) + Vector3.up * (height - .12f),
                    new Vector3(chord, .24f, .22f), rotation);
                if (i % 4 == 1)
                {
                    // High return vents repeat the louvres on the Pump 03 headhouse.
                    var vent = outward * (inset - .21f) + Vector3.up * 3.20f;
                    trim.Block(_steel, vent, new Vector3(1.64f, .57f, .11f), rotation);
                    for (int slat = -1; slat <= 1; slat++)
                        trim.Block(_asphalt, vent + Vector3.up * (slat * .14f) - outward * .078f,
                            new Vector3(1.44f, .072f, .085f), rotation * Quaternion.Euler(-15, 0, 0));
                }
            }

            int first = GarageLayout.FirstBay(stop) - 1;
            for (int bay = first; bay < first + GarageLayout.BaysPerFloor; bay++)
            {
                var facing = Site.BayFacing(bay);
                var center = Site.BayPosition(bay) - centerPoint;
                Vector3 Point(float x, float y, float z) => center + facing * new Vector3(x, y, z);
                foreach (float side in new[] { -1f, 1f })
                {
                    // End before the stripes of adjacent bays meet in the turning aisle.
                    trim.Block(_paint, Point(side * 1.85f, .014f, .41f), new Vector3(.095f, .014f, 5.88f), facing);
                    trim.Block(_yellow, Point(side * .76f, .070f, 2.72f), new Vector3(.31f, .14f, .20f), facing);
                    trim.Block(_steel, Point(side * .78f, 2.35f, 3.43f), new Vector3(.095f, .30f, .62f), facing);
                }
                trim.Block(_paint, Point(0f, .013f, 3.34f), new Vector3(3.80f, .014f, .11f), facing);
                trim.Block(_steel, Point(0f, .065f, 2.72f), new Vector3(2.22f, .13f, .19f), facing);
                // A flush drain across the mouth of each bay. Flat faces share the
                // existing trim batches and leave the wheel and navigation surfaces intact.
                trim.Quad(_steel, Point(-.92f, .009f, -2.51f), Point(-.92f, .009f, -2.26f),
                    Point(.92f, .009f, -2.26f), Point(.92f, .009f, -2.51f));
                for (int slot = -7; slot <= 7; slot++)
                {
                    float x = slot * .12f;
                    trim.Quad(_asphalt, Point(x - .030f, .012f, -2.48f), Point(x - .030f, .012f, -2.29f),
                        Point(x + .030f, .012f, -2.29f), Point(x + .030f, .012f, -2.48f));
                }
                Light(floor, Point(0f, height - .19f, -.7f), 8.1f, 2.3f, new Color(.93f, .98f, 1f), facing, stop: stop);
            }
            trim.Install(this, floor, "Bay fittings");

            Corridor(bunker, stop, floor);
        }

        private void Corridor(BunkerSite bunker, int stop, Transform floor)
        {
            var start = Site.CorridorStart(bunker, stop);
            var end = Site.CorridorEnd(bunker, stop);
            float distance = Vector3.Distance(start, end);
            var direction = Site.CorridorDirection(bunker, stop);
            var corridor = Child(floor, $"B{stop} garage access", (start + end) * .5f - Site.Landing(stop),
                Quaternion.LookRotation(direction));
            // Cut the connector at the plane of the rear wall. B3 has a short
            // straight throat first, to clear both the freight car and market.
            var relative = Quaternion.Inverse(corridor.localRotation) * bunker.Facing;
            float wall = BunkerGarageSite.BunkerWall - bunker.InteriorOffset(start).z;
            Vector3 Cut(float x, float y, float inset)
            {
                if (stop == 3)
                    return relative * new Vector3(x, y, -inset) - Vector3.forward * (distance * .5f);
                Vector3 axis = Quaternion.Inverse(bunker.Facing) * direction;
                return new Vector3(x, y, -distance * .5f + (wall - inset + x * axis.x) / axis.z);
            }
            var shell = new Details();
            var trim = new Details();
            const float corridorFloor = .035f;
            Span(shell, _asphalt, 0f, corridorFloor - .11f, CorridorWidth, .22f, .17f, .09f);
            Span(shell, _concrete, 0f, 2.88f, CorridorWidth + .32f, .20f, .06f, .15f);
            trim.Block(_steel, new Vector3(0f, corridorFloor + .003f, distance / 2f),
                new Vector3(CorridorWidth, .018f, .34f));
            Box(floor, $"B{stop} doorway threshold", start - Site.Landing(stop) +
                bunker.Facing * new Vector3(0f, corridorFloor + .003f, wall - .16f),
                new Vector3(3.08f, .018f, .34f), _steel, bunker.Facing, solid: false);
            foreach (float x in new[] { -1.63f, 1.63f })
            {
                Span(shell, _concrete, x, 1.39f, .20f, 2.78f, .06f, .15f);
                float side = Mathf.Sign(x);
                Span(trim, _steel, side * 1.50f, .13f, .065f, .22f, .06f, .15f);
                Span(trim, _teal, side * 1.52f, 1.05f, .04f, .24f, .06f, .15f);
                Span(trim, _paint, side * 1.52f, 1.24f, .04f, .055f, .06f, .15f);
                Span(trim, _paint, side * 1.22f, corridorFloor + .008f, .065f, .01f, -.04f, -.2f);
                trim.Block(_teal, new Vector3(side * 1.61f, 1.40f, distance / 2f + .08f), new Vector3(.23f, 2.8f, .24f));
            }
            trim.Block(_teal, new Vector3(0f, 3.11f, distance / 2f + .08f), new Vector3(3.45f, .67f, .24f));
            trim.Block(_diffuser, new Vector3(0f, 2.81f, distance / 2f + .21f), new Vector3(2.72f, .055f, .045f));
            if (stop == 3)
            {
                float length = GarageLayout.BottomTurn;
                var throat = Child(floor, "B3 straight access", start - Site.Landing(stop) -
                    bunker.Facing * Vector3.forward * (length / 2f), bunker.Facing);
                Box(throat, "Walkway", Vector3.up * (corridorFloor - .11f),
                    new Vector3(CorridorWidth, .22f, length + .14f), _asphalt);
                Box(throat, "Soffit", Vector3.up * 2.88f, new Vector3(CorridorWidth + .32f, .2f, length + .14f), _concrete);
                foreach (float side in new[] { -1f, 1f })
                {
                    Box(throat, "Side wall", new Vector3(side * 1.63f, 1.39f, 0f),
                        new Vector3(.2f, 2.78f, length + .12f), _concrete);
                    Box(throat, "Side stripe", new Vector3(side * 1.52f, 1.05f, 0f),
                        new Vector3(.04f, .24f, length), _teal, solid: false);
                }
                Light(throat, Vector3.up * 2.6f, 5.9f, 1.75f, new Color(1f, .91f, .77f), stop: stop);
            }
            shell.Install(this, corridor, $"B{stop} passage", solid: true);
            trim.Install(this, corridor, $"B{stop} passage trim");
            int count = Mathf.CeilToInt(distance / 4f);
            for (int i = 0; i < count; i++)
            {
                float z = ((i + .5f) / count - .5f) * distance;
                Light(corridor, new Vector3(0f, 2.60f, z), 5.9f, 1.75f, new Color(1f, .91f, .77f), stop: stop);
            }

            void Span(Details batch, Material finish, float x, float y, float width, float height, float inset, float overlap)
            {
                float left = x - width * .5f, right = x + width * .5f, bottom = y - height * .5f;
                var a = Cut(left, bottom, inset);
                var b = Cut(right, bottom, inset);
                var c = new Vector3(right, bottom, distance * .5f + overlap);
                var d = new Vector3(left, bottom, c.z);
                var up = Vector3.up * height;
                batch.Quad(finish, a, b, c, d);
                batch.Quad(finish, a + up, d + up, c + up, b + up);
                batch.Quad(finish, a, a + up, b + up, b);
                batch.Quad(finish, b, b + up, c + up, c);
                batch.Quad(finish, d, c, c + up, d + up);
                batch.Quad(finish, d, d + up, a + up, a);
            }
        }

        internal void AddSigns(BunkerSigns signs, BunkerSite bunker)
        {
            for (int bay = 0; bay < GarageLayout.BayCount; bay++)
            {
                int stop = GarageLayout.FloorForBay(bay + 1);
                var facing = Site.BayFacing(bay);
                signs.Add(_floors[stop - 1], $"garage-bay-{bay + 1:00}", $"B{stop}  /  BAY {bay + 1:00}",
                    Site.BayPosition(bay) - Site.Landing(stop) + facing * new Vector3(0, 2.35f, 3.12f),
                    facing, new Vector2(1.93f, .52f), _steel);
            }
            for (int stop = 1; stop <= GarageLayout.Floors; stop++)
            {
                var floor = _floors[stop - 1];
                if (floor.Find($"B{stop} garage access") is not { } corridor || corridor == null) continue;
                float distance = Vector3.Distance(Site.CorridorStart(bunker, stop), Site.CorridorEnd(bunker, stop));
                signs.Add(corridor, $"garage-b{stop}", $"B{stop}  /  BUNKER", new Vector3(0f, 3.14f, distance / 2f + .22f),
                    Quaternion.Euler(0, 180f, 0f), new Vector2(2.52f, .45f), _steel);
                int first = GarageLayout.FirstBay(stop);
                signs.Add(floor, $"b{stop}-garage", $"B{stop}  /  BAYS {first:00}-{first + GarageLayout.BaysPerFloor - 1:00}",
                    _corridorEntrance - Site.Floor + bunker.Facing * new Vector3(0f, 3.13f, .25f),
                    bunker.Facing, new Vector2(2.51f, .41f), _steel);
            }
        }

        private void Ring(Transform parent, string name, float y, List<float> angles, Material material,
            Vector2? innerEdge, float outerRadius = BunkerGarageSite.Radius, bool ceiling = false)
        {
            var vertices = new Vector3[angles.Count * 2];
            var uv = new Vector2[vertices.Length];
            var indices = new int[angles.Count * 6];
            for (int i = 0; i < angles.Count; i++)
            {
                Vector3 direction = Radial(angles[i]);
                Vector3 shaft = Quaternion.Inverse(Site.Facing) * direction;
                float DistanceTo(Vector2 edge) => Mathf.Min(edge.x / Mathf.Abs(shaft.x), edge.y / Mathf.Abs(shaft.z));
                float inner = innerEdge is { } edge ? DistanceTo(edge) : GarageLayout.TurntableRadius;
                vertices[2 * i] = direction * inner + Vector3.up * y;
                vertices[2 * i + 1] = direction * outerRadius + Vector3.up * y;
                uv[2 * i] = new Vector2(vertices[2 * i].x, vertices[2 * i].z) * .42f;
                uv[2 * i + 1] = new Vector2(vertices[2 * i + 1].x, vertices[2 * i + 1].z) * .42f;
                int next = ((i + 1) % angles.Count) * 2;
                int start = 6 * i;
                indices[start] = 2 * i;
                indices[start + 1] = 2 * i + 1;
                indices[start + 2] = next + 1;
                indices[start + 3] = 2 * i;
                indices[start + 4] = next + 1;
                indices[start + 5] = next;
            }
            if (ceiling) Array.Reverse(indices);
            var renderer = MeshGeometry(parent, name, vertices, indices, uv, material);
            if (ceiling) renderer.shadowCastingMode = ShadowCastingMode.TwoSided;
        }

        private Vector2 SurfaceEntrance()
        {
            var entrance = Child(_root, "Motor pool vehicle entrance", Site.Surface, Site.Facing);
            var trim = new Details();
            float halfCutX = 0f, halfCutZ = 0f;
            foreach (float x in new[] { Site.ShaftCut.min.x, Site.ShaftCut.max.x })
            foreach (float z in new[] { Site.ShaftCut.min.z, Site.ShaftCut.max.z })
            {
                var corner = entrance.InverseTransformPoint(new Vector3(x, Site.Surface.y, z));
                halfCutX = Mathf.Max(halfCutX, Mathf.Abs(corner.x) + .05f);
                halfCutZ = Mathf.Max(halfCutZ, Mathf.Abs(corner.z) + .05f);
            }
            float width = Mathf.Max(6.85f, 2f * halfCutX + .45f);
            float depth = Mathf.Max(10.50f, 2f * halfCutZ + .46f);
            float halfLiftWidth = BunkerGarageSite.LiftWidth / 2f;
            float halfLiftLength = BunkerGarageSite.LiftLength / 2f;
            float sideWidth = width / 2f - halfLiftWidth;
            foreach (float sign in new[] { -1f, 1f })
            {
                Box(entrance, "Lift collar side", new Vector3(sign * (halfLiftWidth + sideWidth / 2f), -.43f, 0f),
                    new Vector3(sideWidth + .04f, .86f, depth), _concrete);
                Box(entrance, "Headhouse side wall", new Vector3(sign * (width / 2f - .14f), 1.80f, 0f),
                    new Vector3(.28f, 3.60f, depth), _concrete);
                Box(entrance, "Door opening jamb", new Vector3(sign * (width / 2f - .32f), 1.62f, depth / 2f),
                    new Vector3(.65f, 3.24f, .3f), _steel);
                Box(entrance, "Lift collar end", new Vector3(0f, -.43f, sign * (depth / 2f + halfLiftLength) / 2f),
                    new Vector3(BunkerGarageSite.LiftWidth + .03f, .86f, depth / 2f - halfLiftLength + .03f), _concrete);
                trim.Block(_teal, new Vector3(sign * width / 2f, 1.05f, 0f), new Vector3(.04f, .24f, depth));
                trim.Block(_paint, new Vector3(sign * width / 2f, 1.24f, 0f), new Vector3(.04f, .055f, depth));
                trim.Block(_steel, new Vector3(sign * width / 2f, .14f, 0f), new Vector3(.10f, .54f, depth));
                for (int band = 0; band < 3; band++)
                    trim.Block(_yellow, new Vector3(sign * (width / 2f - .54f), .42f + band * .38f, depth / 2f + .16f),
                        new Vector3(.18f, .18f, .035f));
            }
            Box(entrance, "Headhouse rear wall", new Vector3(0f, 1.80f, -depth / 2f + .14f),
                new Vector3(width, 3.60f, .28f), _concrete);
            Box(entrance, "Headhouse roof", new Vector3(0f, 3.63f, .04f),
                new Vector3(width + .42f, .27f, depth + .49f), _concrete, castsShadow: true);
            Box(entrance, "Door header", new Vector3(0f, 3.31f, depth / 2f + .045f),
                new Vector3(width, .61f, .41f), _steel);
            trim.Block(_steel, new Vector3(0f, 3.76f, .04f), new Vector3(width + .53f, .15f, depth + .58f));
            trim.Block(_teal, new Vector3(0f, 3.61f, depth / 2f + .29f), new Vector3(width + .42f, .13f, .055f));
            trim.Block(_teal, new Vector3(0f, 1.05f, -depth / 2f), new Vector3(width, .24f, .04f));
            trim.Block(_paint, new Vector3(0f, 1.24f, -depth / 2f), new Vector3(width, .055f, .04f));
            // The end wall doubles as a centring target for vehicles entering from the street.
            trim.Block(_steel, new Vector3(0f, 1.34f, -depth / 2f + .30f), new Vector3(2.14f, .60f, .065f));
            foreach (float side in new[] { -1f, 1f })
                for (int mark = 0; mark < 3; mark++)
                    trim.Block(_yellow, new Vector3(side * (.25f + mark * .28f), 1.34f, -depth / 2f + .35f),
                        new Vector3(.14f, .46f, .045f), Quaternion.Euler(0f, 0f, side * 25f));
            Sign(entrance, "Vehicle entrance sign", new Vector3(0f, 3.29f, depth / 2f + .275f),
                Quaternion.Euler(0f, 180f, 0f), new Vector2(3.43f, .41f), "BUNKER  /  MOTOR POOL", _steel);
            Light(entrance, new Vector3(0f, 3.30f, depth / 2f - .65f),
                8.2f, 2.25f, new Color(1f, .90f, .72f), exterior: true);
            Light(entrance, new Vector3(0f, 3.30f, -2.3f),
                6.8f, 1.85f, new Color(1f, .93f, .81f), exterior: true);

            // A concrete apron blends the lift threshold into the surveyed ground.
            var ramp = new Vector3[8];
            var indices = new int[18];
            var uv = new Vector2[8];
            for (int strip = 0; strip < 4; strip++)
            {
                float z = Mathf.Lerp(depth / 2f - .04f, Site.ApronLength, strip / 3f);
                for (int side = 0; side < 2; side++)
                {
                    float x = width * (side == 0 ? -.48f : .48f);
                    float y = strip == 0 ? 0f : Site.Ground(Site.ToSurface(new Vector3(x, 0f, z))) - Site.Surface.y + .055f;
                    ramp[strip * 2 + side] = new Vector3(x, y, z);
                    uv[strip * 2 + side] = new Vector2(x / 3f, z / 3f);
                }
                if (strip == 3) continue;
                int index = strip * 6, vertex = strip * 2;
                indices[index] = vertex;
                indices[index + 1] = vertex + 2;
                indices[index + 2] = vertex + 1;
                indices[index + 3] = vertex + 1;
                indices[index + 4] = vertex + 2;
                indices[index + 5] = vertex + 3;
            }
            var apronMaterial = new Material(_concrete) { name = "Broom-finished driveway", color = new Color(.40f, .41f, .40f) };
            Remember(apronMaterial);
            if (apronMaterial.HasProperty("_Smoothness")) apronMaterial.SetFloat("_Smoothness", .08f);
            MeshGeometry(entrance, "Drive-on apron", ramp, indices, uv, apronMaterial);

            // Follow both triangles of each surveyed strip, including its diagonal crease.
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * 1.66f;
                float left = .5f + (x - .055f) / (width * .96f);
                float right = .5f + (x + .055f) / (width * .96f);
                var lift = Vector3.up * .014f;
                for (int i = 0; i < ramp.Length - 2; i += 2)
                {
                    var a = ramp[i] + lift;
                    var b = ramp[i + 1] + lift;
                    var c = ramp[i + 2] + lift;
                    var d = ramp[i + 3] + lift;
                    var p = Vector3.Lerp(c, b, left);
                    var q = Vector3.Lerp(c, b, right);
                    trim.Quad(_yellow, Vector3.Lerp(a, b, left), p, q, Vector3.Lerp(a, b, right));
                    trim.Quad(_yellow, p, Vector3.Lerp(c, d, left), Vector3.Lerp(c, d, right), q);
                }
                trim.Block(_yellow, new Vector3(x, .01f, (depth / 2f + halfLiftLength) / 2f),
                    new Vector3(.11f, .01f, depth / 2f - halfLiftLength));
            }
            trim.Install(this, entrance, "Headhouse trim");
            float height = Site.Surface.y - Site.Floor.y - BunkerGarageSite.WallHeight;
            // Keep the shaft lining just below the flush collar and its painted approach.
            float liningY = -height / 2f - .025f;
            for (int side = -1; side <= 1; side += 2)
            {
                Box(entrance, "Lift shaft side", new Vector3(side * (halfLiftWidth + .125f), liningY, 0f),
                    new Vector3(.25f, height + .03f, BunkerGarageSite.LiftLength + .35f), _concrete, castsShadow: true);
                Box(entrance, "Lift shaft end", new Vector3(0f, liningY, side * (halfLiftLength + .125f)),
                    new Vector3(BunkerGarageSite.LiftWidth, height + .03f, .25f), _concrete, castsShadow: true);
            }
            return new Vector2(width / 2f, depth / 2f);
        }

        // Batch the painted lines, fittings and trim once per material and moving part.
        // Each quad has its own vertices so the edges stay flat-shaded.
        internal sealed class Details
        {
            private readonly Dictionary<Material, List<Vector3>> _faces = new();

            internal void Quad(Material finish, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                if (!_faces.TryGetValue(finish, out var vertices))
                    _faces.Add(finish, vertices = new List<Vector3>());
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(c);
                vertices.Add(d);
            }

            internal void Block(Material finish, Vector3 center, Vector3 size, Quaternion? facing = null)
            {
                var rotation = facing ?? Quaternion.identity;
                var x = rotation * Vector3.right * (size.x * .5f);
                var y = rotation * Vector3.up * (size.y * .5f);
                var z = rotation * Vector3.forward * (size.z * .5f);
                Face(center + y, z, x);
                Face(center - y, x, z);
                Face(center + z, x, y);
                Face(center - z, y, x);
                Face(center + x, y, z);
                Face(center - x, z, y);

                void Face(Vector3 origin, Vector3 u, Vector3 v) =>
                    Quad(finish, origin - u - v, origin + u - v, origin + u + v, origin - u + v);
            }

            internal void Install(BunkerGarage garage, Transform parent, string name, bool solid = false) =>
                Install(garage.Remember, parent, name, solid);

            internal void Install(Action<Object> remember, Transform parent, string name, bool solid = false)
            {
                foreach (var batch in _faces)
                {
                    var vertices = batch.Value;
                    var indices = new int[vertices.Count / 4 * 6];
                    var uv = solid ? new Vector2[vertices.Count] : null;
                    for (int v = 0, t = 0; v < vertices.Count; v += 4)
                    {
                        if (uv != null)
                        {
                            var along = (vertices[v + 1] - vertices[v]).normalized;
                            var normal = Vector3.Cross(along, vertices[v + 3] - vertices[v]).normalized;
                            var across = Vector3.Cross(normal, along);
                            for (int i = v; i < v + 4; i++)
                                uv[i] = new Vector2(Vector3.Dot(vertices[i], along), Vector3.Dot(vertices[i], across)) * .42f;
                        }
                        indices[t++] = v;
                        indices[t++] = v + 1;
                        indices[t++] = v + 2;
                        indices[t++] = v;
                        indices[t++] = v + 2;
                        indices[t++] = v + 3;
                    }
                    CreateGeometry(remember, parent, name + " - " + batch.Key.name,
                        vertices.ToArray(), indices, uv, batch.Key, solid);
                }
            }
        }

        private MeshRenderer MeshGeometry(Transform parent, string name, Vector3[] vertices, int[] indices,
            Vector2[]? uv, Material material, bool solid = true) =>
            CreateGeometry(Remember, parent, name, vertices, indices, uv, material, solid);

        private static MeshRenderer CreateGeometry(Action<Object> remember, Transform parent, string name,
            Vector3[] vertices, int[] indices, Vector2[]? uv, Material material, bool solid)
        {
            var mesh = new Mesh { name = name };
            remember(mesh);
            GameBridge.SetUnityArray(mesh, "vertices", vertices);
            if (uv != null) GameBridge.SetUnityArray(mesh, "uv", uv);
            GameBridge.SetUnityArray(mesh, "triangles", indices);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var piece = Child(parent, name, Vector3.zero).gameObject;
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = piece.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (solid) piece.AddComponent<MeshCollider>().sharedMesh = mesh;
            else renderer.shadowCastingMode = ShadowCastingMode.Off;
            return renderer;
        }

        internal void PlatformLight(Transform deck, Vector3 position) =>
            Light(deck, position, 6.1f, 1.55f, new Color(1f, .93f, .81f), Quaternion.Euler(0f, 90f, 0f));

        private void Light(Transform parent, Vector3 position, float range, float intensity, Color color,
            Quaternion? facing = null, bool exterior = false, int stop = 0)
        {
            var fixture = Child(parent, "Strip light", position, facing);
            Box(fixture, "Strip light housing", Vector3.up * .14f, new Vector3(1.42f, .10f, .24f), _steel, solid: false);
            Box(fixture, "Strip light lens", Vector3.up * .08f, new Vector3(1.28f, .04f, .16f), _diffuser, solid: false);
            var light = fixture.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = exterior ? range : range * 1.16f;
            light.intensity = exterior ? intensity : intensity * 1.55f * BunkerWorld.InteriorBrightness;
            light.color = color;
            light.shadows = LightShadows.None;
            light.enabled = false;
            if (exterior) _entranceLights.Add(light);
            else _garageLights.Add((light, stop));
        }

        internal static Transform Child(Transform parent, string name, Vector3 position, Quaternion? facing = null)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            child.localPosition = position;
            child.localRotation = facing ?? Quaternion.identity;
            return child;
        }

        internal static Transform Box(Transform parent, string name, Vector3 position, Vector3 size,
            Material material, Quaternion? facing = null, bool solid = true, bool castsShadow = false)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localRotation = facing ?? Quaternion.identity;
            box.transform.localScale = size;
            if (box.GetComponent<Renderer>() is { } renderer && renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = castsShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            if (box.GetComponent<Collider>() is { } collider && collider != null) collider.enabled = solid;
            else if (solid) box.AddComponent<BoxCollider>();
            return box.transform;
        }

        internal static Text? Sign(Transform parent, string name, Vector3 position, Quaternion facing,
            Vector2 size, string text, Material material)
        {
            Box(parent, name, position, new Vector3(size.x, size.y, .035f), material, facing, solid: false);
            return Lettering(parent, name, position, facing, size, text);
        }

        internal static Text? Lettering(Transform parent, string name, Vector3 position, Quaternion facing,
            Vector2 size, string text)
        {
            var display = new GameObject(name + " lettering");
            try
            {
                var rect = display.AddComponent<RectTransform>();
                rect.SetParent(parent, false);
                rect.localPosition = position + facing * Vector3.back * .023f;
                rect.localRotation = facing;
                rect.localScale = Vector3.one * .002f;
                rect.sizeDelta = size / .002f;
                display.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                var label = ClinicUI.Label("Label", rect, text, Mathf.RoundToInt(size.y * 290f),
                    new Color(.94f, .92f, .81f), TextAnchor.MiddleCenter);
                label.fontStyle = FontStyle.Bold;
                ClinicUI.Fit(label, 20);
                ClinicUI.Stretch(label.rectTransform, Vector2.zero, Vector2.one);
                return label;
            }
            catch (Exception error)
            {
                ClinicUI.ReportFailure("Motor pool lettering", error);
                Object.Destroy(display);
                return null;
            }
        }

        private static Vector3 Radial(float angle) =>
            new Vector3(Mathf.Sin(angle * Mathf.Deg2Rad), 0f, Mathf.Cos(angle * Mathf.Deg2Rad));
    }
}
