using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Schedule2.Logistics;
using Schedule2.Core.Logistics;
using S1API.Entities;
using S1API.Logging;
using S1API.Property;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Schedule2.Properties
{
    public sealed class BunkerModule : ISchedule2Module
    {
        public int Order => 6;

        public void Initialize() => BunkerProperty.Register();
        public void OnPreLoad()
        {
            BunkerJoin.Begin();
            BunkerProperty.FindPlot(reportFailure: true);
            BunkerProperty.TryPrepare();
        }
        public void OnLoadComplete() => BunkerProperty.LoadComplete();
        public void OnPreSceneChange()
        {
            BunkerJoin.Clear();
            BunkerProperty.Clear();
            BunkerSignSaveData.Reset();
        }
    }

    internal static class BunkerProperty
    {
        internal const string ExpansionId = "schedule2-bunker";
        internal const string Code = "schedule2_sublevel";
        internal const string StateId = "interior";
        private const float WarehousePremium = 1.4f;
        internal const int EmployeeCapacity = BunkerLayout.Employees;
        private const string NavigationSurface = "Unity.AI.Navigation.NavMeshSurface";
        private const float NavigationVoxelSize = .06f;
        private static readonly Log Logger = new Log("Schedule2.Bunker");
        private static readonly object[] Floors = new object[3];
        internal static int FloorCount => Floors.Length;
        private static string FloorId(int index) => $"level-b{FloorCount - index}";
        private static int _registeredBays;
        internal static int? AppliedBays => _gridsReady ? _registeredBays : null;
        private static Assembly? _framework;
        private static IList? _properties;
        private static object? _definition;
        private static object? _interiorState;
        private static object? _garageExtension;
        private static MethodInfo? _applyState;
        private static bool _terrainRuleSupported;
        private static BunkerWorld? _world;
        private static BunkerSite? _site;
        private static PropertyWrapper? _property;
        private static BunkerIdleCrew? _idleCrew;
        private static float _nextRefresh;
        private static bool _initialized;
        private static bool _gridsReady;
        private static bool _preparing;
        private static bool _gameplayReady;
        private static bool _reportedFailure;
        private static bool _navigationPatched;
        internal static bool WaitingForFloors => _site.HasValue && !_gridsReady && !_gameplayReady && !_reportedFailure;

        internal static void Register()
        {
            var api = GameBridge.GetGameType("MapExpansions.MapExpansionsApi");
            if (api == null)
            {
                Logger.Warning("MapExpansions is required for the Sublevel Bunker.");
                return;
            }
            _framework = api.Assembly;
            _applyState = api.GetMethod("TrySetWorldState");
            _terrainRuleSupported = Enum.IsDefined(FrameworkType("ObjectEffect"), "CutHoles");
            var expansion = New("ExpansionDefinition");
            Set(expansion, "Id", ExpansionId);
            Set(expansion, "DisplayName", "Sublevel Bunker");
            Set(expansion, "Version", "1");

            var property = New("PropertyDefinition");
            Set(property, "Id", "sublevel");
            Set(property, "Code", Code);
            Set(property, "Name", "Sublevel Bunker");
            Set(property, "Template", "barn");
            Set(property, "SoldByRealtor", false);
            Set(property, "EmployeeCapacity", (int?)EmployeeCapacity);
            _properties = List(expansion, "Properties");
            _properties.Add(property);
            _definition = property;

            var state = New("WorldStateDefinition");
            _interiorState = state;
            Set(state, "Id", StateId);
            for (int index = 0; index < Floors.Length; index++)
            {
                var floor = New("PropertyExtensionDefinition");
                Set(floor, "Id", FloorId(index));
                Set(floor, "PropertyCode", Code);
                Set(floor, "GridIndex", 0);
                Floors[index] = floor;
                List(state, "PropertyExtensions").Add(floor);
            }
            _garageExtension = New("PropertyExtensionDefinition");
            Set(_garageExtension, "Id", "motor-pool");
            Set(_garageExtension, "PropertyCode", Code);
            Set(_garageExtension, "GridIndex", 0);
            List(state, "PropertyExtensions").Add(_garageExtension);
            List(expansion, "WorldStates").Add(state);
            _initialized = api.GetMethod("Register")?.Invoke(null, new[] { expansion }) is true;
            if (!_initialized) return;
            BunkerJoin.Register(api);

            // Property contents can load before S1API's regular load-complete event.
            var harmony = new HarmonyLib.Harmony("schedule2.bunker");
            GuestPlacementSync.Install(harmony);
            PatchNavigation(harmony);
            BunkerDeliveries.Register(harmony);
            PatchMarketHours(harmony, "DarkMarket", "ShouldBeOpen");
            PatchMarketHours(harmony, "DarkMarketAccessZone", "GetIsOpen");
            if (GameBridge.GetGameType("ScheduleOne.Persistence.Loaders.PropertyLoader") is { } loader)
            {
                var prefix = new HarmonyMethod(typeof(BunkerProperty), nameof(TryPrepare)) { priority = Priority.First };
                foreach (var method in AccessTools.GetDeclaredMethods(loader).Where(method => method.Name == "Load"))
                    harmony.Patch(method, prefix: prefix);
            }

            // The map's water trigger extends below parts of dry land, including the excavation.
            if (GameBridge.GetGameType("ScheduleOne.Map.WaterCollider") is { } water &&
                AccessTools.Method(water, "OnTriggerEnter", new[] { typeof(Collider) }) is { } enteredWater)
                harmony.Patch(enteredWater, prefix: new HarmonyMethod(typeof(BunkerProperty), nameof(AllowWaterRecovery)));

            if (GameBridge.GetGameType("ScheduleOne.EntityFramework.BuildableItem") is { } furniture &&
                AccessTools.Method(furniture, "SetCulled", new[] { typeof(bool) }) is { } setCulled)
                harmony.Patch(setCulled, prefix: new HarmonyMethod(typeof(BunkerProperty), nameof(KeepFurnitureLoaded)));
        }

        private static void PatchMarketHours(HarmonyLib.Harmony harmony, string type, string method)
        {
            try
            {
                if (GameBridge.GetGameType("ScheduleOne.Map." + type) is not { } market ||
                    AccessTools.DeclaredMethod(market, method, Type.EmptyTypes) is not { } check ||
                    check.ReturnType != typeof(bool)) throw new MissingMethodException(type, method);
                harmony.Patch(check, postfix: new HarmonyMethod(typeof(BunkerProperty), nameof(AllowMarketVisit)));
            }
            catch (Exception error) { Logger.Warning($"Market hours hook {type}.{method} unavailable. {error.GetBaseException().Message}"); }
        }

        private static void AllowMarketVisit(ref bool __result)
        {
            if (_gameplayReady && _gridsReady && _world?.VisitingMarket == true) __result = true;
        }

        private static bool KeepFurnitureLoaded(Component __instance, bool __0) =>
            !__0 || !_gridsReady || _site is not { } site || !site.ContainsInterior(__instance.transform.position);

        private static void PatchNavigation(HarmonyLib.Harmony harmony)
        {
            if (_navigationPatched || GameBridge.GetGameType(NavigationSurface) is not { } surface ||
                AccessTools.Method(surface, "BuildNavMesh", Type.EmptyTypes) is not { } bake) return;
            harmony.Patch(bake,
                prefix: new HarmonyMethod(typeof(BunkerProperty), nameof(CollectBunkerGeometry)),
                finalizer: new HarmonyMethod(typeof(BunkerProperty), nameof(RestoreBunkerGeometry)));
            _navigationPatched = true;
        }

        private static void CollectBunkerGeometry(Component __instance, out Transform? __state)
        {
            __state = null;
            if (_world?.Interior is not { } interior || interior == null ||
                !__instance.name.StartsWith($"MapExpansions.{ExpansionId}/{StateId}.StateNav.", StringComparison.Ordinal))
                return;

            // Baking a world-space volume includes the overlying terrain and its navigation masks.
            // Bake the underground shell alone and keep the game's original agent settings and area.
            // Harmony can supply a base Component wrapper on IL2CPP. Resolve the surface
            // on this state object if that wrapper does not expose the bake settings.
            object surface = __instance;
            if (surface.GetType().GetProperty("collectObjects") == null)
                surface = GameBridge.GetNativeComponent(__instance.gameObject, NavigationSurface) ?? surface;
            var type = surface.GetType();
            var collect = AccessTools.Property(type, "collectObjects");
            if (collect is not { CanWrite: true } || !collect.PropertyType.IsEnum ||
                !Enum.IsDefined(collect.PropertyType, "Children"))
            {
                Logger.Warning($"Cannot isolate the bunker navigation geometry on {type.FullName}. Check the B2 and B3 routes.");
                return;
            }
            collect.SetValue(surface, Enum.Parse(collect.PropertyType, "Children"));
            // Keep the real step and capsule limits. At 6 cm the 25 cm treads and
            // the narrow aisles beside the outer stair rails both remain connected.
            if (AccessTools.Property(type, "voxelSize") is { CanWrite: true } voxel &&
                AccessTools.Property(type, "overrideVoxelSize") is { CanWrite: true } manual)
            {
                manual.SetValue(surface, true);
                voxel.SetValue(surface, NavigationVoxelSize);
                Logger.Msg($"Bunker navigation geometry for {__instance.name} uses {NavigationVoxelSize * 100f:F0} cm cells.");
            }
            else Logger.Warning("Bunker navigation is using the default cell size. Check employee access to B2 and B3.");
            __state = interior.parent;
            interior.SetParent(__instance.transform, true);
            Physics.SyncTransforms();
        }

        private static Exception? RestoreBunkerGeometry(Exception? __exception, Transform? __state)
        {
            if (__state != null && _world?.Interior is { } interior && interior != null)
            {
                interior.SetParent(__state, true);
                Physics.SyncTransforms();
            }
            return __exception;
        }

        private static bool AllowWaterRecovery(Collider __0)
        {
            if (!_gridsReady || _property?.IsOwned != true || _site is not { } site || Player.Local is not { } player ||
                __0 == null || !__0.transform.IsChildOf(player.Transform)) return true;

            return _world?.ContainsUnderground(player.Position) != true;
        }

        internal static void SceneLoaded(string sceneName)
        {
            if (sceneName != "Main" || !_initialized || _definition == null) return;
            Clear();
            _properties!.Clear();
            FindPlot(reportFailure: false);
        }

        internal static void FindPlot(bool reportFailure)
        {
            if (!_initialized || _definition == null || _site != null ||
                !SceneManager.GetSceneByName("Main").isLoaded) return;
            try
            {
                var properties = PropertyManager.GetAllProperties();
                var warehouse = properties.FirstOrDefault(IsDocksWarehouse);
                if (warehouse == null)
                {
                    if (reportFailure)
                        Logger.Warning($"Docks Warehouse was unavailable in the property registry. Found: " +
                            string.Join(", ", properties.Select(item => item.PropertyCode)));
                    return;
                }
                if (!BunkerWorld.ModelsReady)
                {
                    if (reportFailure) Logger.Warning("The installed asset bundle is missing bunker models.");
                    return;
                }
                // Register the property while the main scene is loading. MapExpansions resolves terrain
                // after indexing the world, before the native property loader reads saved furniture.
                var site = BunkerSite.PumpStation;
                _world = new BunkerWorld(site);
                _site = site;
                var rules = List(_interiorState!, "Rules");
                rules.Clear();
                List(_garageExtension!, "Docks").Clear();
                List(_garageExtension!, "Bounds").Clear();
                if (_terrainRuleSupported) AddTerrainRule(rules, site, "shaft", "CutHoles", site.ShaftCut);
                AddTerrainRule(rules, site, "pump-station", "ClearDetails",
                    new Bounds(site.Position + site.EntranceFacing * Vector3.back * 1.35f, new Vector3(9, 3, 9)));
                var garage = _world.GarageSite;
                if (garage != null)
                {
                    if (_terrainRuleSupported)
                        AddTerrainRule(rules, site, "motor-pool-shaft", "CutHoles", garage.ShaftCut);
                    AddTerrainRule(rules, site, "motor-pool-apron", "ClearDetails",
                        new Bounds(Vector3.Lerp(garage.Surface, garage.Approach, .36f), new Vector3(19f, 5f, 19f)));
                }
                ConfigureInteriorNavigation(_interiorState!, site, garage);
                Set(_definition, "Price", (float?)(warehouse.Price * WarehousePremium));
                Set(_definition, "SoldByRealtor", true);
                // Keep the property's template geometry beyond the playable map. Its initialized
                // component and native grid supply ownership, purchasing and persistent furniture.
                Set(_definition, "Root", New("LocalPoint", new Vector3(-344f, -37f, -267f), 0f));
                if (!_properties!.Contains(_definition)) _properties.Add(_definition);
                Logger.Msg($"Sublevel Bunker site {site.Position}, yaw {site.Facing.eulerAngles.y:F0}. " +
                    $"Entrance faces {site.EntranceFacing.eulerAngles.y:F0} at {site.Approach}. " +
                    $"Shaft opens {site.TerrainName} over {site.ShaftCut.size}. " +
                    $"{warehouse.PropertyName} costs ${warehouse.Price:N0}, bunker costs ${warehouse.Price * WarehousePremium:N0}.");
            }
            catch (Exception error)
            {
                Clear();
                Logger.Error($"Could not set up the bunker site: {error.GetBaseException().Message}");
            }
        }

        internal static void TryPrepare()
        {
            if (_site is not { } site || _gridsReady || _applyState == null || _reportedFailure || _preparing) return;
            _preparing = true;
            try
            {
                _property ??= PropertyManager.GetAllProperties().FirstOrDefault(item => item.PropertyCode == Code);
                if (_property == null || GameBridge.GetMember(_property, "InnerProperty") is not { } native) return;
                var pipeline = FrameworkType("Lifecycle.BuildPipeline");
                var built = pipeline.GetMethod("Get")?.Invoke(null, new object[] { ExpansionId });
                if (built == null) return;
                if (!ConfigureFloors(native, site)) return;
                // Some installations load the navigation assembly with the main scene.
                if (!_navigationPatched) PatchNavigation(new HarmonyLib.Harmony("schedule2.bunker"));
                var garage = _world?.GarageSite;
                int firstGarageDock = garage == null ? -1 : ConfigureGarageDocks(garage, native);

                // The donor building is far from its actual rooms. Let the native method wake
                // its furniture container and keep distance culling off for this property only.
                var nativeType = native.GetType();
                DispatchNative.SetMember(native, "ContentCullingEnabled", false);
                var setContentCulled = AccessTools.Method(nativeType, "SetContentCulled", new[] { typeof(bool) });
                setContentCulled?.Invoke(native, new object[] { false });

                var args = new object?[] { ExpansionId, StateId, null };
                if (_applyState.Invoke(null, args) is not true)
                {
                    if (firstGarageDock < 0) throw new InvalidOperationException(args[2]?.ToString());
                    Logger.Warning($"Motor pool bays could not register: {args[2]}");
                    List(_garageExtension!, "Docks").Clear();
                    List(_garageExtension!, "Bounds").Clear();
                    firstGarageDock = -1;
                    args[2] = null;
                    if (_applyState.Invoke(null, args) is not true)
                        throw new InvalidOperationException(args[2]?.ToString());
                }

                if (!_terrainRuleSupported)
                    OpenTerrainShafts(site, garage, pipeline, built);
                _registeredBays = firstGarageDock >= 0 ? PrepareGarageDocks(_property, firstGarageDock) : 0;
                BunkerDeliveries.Configure(firstGarageDock, _registeredBays);
                PlaceAnchor(native, "SpawnPoint", site.Approach, site.EntranceFacing);
                PlaceAnchor(native, "InteriorSpawnPoint", site.UpperLanding, site.Facing);
                PlaceAnchor(native, "NPCSpawnPoint", site.UpperLanding, site.Facing);
                PlaceEmployeeIdlePoints(_property, native, site);
                var poi = GameBridge.GetMember(native, "PoI") as Component;
                if (poi != null) poi.gameObject.SetActive(false);
                _gridsReady = true;
                Logger.Msg($"Sublevel Bunker registered with three persistent build floors and {_property.EmployeeCapacity} employee slots.");
            }
            catch (Exception error)
            {
                _reportedFailure = true;
                Logger.Error($"Could not register the bunker floors: {error.GetBaseException().Message}");
            }
            finally { _preparing = false; }
            if (_gridsReady) GuestPlacementSync.Flush();
        }

        private static void OpenTerrainShafts(BunkerSite site, BunkerGarageSite? garage, Type pipeline, object built)
        {
            // MapExpansions 1.6.1 has terrain masks but does not expose them as a world-state rule.
            var index = AccessTools.Property(pipeline, "Index")?.GetValue(null);
            var main = index == null ? null : GameBridge.GetMember(index, "Main");
            var terrains = main == null ? null : GameBridge.GetMember(main, "Terrains") as IEnumerable;
            var terrain = terrains?.OfType<Terrain>().FirstOrDefault(item => item != null && item.name == site.TerrainName);
            if (terrain == null) throw new InvalidOperationException($"Terrain '{site.TerrainName}' is unavailable.");
            var mask = Activator.CreateInstance(FrameworkType("World.TerrainOps+HoleMask"), built)!;
            var cut = mask.GetType().GetMethod("Cut")!;
            int opened = AddCut(site.ShaftCut, "service lift shaft");
            if (garage != null) opened += AddCut(garage.ShaftCut, "motor pool shaft");
            if (opened > 0 && mask.GetType().GetMethod("Apply")!.Invoke(mask, null) is not 1)
                throw new InvalidOperationException("The bunker lift shafts could not be cut into the terrain.");
            Physics.SyncTransforms();
            Logger.Msg($"Bunker lifts opened {opened} terrain cells on {terrain.name}.");

            int AddCut(Bounds bounds, string name)
            {
                var area = Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);
                Func<float, float, float, bool> inside = (x, z, y) => area.Contains(new Vector2(x, z)) &&
                    y >= bounds.min.y && y <= bounds.max.y;
                var parameters = new object?[cut.GetParameters().Length];
                parameters[0] = terrain;
                parameters[1] = area;
                parameters[2] = inside;
                parameters[3] = name;
                parameters[4] = 0f;
                return (int)cut.Invoke(mask, parameters)!;
            }
        }

        private static int ConfigureGarageDocks(BunkerGarageSite garage, object native)
        {
            if (GameBridge.GetMember(native, "LoadingDocks") is not { } array ||
                (GameBridge.GetMember(array, "Length") ?? GameBridge.GetMember(array, "Count")) is not int first ||
                PropertyManager.GetAllProperties().FirstOrDefault(property => property.PropertyCode == "bungalow") is not { } bungalow ||
                bungalow.LoadingDocks.FirstOrDefault() is not { } template ||
                GameBridge.GetMember(template, "S1LoadingDock") is not Component source ||
                GameBridge.GetMember(source, "Parking") is not { } parking ||
                DispatchNative.Members(parking, "ParkingSpots").FirstOrDefault() is not { } spot ||
                GameBridge.GetMember(spot, "AlignmentPoint") is not Transform marker)
            {
                Logger.Warning("The motor pool could not find the native parking template.");
                return -1;
            }
            var docks = List(_garageExtension!, "Docks");
            docks.Clear();
            var bounds = List(_garageExtension!, "Bounds");
            bounds.Clear();
            for (int floor = 1; floor <= GarageLayout.Floors; floor++)
                bounds.Add(new Bounds(garage.Landing(floor) + Vector3.up * 1.85f,
                    new Vector3(2f * BunkerGarageSite.Radius, 3.8f, 2f * BunkerGarageSite.Radius)));

            Quaternion sourceFacing = source.transform.rotation;
            Vector3 markerOffset = Quaternion.Inverse(sourceFacing) * (marker.position - source.transform.position);
            float markerYaw = Mathf.DeltaAngle(sourceFacing.eulerAngles.y, marker.eulerAngles.y);
            for (int index = 0; index < BunkerGarageSite.BayCount; index++)
            {
                var dock = New("PropertyDockDefinition");
                var bayFacing = garage.BayFacing(index);
                // The native marker is at the kerb end of the space. Face parked vans
                // into the aisle so the drivers can pull out under their own power.
                float yaw = bayFacing.eulerAngles.y + 180f - markerYaw;
                Vector3 markerPosition = garage.BayPosition(index) + bayFacing * Vector3.forward * 1.45f;
                Vector3 root = markerPosition + Vector3.up * .035f -
                    Quaternion.Euler(0f, yaw, 0f) * markerOffset;
                Set(dock, "Id", $"garage-bay-{index + 1:00}");
                Set(dock, "Index", first + index);
                Set(dock, "At", New("LocalPoint", root, yaw));
                // The donor shares part of its parking hierarchy with its road entry.
                // Keep the inherited points together. Dispatch routes the street approach separately.
                docks.Add(dock);
            }
            return first;
        }

        private static int PrepareGarageDocks(PropertyWrapper property, int first)
        {
            int bay = 0;
            foreach (var dock in property.LoadingDocks.Skip(first).Take(BunkerGarageSite.BayCount))
            {
                if (GameBridge.GetMember(dock, "S1LoadingDock") is not Component native || native == null) break;
                bay++;
                foreach (var renderer in GameBridge.ComponentsInHierarchy<Renderer>(native.transform))
                    renderer.forceRenderingOff = true;
                foreach (var child in GameBridge.Hierarchy(native.transform))
                    if (GameBridge.GetNativeComponent(child.gameObject, "UnityEngine.Rendering.Universal.DecalProjector")
                        is Behaviour decal && decal != null) decal.enabled = false;
            }
            Logger.Msg($"Sublevel Bunker registered {bay} native motor pool loading bays.");
            return bay;
        }

        private static void AddTerrainRule(IList rules, BunkerSite site, string id, string effect, Bounds area)
        {
            var rule = New("ObjectRule");
            Set(rule, "Id", id);
            Set(rule, "Side", Enum.Parse(FrameworkType("WorldSide"), "Main"));
            Set(rule, "Effect", Enum.Parse(FrameworkType("ObjectEffect"), effect));
            Set(rule, "Name", site.TerrainName!);
            Set(rule, "Area", area);
            rules.Add(rule);
        }

        private static void PlaceEmployeeIdlePoints(PropertyWrapper property, object native, BunkerSite site)
        {
            property.EnsureEmployeeIdlePoints(EmployeeCapacity);
            var points = GameBridge.GetMember(native, "EmployeeIdlePoints");
            if (points == null) return;
            var item = points.GetType().GetProperty("Item", new[] { typeof(int) });
            var anchors = new Transform?[EmployeeCapacity];
            for (int index = 0; index < EmployeeCapacity; index++)
            {
                var point = points is Transform[] managed ? managed[index] :
                    item?.GetValue(points, new object[] { index }) as Transform;
                if (point == null) continue;
                anchors[index] = point;
                var (floor, x, z, yaw) = BunkerLayout.IdlePoint(index);
                point.SetPositionAndRotation(site.At(new Vector3(x, floor * BunkerSite.FloorRise, z)),
                    site.Facing * Quaternion.Euler(0, yaw, 0));
            }
            _idleCrew = new BunkerIdleCrew(site, native, anchors);
        }

        private static void ConfigureInteriorNavigation(object state, BunkerSite site, BunkerGarageSite? garage)
        {
            var side = site.Facing * Vector3.right;
            var end = site.Facing * Vector3.forward;
            // Give the voxel bake space below the B3 slab and around the exterior walls.
            const float belowFloor = 1.6f;
            float top = 3f * BunkerSite.FloorRise + .15f;
            var size = new Vector3(26.4f * Mathf.Abs(side.x) + 23.4f * Mathf.Abs(end.x), top + belowFloor,
                26.4f * Mathf.Abs(side.z) + 23.4f * Mathf.Abs(end.z));
            var bounds = garage?.NavigationBounds(site) ??
                new Bounds(site.At(Vector3.up * ((top - belowFloor) * .5f)), size);
            Set(state, "NavigationBounds", (Bounds?)bounds);
            var probes = List(state, "NavigationProbes");
            probes.Clear();
            // Two points in the central B1 hall provide a clear first path at the service landing.
            probes.Add(site.At(new Vector3(0f, 2f * BunkerSite.FloorRise + .04f, -6.35f)));
            probes.Add(site.At(new Vector3(0f, 2f * BunkerSite.FloorRise + .04f, -4.15f)));
            // Probe the shared turnaround as well as the hall and bottom floor, where
            // clearance for wider NPCs can differ from the player's stair route.
            probes.Add(site.At(new Vector3(0f, BunkerSite.FloorRise + .04f, 10.32f)));
            probes.Add(site.At(new Vector3(0f, BunkerSite.FloorRise + .04f, -4.15f)));
            probes.Add(site.At(new Vector3(0f, .04f, -4.15f)));
        }

        internal static void LoadComplete()
        {
            _gameplayReady = true;
            TryPrepare();
            GuestPlacementSync.Flush(final: true);
            if (!_gridsReady || _site is not { } site) return;
            _world?.ClearEntranceFoliage();
            BunkerSite? previous = null;
            if (_property?.IsOwned == true && Player.Local is { } player && player.Position.y < -3.5f &&
                _world?.ContainsUnderground(player.Position) != true &&
                PropertyManager.GetAllProperties().FirstOrDefault(IsDocksWarehouse) is { } warehouse &&
                BunkerSite.TryFindLegacy(warehouse, out var oldSite))
                previous = oldSite;
            _world?.RestoreLanding(site, previous);
        }

        private static bool IsDocksWarehouse(PropertyWrapper item) =>
            string.Equals(item.PropertyCode, "dockswarehouse", StringComparison.OrdinalIgnoreCase);

        internal static bool VisitEntrance()
        {
            if (!_gridsReady || _site is not { } site || Player.Local == null) return false;
            BunkerWorld.RecoverPlayer(site.Approach + Vector3.up * .12f, site.EntranceFacing);
            return true;
        }

        private static bool ConfigureFloors(object property, BunkerSite site)
        {
            var grids = GameBridge.GetMember(property, "Grids");
            if (grids == null || GameBridge.GetMember(grids, "Count") is not int count || count == 0) return false;
            var donor = grids.GetType().GetProperty("Item", new[] { typeof(int) })?.GetValue(grids, new object[] { 0 }) as Component;
            if (donor == null || GameBridge.GetMember(donor, "_coordinateToTile") == null) return false;

            var siteInverse = Quaternion.Inverse(site.Facing);
            for (int index = 0; index < Floors.Length; index++)
            {
                var floor = Floors[index];
                Vector3 center = site.At(Vector3.up * (index * BunkerSite.FloorRise));
                Set(floor, "GridOrigin", (Vector3?)center);
                var bounds = List(floor, "Bounds");
                bounds.Clear();
                var right = site.Facing * Vector3.right;
                var front = site.Facing * Vector3.forward;
                float width = 26f * Mathf.Abs(right.x) + 23f * Mathf.Abs(front.x);
                float length = 26f * Mathf.Abs(right.z) + 23f * Mathf.Abs(front.z);
                bounds.Add(new Bounds(center + Vector3.up * 2f, new Vector3(width, 4f, length)));

                if (_world?.Freight is { } freight)
                    bounds.Add(new Bounds(center + site.Facing * new Vector3(freight.X, 2f, BunkerLayout.FreightZ),
                        new Vector3(3.32f, BunkerSite.FloorRise, 3.42f)));
                ConfigureWalls(floor, center);
                var tiles = List(floor, "Tiles");
                tiles.Clear();
                // Evaluate the footprint in bunker space regardless of the template facing.
                Type coordinate = FrameworkType("GridCoordinate");
                for (int x = -35; x <= 35; x++)
                for (int z = -35; z <= 35; z++)
                {
                    Vector3 offset = siteInverse * donor.transform.TransformVector(new Vector3(x * .5f, 0f, z * .5f));
                    if (BunkerLayout.CanBuild(index, offset.x, offset.z)) tiles.Add(Activator.CreateInstance(coordinate, x, z));
                }
            }
            return true;
        }

        // MapExpansions keys each grid by extension ID and each wall by extension/panel.
        // Share these IDs with the guest guard before the property itself exists.
        internal static void PlacementParents(Action<Guid> grid, Action<Guid> surface)
        {
            var stable = (Func<string, string, string, Guid>)FrameworkType("World.Places")
                .GetMethod("StableGuid", new[] { typeof(string), typeof(string), typeof(string) })!
                .CreateDelegate(typeof(Func<string, string, string, Guid>));
            for (int i = 0; i < FloorCount; i++)
            {
                string id = FloorId(i);
                grid(stable(ExpansionId, "grid", id));
                WallPanels((panel, _, _, _, _, _) => surface(stable(ExpansionId, "surface", id + "/" + panel)));
            }
        }

        private static void ConfigureWalls(object floor, Vector3 center)
        {
            // Pump 03 has world-aligned walls. Keep the raycast faces just proud of
            // the concrete and lining. Keep every original panel origin and ID.
            var surfaces = List(floor, "Surfaces");
            surfaces.Clear();
            var faceType = FrameworkType("PropertySurfaceFace");
            WallPanels((id, x, z, width, depth, face) =>
            {
                var surface = New("PropertySurfaceDefinition");
                Set(surface, "Id", id);
                Set(surface, "Bounds", new Bounds(center + new Vector3(x, 1.84f, z),
                    new Vector3(width, 3.32f, depth)));
                var faces = List(surface, "ValidFaces");
                faces.Clear();
                faces.Add(Enum.Parse(faceType, face));
                surfaces.Add(surface);
            });
        }

        private static void WallPanels(Action<string, float, float, float, float, string> panel)
        {
            foreach (int side in new[] { -1, 1 })
            {
                string wing = side < 0 ? "west-" : "east-";
                string inward = side < 0 ? "Right" : "Left";
                panel(wing + "front", side * 7.50f, -11.33f, 10.46f, .08f, "Front");
                panel(wing + "corner", side * 12.84f, -9.68f, .08f, 3.06f, inward);
                panel(wing + "workroom", side * 12.84f, -1.79f, .08f, 8.49f, inward);
                panel(wing + "rear", side * 12.84f, 4.36f, .08f, 2.90f, inward);
                panel(wing + "far", side * 12.84f, 9.08f, .08f, 2.15f, inward);
                panel(wing + "divider", side * 9.43f, 2.80f, 6.50f, .08f, "Front");
                panel(wing + "south-vent", side * 12.84f, -7.09f, .08f, 2.10f, inward);
                panel(wing + "north-vent", side * 12.84f, 6.91f, .08f, 2.18f, inward);
                panel(wing + "return", side * 12.84f, 10.69f, .08f, 1.06f, inward);
                panel(wing + "back", side * 9.43f, 11.33f, 6.50f, .08f, "Back");
                panel(wing + "inner-front", side * 2.20f, -9.45f, .08f, 3.50f, side < 0 ? "Left" : "Right");
                panel(wing + "inner-room", side * 2.20f, -2.42f, .08f, 4.62f, side < 0 ? "Left" : "Right");
            }
        }

        private static void PlaceAnchor(object property, string member, Vector3 position, Quaternion facing)
        {
            if (GameBridge.GetMember(property, member) is Transform location)
                location.SetPositionAndRotation(position, facing);
        }

        internal static void Tick()
        {
            if (_world == null) return;
            // Save loading needs the grids and docks, but player and vehicle interaction
            // must wait until the game has finished spawning the local player.
            if (_gameplayReady) _world.TickLift();
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + .25f;
            TryPrepare();
            if (_gameplayReady)
            {
                _world.Refresh(_gridsReady ? _property : null);
                if (_gridsReady) BunkerDeliveries.Tick();
                if (_gridsReady && _property?.IsOwned == true && GameBridge.IsHost && Time.timeScale > 0)
                    _idleCrew?.Tick();
            }
        }

        internal static string? RouteCrew(DispatchNative.Courier npc, bool intoBunker) => _world?.RouteCrew(npc, intoBunker);

        internal static FreightLift? Freight => _gridsReady && _property?.IsOwned == true ? _world?.Freight : null;
        internal static BunkerGarage? Garage => _gridsReady && _property?.IsOwned == true ? _world?.Garage : null;
        internal static BunkerSite? ReadySite => _gridsReady && _property?.IsOwned == true ? _site : null;

        internal static bool IsBunker(PropertyWrapper property) => property.PropertyCode == Code;

        internal static void Clear()
        {
            GuestPlacementSync.Clear();
            BunkerDeliveries.Configure(-1, 0);
            _gameplayReady = false;
            _idleCrew = null;
            _world?.Clear();
            _world = null;
            _site = null;
            _property = null;
            _gridsReady = false;
            _reportedFailure = false;
            _nextRefresh = 0;
            if (_definition != null) Set(_definition, "SoldByRealtor", false);
        }

        private static Type FrameworkType(string name) => _framework!.GetType("MapExpansions." + name, true)!;
        private static object New(string name, params object[] args) => Activator.CreateInstance(FrameworkType(name), args)!;
        private static void Set(object target, string member, object? value) =>
            target.GetType().GetProperty(member)!.SetValue(target, value);
        private static IList List(object target, string member) =>
            (IList)target.GetType().GetProperty(member)!.GetValue(target)!;
    }
}
