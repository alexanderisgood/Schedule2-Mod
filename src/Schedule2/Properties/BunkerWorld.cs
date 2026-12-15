using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Entities;
using S1API.Map;
using S1API.Property;
using S1API.Logging;
using Schedule2.Assets;
using Schedule2.Clinic;
using Schedule2.Core.Logistics;
using Schedule2.Logistics;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Schedule2.Properties
{
    internal sealed class BunkerWorld
    {
        private const string Name = "Sublevel Bunker";
        private const string MapId = "schedule2:sublevel_bunker";
        internal const float InteriorBrightness = 1.12f;
        private static readonly Quaternion ImportFacing = Quaternion.Euler(0f, 180f, 0f);
        private const float ImportedSlabDepth = .24f;
        private static readonly Log Logger = new Log("Schedule2.Bunker");
        private readonly BunkerSite _site;
        private readonly GameObject _root;
        private readonly BunkerLift? _lift;
        private readonly BunkerGarage? _garage;
        private readonly List<Object> _landingAssets = new();
        private readonly BunkerSavePoints? _savePoints;
        private readonly MarketTunnel? _market;
        internal bool VisitingMarket => _market?.Visiting == true;
        internal FreightLift? Freight { get; }
        private readonly BunkerSigns _signs = new();
        private readonly ClinicLandscaping _entranceLandscaping = new();
        private readonly Dictionary<int, Component> _furniture = new();
        private readonly Queue<int> _furnitureChecks = new();
        private readonly List<object> _boxedIndices = new();
        private readonly object[] _itemIndex = new object[1];
        private readonly GameObject[] _lighting = new GameObject[3];
        private int _litFloors;
        private GameObject? _stairLights;
        private MapPOI? _marker;
        private MapPOI? _garageMarker;
        internal Transform Interior { get; }
        internal BunkerGarageSite? GarageSite => _garage?.Site;
        internal BunkerGarage? Garage => _garage;
        private bool _wasInside;
        private Camera? _interiorCamera;
        private bool _previousOcclusion;
        private float _previousFarClip;
        private bool _limitedViewDistance;
        private float _nextFurnitureScan;
        private int _furnitureCursor;
        private bool _furnitureWarning;
#if GARAGE_PLAYTEST
        internal static bool CompareUnrestrictedRendering;
#endif
        private readonly MethodInfo? _setFurnitureCulled = AccessTools.Method(
            GameBridge.GetGameType("ScheduleOne.EntityFramework.BuildableItem"), "SetCulled", new[] { typeof(bool) });
        private readonly object[] _showFurniture = { false };

        internal static bool ModelsReady => BundleLoader.LoadAuthoredPrefab("bunker_headhouse") != null &&
            BundleLoader.LoadAuthoredPrefab("bunker_interior") != null &&
            BunkerLift.ModelsReady;

        internal BunkerWorld(BunkerSite site)
        {
            _site = site;
            _root = new GameObject(Name);
            _root.SetActive(false);
            SceneManager.MoveGameObjectToScene(_root, SceneManager.GetSceneByName("Main"));
            try
            {
                var portal = AddModel("bunker_headhouse", site.Position, site.EntranceFacing * ImportFacing);
                Quaternion orientation = site.Facing * ImportFacing;
                Interior = new GameObject("Bunker navigation geometry").transform;
                Interior.SetParent(_root.transform, false);
                var shell = AddModel("bunker_interior", site.Basement - Vector3.up * ImportedSlabDepth, orientation);
                shell.transform.SetParent(Interior, true);
                var concrete = GameBridge.ComponentsInHierarchy<MeshRenderer>(portal.transform)
                    .SelectMany(BundleLoader.Materials)
                    .FirstOrDefault(material => material != null && material.name.StartsWith("label_bunker_concrete"));
                _lift = new BunkerLift(site, _root.transform, concrete, ImportFacing);
                BunkerGarage? garage = null;
                try
                {
                    if (BunkerGarageSite.Find(site) is { } garageSite)
                    {
                        garage = new BunkerGarage(garageSite, site, _root.transform, concrete);
                    }
                    else Logger.Warning("No clear terrain approach was found for the motor pool.");
                }
                catch (System.Exception error)
                {
                    Logger.Warning($"Could not install the motor pool: {error}");
                }
                // Put the shaft on the side away from the motor pool passage, which
                // can run at an angle depending on the road chosen on this map.
                int wing = garage != null && site.InteriorOffset(garage.Site.Floor).x < 0f ? 1 : -1;
                var finishes = new LandingFinishes(concrete, _landingAssets.Add);
                BunkerFitout.Build(site, _root.transform, finishes);
                var interiorConcrete = concrete;
                try
                {
                    interiorConcrete = BunkerFitout.AddSurfaceFill(shell, finishes) ?? concrete;
                }
                catch (System.Exception error)
                {
                    Logger.Warning($"Using direct bunker lighting only. {error.GetBaseException().Message}");
                }
                FreightLift? freight = null;
                try
                {
                    freight = new FreightLift(site, _root.transform, wing, finishes);
                }
                catch (System.Exception error)
                {
                    Logger.Warning($"Freight lift unavailable. {error.GetBaseException().Message}");
                }
                try
                {
                    // Build the passage before cutting the opening, so there is always a
                    // floor behind the threshold. Its exit faces away from the freight car.
                    MarketTunnel? tunnel = null;
                    try { tunnel = new MarketTunnel(site, _root.transform, -wing, finishes, concrete, garage != null); }
                    catch (System.Exception error)
                    {
                        Logger.Warning($"Market tunnel unavailable. {error.GetBaseException().Message}");
                    }
                    if (OpenRearWalls(shell, garage != null, freight != null ? wing : 0, tunnel?.X, interiorConcrete))
                    {
                        Freight = freight;
                        _market = tunnel;
                    }
                    else
                    {
                        tunnel?.Dispose();
                        if (garage != null)
                        {
                            garage.Dispose();
                            garage = null;
                            Logger.Warning("The rear walls could not be opened for the motor pool.");
                        }
                    }
                    _garage = garage;
                    if (_garage != null) _garage.Interior.SetParent(Interior, true);
                    if (Freight == null) Logger.Warning("Freight lift disabled. The bunker needs three clear rear openings.");
                    _garage?.AddSigns(_signs, site);
                }
                finally
                {
                    if (Freight == null) freight?.Dispose();
                    if (_garage == null) garage?.Dispose();
                }
                _savePoints = new BunkerSavePoints(site, _root.transform, wing, finishes);
                if (concrete != null) _signs.BuildRooms(site, _root.transform,
                    _garage?.SignMaterial ?? concrete, _garage != null, Freight?.X > 0f);
                AddLights();
                _root.SetActive(true);
                Physics.SyncTransforms();
            }
            catch
            {
                Clear();
                throw;
            }
        }

        internal void ClearEntranceFoliage()
        {
            // The pedestrian entrance and the vehicle lift share Main Terrain. Edit each
            // tree batch once so disposal restores the original for both entrances.
            var inverse = Quaternion.Inverse(_site.EntranceFacing);
            bool OnApron(Vector3 point)
            {
                var local = inverse * (point - _site.Position);
                return Mathf.Abs(local.x) <= 2.98f && local.z is >= -4.45f and <= 2.65f ||
                       Mathf.Abs(local.x) <= 1.85f && local.z is >= -5.2f and < -4.45f;
            }
            bool OverlapsBranches(Vector3 point)
            {
                var local = inverse * (point - _site.Position);
                return Mathf.Abs(local.x) < 4.45f && Mathf.Abs(local.y) < 3.6f &&
                       local.z is > -5.8f and < 3.6f || GarageSite?.OverlapsEntranceFoliage(point) == true;
            }
            _entranceLandscaping.ClearTrees(_site.Position, OverlapsBranches, "bunker entrances",
                point => Mathf.Abs(point.y - _site.Position.y) < 1.7f && OnApron(point));
            _entranceLandscaping.ClearGroundCover(_site.Position, 6.1f, OnApron, "bunker lift");
            if (GarageSite is not { } garage) return;
            _entranceLandscaping.ClearGroundCover(garage.Surface, garage.ApronLength + 1.1f,
                garage.OverlapsEntranceGroundCover, "bunker motor pool");
        }

        internal void Refresh(PropertyWrapper? property)
        {
            if (property == null || Player.Local is not { } player)
            {
                _signs.SetVisible(true);
                return;
            }
            var position = player.Position;
            bool owned = property.IsOwned;
            _lift?.Refresh(owned, property.Price, position);
            _garage?.Refresh(owned, position);
            Freight?.Refresh(owned, position);
            _market?.Refresh(owned, position);
            if (_marker == null || _marker.IsRemoved)
                _marker = new MapPOIBuilder(MapId).WithLabel(Name).WithPosition(_site.Approach)
                    .WithTextVisibility(MapPOITextVisibility.Always).Build();
            if (owned && GarageSite is { } garageSite && (_garageMarker == null || _garageMarker.IsRemoved))
                _garageMarker = new MapPOIBuilder(MapId + ":motor_pool").WithLabel("Bunker Motor Pool")
                    .WithPosition(garageSite.Approach).WithTextVisibility(MapPOITextVisibility.Always).Build();
            Vector3 offset = _site.InteriorOffset(position);
            bool inBunker = _site.ContainsInterior(position) || Freight?.Contains(position) == true ||
                _market?.Contains(position) == true;
            if (inBunker || _wasInside || !owned) _savePoints?.Refresh(owned);
            bool inGarage = GarageSite?.ContainsUnderground(position, _site) == true;
            bool inside = inBunker || inGarage || _lift?.BelowSurface(position) == true;
            if (_wasInside && !inside && offset.y < -.25f && Mathf.Abs(offset.x) < 14f && Mathf.Abs(offset.z) < 12.5f)
                RecoverPlayer(_site.UpperLanding, _site.Facing);
            bool inRooms = inBunker || inGarage && GarageSite is { } garage &&
                position.y < garage.Floor.y + BunkerGarageSite.WallHeight;
            var camera = Camera.main;
            RefreshSigns(owned, position, inside, inGarage, camera);
#if GARAGE_PLAYTEST
            inRooms &= !CompareUnrestrictedRendering;
#endif
            UpdateCamera(inside ? camera : null, inRooms);
            if (inside)
            {
                if (property.IsContentCulled) property.IsContentCulled = false;
                if (!_wasInside || _furnitureCursor != 0 || Time.unscaledTime >= _nextFurnitureScan)
                {
                    try
                    {
                        FindFurniture(property, entering: !_wasInside);
                        if (_furnitureCursor == 0) _furnitureWarning = false;
                    }
                    catch (System.Exception error)
                    {
                        _furnitureCursor = 0;
                        _nextFurnitureScan = Time.unscaledTime + 3;
                        if (!_furnitureWarning)
                            Logger.Warning($"Refreshing bunker furniture: {error.GetBaseException().Message}");
                        _furnitureWarning = true;
                    }
                }
            }
            if (inside != _wasInside) _stairLights?.SetActive(inside);
            _wasInside = inside;
            int level = Mathf.Clamp(Mathf.FloorToInt((offset.y + .05f) / BunkerSite.FloorRise), 0, 2);
            // Keep the visible landing lit before the player steps onto the first tread
            // and until they leave the stairwell, in either direction.
            bool nearLanding = inside && offset.z is >= .6f and <= 11.35f;
            // The two views overlap across the centre lane. Crossing it on B2
            // should not extinguish both landings in the middle of the turn.
            bool upperFlight = nearLanding && level >= 1 && offset.x is > -5.18f and < .83f;
            bool lowerFlight = nearLanding && level <= 1 && offset.x is > -.83f and < 5.18f;
            int floors = inside ? 1 << level : 0;
            if (upperFlight) floors |= 0b110;
            if (lowerFlight) floors |= 0b011;
            if (floors == _litFloors) return;
            for (int index = 0; index < _lighting.Length; index++)
                if (((floors ^ _litFloors) & (1 << index)) != 0)
                    _lighting[index].SetActive((floors & (1 << index)) != 0);
            _litFloors = floors;
        }

        private void RefreshSigns(bool owned, Vector3 player, bool inside, bool inGarage, Camera? camera)
        {
            // Give either viewpoint plenty of approach distance at both shafts.
            // Different entry/exit radii prevent toggles along the boundary.
            float radius = _signs.Visible ? 40f : 32f;
            bool NearEntrance(Vector3 p) => (p - _site.Position).sqrMagnitude <= radius * radius ||
                GarageSite is { } site && (p - site.Surface).sqrMagnitude <= radius * radius;
            var view = camera == null ? player : camera.transform.position;
            bool visible = inside || camera == null || NearEntrance(player) || NearEntrance(view) ||
                ContainsUnderground(view);
#if GARAGE_PLAYTEST
            visible |= CompareUnrestrictedRendering;
#endif
            _signs.SetVisible(visible);
            // A sphere around the garage also covers the street above it. Don't
            // request dispatch snapshots for signs separated by solid terrain.
            bool nearBays = visible && GarageSite is { } garage &&
                ((inGarage && (player - garage.Floor).sqrMagnitude <= 23f * 23f) ||
                 ((view - garage.Floor).sqrMagnitude <= 23f * 23f && garage.ContainsUnderground(view, _site)));
            _signs.Refresh(owned, nearBays);
        }

        internal void Clear()
        {
            UpdateCamera(null, false);
            _signs.Dispose();
            _entranceLandscaping.Dispose();
            _lift?.Dispose();
            Freight?.Dispose();
            _savePoints?.Dispose();
            _market?.Dispose();
            _garage?.Dispose();
            foreach (var resource in _landingAssets) Object.Destroy(resource);
            _landingAssets.Clear();
            _garageMarker?.Remove();
            _marker?.Remove();
            if (_root != null) Object.Destroy(_root);
        }

        internal void TickLift()
        {
            _lift?.Tick();
            _garage?.Tick();
            Freight?.Tick();
            _signs.TickEditor();
        }

        internal bool ContainsUnderground(Vector3 point) =>
            _site.ContainsInterior(point) || _lift?.BelowSurface(point) == true || Freight?.Contains(point) == true ||
            _market?.Contains(point) == true || GarageSite?.ContainsUnderground(point, _site) == true;

        internal string? RouteCrew(DispatchNative.Courier npc, bool intoBunker) =>
            _lift?.RouteCrew(npc, intoBunker, _site.ContainsInterior(npc.Position) ||
                GarageSite?.ContainsUnderground(npc.Position, _site) == true);

        internal void RestoreLanding(BunkerSite site, BunkerSite? previous)
        {
            if (Player.Local is not { } player) return;
            if (_garage is { } garage && !player.IsInVehicle && garage.Site.IsLiftShaft(player.Position) &&
                player.Position.y < garage.Site.Surface.y - .25f)
            {
                int stop = GarageLayout.NearestFloor(garage.Site.Floor.y - player.Position.y);
                RecoverPlayer(garage.Site.LiftPoint(stop, 7f) + Vector3.up * .06f, garage.Site.Facing);
                return;
            }
            if (_market != null && _garage != null && !ContainsUnderground(player.Position))
            {
                var local = site.InteriorOffset(player.Position);
                if (MarketPassage.Contains(local.x - _market.X, local.y, local.z - BunkerGarageSite.BunkerWall))
                {
                    RecoverPlayer(site.At(new Vector3(_market.X, .06f, 10.28f)), site.Facing);
                    return;
                }
            }
            // The car starts at B1. A player saved inside the shaft returns to
            // the nearest landing, even when another player saved during travel.
            if (Freight?.Contains(player.Position) == true)
            {
                var stop = FreightTrip.Nearest(site.InteriorOffset(player.Position).y);
                RecoverPlayer(site.At(new Vector3(Freight.X, FreightTrip.Deck(stop) + .06f, 10.28f)),
                    site.Facing * Quaternion.Euler(0, 180, 0));
                return;
            }
            if (_lift?.BelowSurface(player.Position) == true ||
                (!ContainsUnderground(player.Position) && previous?.ContainsInterior(player.Position) == true))
                RecoverPlayer(site.UpperLanding, site.Facing);
        }

        private bool OpenRearWalls(GameObject shell, bool garage, int wing, float? marketX, Material? concrete)
        {
            const float edge = BunkerGarageSite.BunkerWall;
            const float doorwayHalfWidth = 1.54f;
            const float doorwayHeight = 2.78f;
            var read = AccessTools.Method(typeof(Mesh), "GetTriangles", new[] { typeof(int), typeof(bool) });
            var write = typeof(Mesh).GetMethods().FirstOrDefault(method => method.Name == "SetTriangles" &&
                method.GetParameters() is var args && args.Length == 4 && args[1].ParameterType == typeof(int) &&
                (args[0].ParameterType == typeof(int[]) || args[0].ParameterType.GenericTypeArguments.Contains(typeof(int)) &&
                    args[0].ParameterType.Name.StartsWith("Il2CppStructArray", System.StringComparison.Ordinal)));
            if (read == null || write == null) return false;
            var wallParts = new List<(MeshFilter Filter, Mesh Original, int[][] Sections)>();
            var concreteFaces = new int[3];
            foreach (var filter in GameBridge.ComponentsInHierarchy<MeshFilter>(shell.transform))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                if (GameBridge.GetMember(mesh, "vertices") is not { } vertexArray) continue;
                var vertices = DispatchNative.Items(vertexArray).OfType<Vector3>()
                    .Select(vertex => _site.InteriorOffset(filter.transform.TransformPoint(vertex))).ToArray();
                var sections = new int[mesh.subMeshCount][];
                bool changed = false;
                for (int section = 0; section < sections.Length; section++)
                {
                    if (read.Invoke(mesh, new object[] { section, true }) is not { } nativeTriangles) return false;
                    var triangles = DispatchNative.Items(nativeTriangles).OfType<int>().ToArray();
                    var kept = new List<int>(triangles.Length);
                    for (int index = 0; index < triangles.Length; index += 3)
                    {
                        var a = vertices[triangles[index]];
                        var b = vertices[triangles[index + 1]];
                        var c = vertices[triangles[index + 2]];
                        // B3's old banks and pipes are baked into the same mesh as the floor.
                        // Keep the lining and structural faces, and update the collider too.
                        if (ServicePart(a) && ServicePart(b) && ServicePart(c))
                        {
                            changed = true;
                            continue;
                        }
                        int level = (int)Mathf.Floor((a.y + .01f) / BunkerSite.FloorRise);
                        if (level >= 0 && level < GarageLayout.Floors)
                        {
                            float height = level * BunkerSite.FloorRise;
                            bool wall = IsRearWall(a, height) && IsRearWall(b, height) && IsRearWall(c, height);
                            if (wall || (wing != 0 || level == 0 && marketX.HasValue) &&
                                IsStripe(a, height) && IsStripe(b, height) && IsStripe(c, height) &&
                                (a.x * wing > 0 || level == 0 && marketX.HasValue && a.x * marketX.Value > 0))
                            {
                                if (wall) concreteFaces[level]++;
                                changed = true;
                                continue;
                            }
                        }
                        kept.Add(triangles[index]);
                        kept.Add(triangles[index + 1]);
                        kept.Add(triangles[index + 2]);
                    }
                    sections[section] = kept.ToArray();
                }
                if (changed) wallParts.Add((filter, mesh, sections));
            }
            // Verify every requested floor before changing any shared geometry.
            if (concreteFaces.Any(faces => faces < 8)) return false;
            var material = concrete != null ? concrete : wallParts[0].Filter.GetComponent<Renderer>().sharedMaterial;
            for (int level = 0; level < GarageLayout.Floors; level++)
            {
                var replacement = BunkerGarage.Child(Interior, $"B{3 - level} rear wall",
                    _site.At(new Vector3(0f, level * BunkerSite.FloorRise, edge)), _site.Facing);
                var openings = new List<(float X, float Half, float Height)>();
                if (level == 0 && marketX.HasValue)
                    openings.Add((marketX.Value, MarketPassage.HalfWidth, MarketPassage.Height));
                if (garage) openings.Add((0f, doorwayHalfWidth, doorwayHeight));
                if (wing != 0) openings.Add((wing * BunkerLayout.FreightX, 1.25f, 2.42f));
                float left = -13f;
                foreach (var door in openings.OrderBy(d => d.X))
                {
                    Fill(left, door.X - door.Half);
                    BunkerGarage.Box(replacement, "Door header", new Vector3(door.X, (door.Height + 3.88f) / 2f, 0f),
                        new Vector3(door.Half * 2f + .02f, 3.88f - door.Height, .28f), material);
                    left = door.X + door.Half;
                }
                Fill(left, 13f);

                void Fill(float from, float to) => BunkerGarage.Box(replacement, "Concrete wall",
                    new Vector3((from + to) * .5f, 1.94f, 0f), new Vector3(to - from, 3.88f, .28f), material);
            }
            foreach (var part in wallParts)
            {
                var mesh = Object.Instantiate(part.Original);
                mesh.name = part.Original.name + " with landing openings";
                for (int section = 0; section < part.Sections.Length; section++)
                    write.Invoke(mesh, new[] { GameBridge.UnityArray(write.GetParameters()[0].ParameterType, part.Sections[section]),
                        (object)section, true, 0 });
                _landingAssets.Add(mesh);
                part.Filter.sharedMesh = mesh;
                part.Filter.GetComponent<MeshCollider>().sharedMesh = mesh;
            }
            return true;

            // The original painted dado is a shallow solid box. Remove only the
            // strip through this doorway so neither its mesh nor collider spans the car.
            bool ServicePart(Vector3 p) => BunkerLayout.LegacyServiceVertex(p.x, p.y, p.z);

            bool IsStripe(Vector3 p, float y) => Mathf.Abs(p.x) is >= 1.68f and <= 5.74f &&
                p.z is > 11.25f and < 11.38f && p.y - y is > 1.1f and < 1.26f;

            bool IsRearWall(Vector3 point, float level) => Mathf.Abs(point.z - edge) < .147f &&
                point.y >= level - .008f && point.y <= level + 3.885f &&
                Mathf.Abs(point.x) is > 12.94f and < 13.025f;
        }

        private void UpdateCamera(Camera? camera, bool enclosed)
        {
            if (_interiorCamera != camera)
            {
                if (_interiorCamera != null)
                {
                    _interiorCamera.useOcclusionCulling = _previousOcclusion;
                    if (_limitedViewDistance) _interiorCamera.farClipPlane = _previousFarClip;
                }
                _interiorCamera = camera;
                _limitedViewDistance = false;
                if (camera == null) return;
                // The bunker sits below the level's baked visibility cells.
                _previousOcclusion = camera.useOcclusionCulling;
                camera.useOcclusionCulling = false;
            }
            if (camera == null || enclosed == _limitedViewDistance) return;
            if (enclosed)
            {
                _previousFarClip = camera.farClipPlane;
                // The rooms and garage fit inside this distance, even along their longest diagonal.
                camera.farClipPlane = Mathf.Min(_previousFarClip, 64f);
            }
            else camera.farClipPlane = _previousFarClip;
            _limitedViewDistance = enclosed;
        }

        private void FindFurniture(PropertyWrapper property, bool entering)
        {
            // Show everything immediately on entry. Then split a sweep across
            // six 250 ms refreshes, including same-count replacements.
            if (entering) _furnitureCursor = 0;
            if (_furnitureCursor == 0) _nextFurnitureScan = Time.unscaledTime + (entering ? .25f : 1.5f);
            object? native = GameBridge.GetMember(property, "InnerProperty");
            object? items = native == null ? null : GameBridge.GetMember(native, "BuildableItems");
            if (items == null || GameBridge.GetMember(items, "Count") is not int count)
            {
                _furnitureCursor = 0;
                _nextFurnitureScan = Time.unscaledTime + 1.5f;
                return;
            }
            var indexer = items.GetType().GetProperty("Item", new[] { typeof(int) });
            int batch = Mathf.Max(16, (count + 5) / 6);
            int end = entering ? count : Mathf.Min(count, _furnitureCursor + batch);
            for (int index = _furnitureCursor; index < end; index++)
            {
                if (index == _boxedIndices.Count) _boxedIndices.Add(index);
                _itemIndex[0] = _boxedIndices[index];
                if (indexer?.GetValue(items, _itemIndex) is not Component item || item == null) continue;
                int id = item.GetInstanceID();
                bool tracked = _furniture.TryGetValue(id, out var previous);
                if (tracked && (ReferenceEquals(previous, item) || previous == item) ||
                    !_site.ContainsInterior(item.transform.position)) continue;
                _setFurnitureCulled?.Invoke(item, _showFurniture);
                var meshes = CullTargets<MeshRenderer>(item, "MeshesToCull").ToArray();
                if (meshes.Length == 0)
                    meshes = CullTargets<GameObject>(item, "GameObjectsToCull")
                        .SelectMany(root => GameBridge.ComponentsInHierarchy<MeshRenderer>(root.transform))
                        .Where(IsVisible).ToArray();
                if (meshes.Length == 0)
                    meshes = GameBridge.ComponentsInHierarchy<MeshRenderer>(item.transform).Where(IsVisible).ToArray();

                var network = GameBridge.GetNativeComponent(item.gameObject, "FishNet.Object.NetworkObject");
                var observer = network == null ? null : GameBridge.GetMember(network, "NetworkObserver");
                if (observer != null)
                    AccessTools.Method(observer.GetType(), "SetUpdateHostVisibility", new[] { typeof(bool) })
                        ?.Invoke(observer, _showFurniture);
                foreach (var mesh in meshes)
                    if (mesh != null) mesh.allowOcclusionWhenDynamic = false;
                _furniture[id] = item;
                if (!tracked) _furnitureChecks.Enqueue(id);
            }
            _furnitureCursor = end >= count ? 0 : end;
            // Unity's destroyed-object check also crosses into native code.
            // Rotate through the tracked IDs instead of a second full sweep.
            int checks = Mathf.Min(_furnitureChecks.Count, batch);
            for (int i = 0; i < checks; i++)
            {
                int id = _furnitureChecks.Dequeue();
                if (_furniture[id] == null) _furniture.Remove(id);
                else _furnitureChecks.Enqueue(id);
            }
        }

        private static bool IsVisible(MeshRenderer mesh) => mesh.enabled && mesh.gameObject.activeInHierarchy;

        private static IEnumerable<T> CullTargets<T>(Component item, string member) where T : Object
        {
            var targets = GameBridge.GetMember(item, member);
            if (targets is IEnumerable<T> enumerable)
            {
                foreach (var target in enumerable)
                    if (target != null) yield return target;
                yield break;
            }
            if (targets == null || (GameBridge.GetMember(targets, "Count") ?? GameBridge.GetMember(targets, "Length")) is not int count)
                yield break;

            var indexer = targets.GetType().GetProperty("Item", new[] { typeof(int) });
            var arguments = new object[1];
            for (int index = 0; index < count; index++)
            {
                arguments[0] = index;
                if (indexer?.GetValue(targets, arguments) is T target && target != null) yield return target;
            }
        }

        private GameObject AddModel(string asset, Vector3 position, Quaternion rotation)
        {
            var prefab = BundleLoader.LoadAuthoredPrefab(asset)!;
            var model = Object.Instantiate(prefab, _root.transform);
            model.name = asset;
            model.transform.SetPositionAndRotation(position, rotation);
            foreach (var filter in GameBridge.ComponentsInHierarchy<MeshFilter>(model.transform))
            {
                if (filter.sharedMesh == null) continue;
                filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            }
            model.SetActive(true);
            return model;
        }

        private void AddLights()
        {
            for (int level = 0; level < _lighting.Length; level++)
            {
                var group = new GameObject("B" + (3 - level) + " ceiling lights");
                group.transform.SetParent(_root.transform, false);
                _lighting[level] = group;
                float height = level * BunkerSite.FloorRise + 3.57f;
                var white = level == 1 ? new Color(.89f, .97f, 1f) : new Color(1f, .91f, .79f);
                foreach (float z in BunkerFitout.HallLights)
                    AddCeilingLight(group.transform, _site.At(new Vector3(0f, height, z)), white, 7.4f, 3.4f * InteriorBrightness);
                float roomHeight = level * BunkerSite.FloorRise + BunkerRoomLighting.Height;
                var roomWhite = level == 1 ? new Color(.94f, .98f, 1f) : new Color(1f, .97f, .92f);
                foreach (var (x, z, intensity) in BunkerRoomLighting.Fixtures())
                    AddCeilingLight(group.transform, _site.At(new Vector3(x, roomHeight, z)), roomWhite,
                        BunkerRoomLighting.Range, intensity * InteriorBrightness,
                        BunkerRoomLighting.InnerAngle, BunkerRoomLighting.OuterAngle);
                group.SetActive(false);
            }

            _stairLights = new GameObject("Stairwell lights");
            _stairLights.transform.SetParent(_root.transform, false);
            for (int index = 0; index < 2; index++)
            {
                var fixture = new GameObject("Stairwell light");
                fixture.transform.SetParent(_stairLights.transform, false);
                fixture.transform.position = _site.At(new Vector3(index == 0 ? 2.62f : -2.62f,
                    (index + 1) * BunkerSite.FloorRise + 1.75f, 6.05f));
                var light = fixture.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 8.5f;
                light.intensity = 3.25f * InteriorBrightness;
                light.color = new Color(1f, .91f, .76f);
            }
            _stairLights.SetActive(false);
            AddCeilingLight(_root.transform, _site.Position + _site.EntranceFacing * new Vector3(0f, 2.59f, -2.20f),
                new Color(1f, .88f, .67f), 5.7f, 2.1f, 54f, 116f);
        }

        private static void AddCeilingLight(Transform parent, Vector3 position, Color color, float range,
            float intensity, float innerAngle = 92f, float outerAngle = 138f)
        {
            var fixture = new GameObject("Overhead light");
            fixture.transform.SetParent(parent, false);
            fixture.transform.SetPositionAndRotation(position, Quaternion.Euler(90f, 0f, 0f));
            var light = fixture.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = outerAngle;
            light.innerSpotAngle = innerAngle;
            light.shadows = LightShadows.None;
            light.range = range;
            light.intensity = intensity;
            light.color = color;
        }

        internal static bool RecoverPlayer(Vector3 position, Quaternion rotation)
        {
            var movement = GameBridge.NativeSingleton("ScheduleOne.PlayerScripts.PlayerMovement");
            if (movement == null && Player.Local is { } player)
                movement = GameBridge.GetNativeComponent(player.Transform.gameObject, "ScheduleOne.PlayerScripts.PlayerMovement");
            if (movement == null) return false;
            var type = movement.GetType();
            // The current game takes a feet position and rotates in a separate call.
            if (type.GetMethod("Teleport", new[] { typeof(Vector3), typeof(bool) }) is { } move)
            {
                move.Invoke(movement, new object[] { position, true });
                type.GetMethod("SetPlayerRotation", new[] { typeof(Quaternion) })?.Invoke(movement, new object[] { rotation });
                return true;
            }
            var teleport = type.GetMethod("Teleport", new[] { typeof(Vector3), typeof(Quaternion), typeof(bool) });
            if (teleport == null) return false;
            teleport.Invoke(movement, new object[] { position, rotation, true });
            return true;
        }
    }
}
