using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Entities;
using S1API.Map;
using Schedule2.Logistics;
using UnityEngine;
using UnityEngine.AI;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    // Every peer needs a GUID-resolvable location before a contract snapshot can
    // refer to it. These are local scene anchors, not additional network prefabs.
    internal sealed class TownSites : IDisposable
    {
        private readonly Transform _root;
        private readonly object?[] _homes = new object?[People.Length];
        private readonly object?[] _sites = new object?[People.Length];
        private readonly NPC?[] _npcs = new NPC?[People.Length];
        private readonly Action?[] _introductions = new Action?[People.Length];
        private readonly bool[] _warned = new bool[People.Length];
        private Component? _surface;
        private static readonly MethodInfo AddComponent = typeof(GameObject).GetMethods()
            .Single(m => m.Name == nameof(GameObject.AddComponent) && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);

        internal TownSites(Transform root) => _root = root;

        private static Type TypeOf(string name) => GameBridge.GetGameType(name) ?? throw new TypeLoadException(name);

        private static object Add(GameObject obj, string name) =>
            AddComponent.MakeGenericMethod(TypeOf(name)).Invoke(obj, null) ?? throw new InvalidOperationException(name);

        private static void Set(object component, string name, object value)
        {
            if (!DispatchNative.SetMember(component, name, value)) throw new MissingMemberException(component.GetType().Name, name);
        }

        private static void Choice(object component, string name, string option)
        {
            var property = AccessTools.Property(component.GetType(), name) ?? throw new MissingMemberException(name);
            Set(component, name, Enum.Parse(property.PropertyType, option));
        }

        internal void Bake()
        {
            const string surface = "Unity.AI.Navigation.NavMeshSurface";
            var type = TypeOf(surface);
            var bake = AccessTools.Method(type, "BuildNavMesh", Type.EmptyTypes) ?? throw new MissingMethodException("BuildNavMesh");
            var agent = AccessTools.Method(TypeOf("ScheduleOne.DevUtilities.NavMeshUtility"), "GetNavMeshAgentID", new[] { typeof(string) });
            int id = (int)(agent?.Invoke(null, new object[] { "Humanoid" }) ?? 0);
            var nav = Add(_root.gameObject, surface);
            _surface = (Component)nav;
            Choice(nav, "collectObjects", "Children");
            Choice(nav, "useGeometry", "PhysicsColliders");
            Set(nav, "agentTypeID", id);
            Physics.SyncTransforms();
            bake.Invoke(nav, null);
            if (!NavMesh.SamplePosition(Town.At((LandingX, LandingZ)), out _, 1f, NavMesh.AllAreas))
                throw new InvalidOperationException("No walkable surface at Netter’s Quay");
        }

        private static Transform Anchor(Transform parent, string name, Vector3 position, float yaw)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            return obj.transform;
        }

        internal void Create()
        {
            foreach (var p in People)
            {
                float direction = p.Address.Yaw;
                var house = Anchor(_root, p.HomeName, Town.At(p.Address.At(0, .1f)), direction);
                house.gameObject.SetActive(false);
                var home = House(house, p, direction);
                _homes[p.Index] = home;
                house.gameObject.SetActive(true);
                // Awakening normally registers the wrapper. Handle a scene loaded
                // before the corresponding S1API patch was attached as well.
                if (Building.GetByName(p.HomeName) == null) Registry(typeof(Building), home, "Register");
                if (p.Dealer) continue;

                var node = Anchor(_root, p.MeetingName, Town.At(p.Meeting), direction);
                node.gameObject.SetActive(false);
                var site = Meeting(node, p, direction);
                _sites[p.Index] = site;
                node.gameObject.SetActive(true);
                if (DeliveryLocation.GetByGuid(p.LocationId) == null) Registry(typeof(DeliveryLocation), site, "Register");
            }
        }

        private static object Meeting(Transform node, Resident p, float direction)
        {
            var location = Add(node.gameObject, "ScheduleOne.Economy.DeliveryLocation");
            Set(location, "StaticGUID", p.LocationId);
            Set(location, "LocationName", p.MeetingName);
            Set(location, "LocationDescription", "Bellhaven • Outside " + p.MeetingName);
            Set(location, "CustomerStandPoint", node);
            Set(location, "TeleportPoint", Anchor(node, "Arrival", Town.At(p.Approach), direction));
            return location;
        }

        private static object House(Transform node, Resident p, float direction)
        {
            var building = Add(node.gameObject, "ScheduleOne.Map.NPCEnterableBuilding");
            Set(building, "BuildingName", p.HomeName);
            Set(building, "BakedGUID", p.HouseId);
            var doorNode = Anchor(node, "Front door", node.position + Vector3.up * 1.25f + node.forward * .14f, direction);
            doorNode.gameObject.AddComponent<BoxCollider>().size = new Vector3(1.5f, 2.5f, .24f);
            var interact = Add(doorNode.gameObject, "ScheduleOne.Interaction.InteractableObject");
            var door = Add(doorNode.gameObject, "ScheduleOne.Doors.StaticDoor");
            Set(door, "IntObj", interact);
            Set(door, "Building", building);
            Set(door, "AccessPoint", Anchor(node, "Threshold", Town.At(p.Threshold), direction));
            var doors = Array.CreateInstance(door.GetType(), 1);
            doors.SetValue(door, 0);
            var type = building.GetType();
            var arrayType = AccessTools.Property(type, "Doors")?.PropertyType ?? AccessTools.Field(type, "Doors").FieldType;
            Set(building, "Doors", GameBridge.UnityArray(arrayType, doors));
            return building;
        }

        private static void Registry(Type wrapper, object site, string action) =>
            AccessTools.Method(wrapper, action, new[] { typeof(object) })
                ?.Invoke(null, new[] { site });

        internal void Bind(NPC npc, Resident p)
        {
            int i = p.Index;
            if ((p.Dealer ? _homes[i] : _sites[i]) is not { } site || npc.gameObject == null || ReferenceEquals(_npcs[i], npc)) return;
            try
            {
                if (p.Dealer)
                {
                    if (Building.GetByName(p.District.House) is not { } home) return;
                    npc.Dealer.Home = home;
                }
                else
                {
                    const string component = "ScheduleOne.Economy.OverrideCustomerDealLocation";
                    var custom = GameBridge.GetNativeComponent(npc.gameObject, component) ?? Add(npc.gameObject, component);
                    Set(custom, "Location", site);
                    Unlisten(i);
                    _introductions[i] = () => Recommend(p, npc);
                    npc.Customer.OnDealCompleted += _introductions[i]!;
                }
                _npcs[i] = npc;
            }
            catch (Exception ex)
            {
                if (!_warned[i]) Town.Warn("Link " + p.Id, ex);
                _warned[i] = true;
            }
        }

        private void Unlisten(int i)
        {
            if (_npcs[i] is { } old && old.gameObject != null && _introductions[i] is { } callback)
                old.Customer.OnDealCompleted -= callback;
            _introductions[i] = null;
        }

        private void Recommend(Resident person, NPC buyer)
        {
            if (!GameBridge.IsHost) return;
            try
            {
                var dealer = _npcs[person.WardIndex * PeoplePerWard + CustomersPerWard]?.Dealer;
                if (dealer != null && !dealer.IsRecruited() && !dealer.HasBeenRecommended()) buyer.Customer.RecommendDealer(dealer);
            }
            catch (Exception ex) { Town.Warn("Dealer introduction", ex); }
        }

        internal readonly int[] Known = new int[Wards.Length];
        internal readonly bool[] Open = new bool[Wards.Length];

        // Derive zone progress from the normal save. A late join can rebuild it
        // from synced relationships without a second save format or RPC.
        internal void Refresh()
        {
            var map = GameBridge.NativeSingleton("ScheduleOne.Map.Map");
            if (map == null) return;
            var region = AccessTools.Method(map.GetType(), "GetRegionData");
            if (region == null) return;
            var regionType = region.GetParameters()[0].ParameterType;
            for (int i = 0; i < Wards.Length; i++)
            {
                int first = i * PeoplePerWard;
                int known = 0;
                for (int j = first; j < first + PeoplePerWard; j++)
                {
                    var p = People[j];
                    if ((_npcs[j] == null || _npcs[j]!.gameObject == null) && NPC.Get(p.Id) is { } npc) Bind(npc, p);
                    if (!p.Dealer && _npcs[j]?.Relationship.IsUnlocked == true) known++;
                }
                Known[i] = known;
                if (!Open[i])
                {
                    var data = region.Invoke(map, new[] { Enum.Parse(regionType, Regions[i]) });
                    Open[i] = data != null && GameBridge.GetMember(data, "IsUnlocked") is true;
                }
                // As in MapRegionData.SetUnlocked, seed just the first contact.
                // The rest require native introductions, samples and reputation.
                if (known == 0 && GameBridge.IsHost && CanIntroduce(i, Open[i], i == 0 ? 0 : Known[i-1]) &&
                    _npcs[first] is { } starter && starter.gameObject != null)
                {
                    Introduce(starter);
                    if (starter.Relationship.IsUnlocked) Known[i]++;
                }
            }
        }

        // Native spawn sends unlocked relationships to late joiners. The first
        // introduction can also happen after the other players are observing
        // this NPC. Use the same observer update as S1API's relationship defaults.
        private static void Introduce(NPC starter)
        {
            var native = GameBridge.GetMember(starter, "S1NPC");
            var sync = typeof(NPC).Assembly.GetType("S1API.Internal.Entities.NPCRelationshipReplication");
            var snapshot = sync?.GetNestedType("State", BindingFlags.NonPublic)
                ?.GetMethod("Of", BindingFlags.NonPublic | BindingFlags.Static);
            var send = sync?.GetMethod("SendChangesToObservers", BindingFlags.NonPublic | BindingFlags.Static);
            var before = snapshot?.Invoke(null, new[] { native });
            starter.Relationship.Unlock(notify: true);
            if (native != null && before != null) send?.Invoke(null, new[] { native, before });
        }

        public void Dispose()
        {
            var deregister = (GameBridge.GetGameType("GUIDManager") ?? GameBridge.GetGameType("Il2Cpp.GUIDManager")) is { } registry
                ? AccessTools.Method(registry, "DeregisterObject") : null;
            void Remove(Type wrapper, object? value)
            {
                if (value is Component site && site != null)
                {
                    Registry(wrapper, site, "Unregister");
                    deregister?.Invoke(null, new object[] { site });
                }
            }
            foreach (var p in People)
            {
                try
                {
                    Unlisten(p.Index);
                    Remove(typeof(DeliveryLocation), _sites[p.Index]);
                    Remove(typeof(Building), _homes[p.Index]);
                }
                catch (Exception ex) { Town.Warn("Unload " + p.Id, ex); }
            }
            if (_surface != null) AccessTools.Method(_surface.GetType(), "RemoveData")?.Invoke(_surface, null);
        }
    }
}
