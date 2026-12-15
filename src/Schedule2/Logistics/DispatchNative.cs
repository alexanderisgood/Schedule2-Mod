using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Deliveries;
using S1API.Entities;
using S1API.Items;
using S1API.Map;
using S1API.Products;
using S1API.Property;
using S1API.Vehicles;
using Schedule2.Core.Logistics;
using Schedule2.Core.Performance;
using Schedule2.Properties;
using UnityEngine;
using UnityEngine.AI;

namespace Schedule2.Logistics
{
    internal static class DispatchNative
    {
        private const string EmployeeManager = "ScheduleOne.Employees.EmployeeManager";
        private static readonly MethodInfo? FindActive = typeof(UnityEngine.Object).GetMethods()
            .FirstOrDefault(method => method.Name == "FindObjectOfType" && method.IsGenericMethodDefinition &&
                method.GetParameters().Length == 0);
        private static Component? _employees;

        // Cache only reflection metadata. IL2CPP can expose different wrappers for the
        // same native object, and every read or write must use the current instance.
        private static readonly ConcurrentDictionary<(Type Owner, string Name, int Arity), MethodInfo?> Methods = new();
        private static readonly ConcurrentDictionary<(Type Source, Type Target), MethodInfo?> Casts = new();
        private static readonly ConcurrentDictionary<(Type Owner, string Name), MemberInfo?> Setters = new();
        private static readonly ConcurrentDictionary<Type, PropertyInfo?> Indexers = new();
        private static MethodInfo? _sampleRoad, _closestLinks, _projectLink;

        internal static IEnumerable<object> Employees() =>
            Members(Manager(EmployeeManager, ref _employees), "AllEmployees");

        internal static IEnumerable<Component> Vehicles() =>
            VehicleRegistry.GetAll().Where(vehicle => vehicle.IsPlayerOwned)
                .Select(vehicle => GameBridge.GetMember(vehicle, "S1LandVehicle"))
                .OfType<Component>().Where(vehicle => vehicle != null && GameBridge.GetMember(vehicle, "Storage") != null);

        internal static Component? AssignedVehicle(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (Guid.TryParse(id, out _) && VehicleRegistry.GetByGUID(id) is { IsPlayerOwned: true } vehicle &&
                GameBridge.GetMember(vehicle, "S1LandVehicle") is Component car && car != null &&
                ReadString(car, "GUID") == id && GameBridge.GetMember(car, "Storage") != null) return car;
            // Keep the roster fallback for older saves or custom vehicle registrations.
            return Vehicles().FirstOrDefault(candidate => ReadString(candidate, "GUID") == id);
        }

        internal static Component? Manager(string name, ref Component? cached)
        {
            if (cached != null) return cached;
            var type = GameBridge.GetGameType(name);
            if (type == null) return null;
            var manager = GameBridge.NativeSingleton(name) as Component;
            if (manager == null && FindActive != null)
                manager = FindActive.MakeGenericMethod(type).Invoke(null, null) as Component;
            cached = manager;
            return manager;
        }

        internal static IEnumerable<Stop> LoadingStops(Predicate<string>? include = null, bool bunkerOnly = false,
            string? site = null)
        {
            foreach (var property in PropertyManager.GetOwnedProperties())
            {
                if (bunkerOnly && !BunkerProperty.IsBunker(property)) continue;
                if (site != null && !string.Equals(property.PropertyCode, site, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var dock in property.LoadingDocks)
                {
                    if (dock.IsDestroyed) continue;
                    string id = dock.GUID;
                    if (string.IsNullOrEmpty(id) || include != null && !include(id) ||
                        GameBridge.GetMember(dock, "S1LoadingDock") is not Component native || native == null ||
                        GameBridge.GetMember(native, "Parking") is not Component parking || parking == null ||
                        Members(parking, "ParkingSpots").FirstOrDefault() is not { } nativeSpot ||
                        GameBridge.GetMember(nativeSpot, "AlignmentPoint") is not Transform marker || marker == null ||
                        GameBridge.GetMember(nativeSpot, "Alignment") is not Enum alignment) continue;
                    string lotId = ReadString(parking, "GUID");
                    // The far end of a surveyed garage can be over 80 m from Pump 03.
                    // Only the numbered motor pool docks are usable inside the bunker.
                    if (string.IsNullOrEmpty(lotId)) continue;
                    if (BunkerProperty.IsBunker(property)
                        ? DispatchBoard.Number(native.gameObject.name) == 0
                        : (marker.position - property.ExteriorSpawnPosition).sqrMagnitude > 80f * 80f) continue;
                    // Map expansions can register parking directly with the game, bypassing S1API's static list.
                    yield return new Stop(dock, property, native, parking, lotId,
                        (ParkingAlignment)Convert.ToInt32(alignment), nativeSpot, marker);
                }
            }
        }

        internal static IEnumerable<Stock> PropertyStock(PropertyWrapper property) => PropertyStock(property, null);

        internal static IEnumerable<Stock> PropertyStock(PropertyWrapper property, string? requiredId)
        {
            var native = GameBridge.GetMember(property, "InnerProperty");
            foreach (var buildable in Members(native, "BuildableItems").OfType<Component>())
            {
                if (buildable == null || !property.IsPointInside(buildable.transform.position)) continue;
                var inventory = GameBridge.GetMember(buildable, "StorageEntity");
                if (inventory == null) continue;
                foreach (var stock in Stocks(inventory, requiredId: requiredId)) yield return stock;
            }
        }

        internal static IEnumerable<NPC> Dealers() =>
            GameBridge.RecruitedDealers().OrderBy(npc => npc.FullName);

        // The native trade screen shows NPCInventory. Dealer.ItemSlots hold reserve stock
        // that can refill those visible slots when the player finishes trading.
        internal static object? DealerInventory(NPC npc) =>
            GameBridge.GetNativeComponent(npc.Transform.gameObject, "ScheduleOne.NPCs.NPCInventory");

        internal static void SendText(object employee, string text)
        {
            if (GameBridge.GetMember(employee, "MSGConversation") is not { } conversation ||
                GameBridge.GetGameType("ScheduleOne.Messaging.Message") is not { } messageType) return;
            if (messageType.GetNestedType("ESenderType", BindingFlags.Public | BindingFlags.NonPublic) is not { } senderType) return;
            var message = Activator.CreateInstance(messageType, text, Enum.ToObject(senderType, 1), true,
                UnityEngine.Random.Range(int.MinValue, int.MaxValue));
            Method(conversation, "SendMessage", 3)?.Invoke(conversation, new[] { message, (object)true, true });
        }

        internal static IEnumerable<Stock> Stocks(object inventory, bool readProductVariant = true,
            bool includeReserved = false, string? requiredId = null)
        {
            var productType = readProductVariant ? GameBridge.GetGameType("ScheduleOne.Product.ProductItemInstance") : null;
            foreach (var slot in Members(inventory, "ItemSlots"))
            {
                if ((!includeReserved && GameBridge.GetMember(slot, "IsRemovalLocked") is true) ||
                    GameBridge.GetMember(slot, "ItemInstance") is not { } item ||
                    GameBridge.GetMember(slot, "Quantity") is not int quantity || quantity < 1) continue;
                // IL2CPP slots expose ItemInstance even when the native object has product quality and packaging.
                if (productType != null) item = Cast(item, productType) ?? item;
                var definition = GameBridge.GetMember(item, "Definition");
                if (definition == null) continue;
                string id = NativeMetadata.ReadItemId(item) ?? "";
                if (id.Length == 0 || requiredId != null && id != requiredId) continue;
                string name = GameBridge.GetMember(item, "Name")?.ToString() ?? ReadString(definition, "Name", id);
                string variant = ReadString(item, "Quality");
                string variantName = variant;
                var packaging = GameBridge.GetMember(item, "AppliedPackaging");
                string? package = packaging is UnityEngine.Object native && native != null ? ReadString(packaging, "ID") : null;
                if (!string.IsNullOrEmpty(package))
                {
                    variant += $"|{package}";
                    string packageName = ReadString(packaging!, "Name", package!);
                    variantName = variantName.Length == 0 ? packageName : $"{variantName} · {packageName}";
                }
                yield return new Stock(id, name, variant, variantName, quantity, slot, item);
            }
        }

        internal static int ItemCount(object inventory) =>
            Members(inventory, "ItemSlots").Sum(slot => GameBridge.GetMember(slot, "Quantity") is int count ? count : 0);

        internal static int? FreeSpace(object trunk, Stock sample)
        {
            long space = 0;
            bool found = false;
            foreach (var slot in Members(trunk, "ItemSlots"))
            {
                found = true;
                if (GameBridge.GetMember(slot, "IsAddLocked") is true) continue;
                if (Method(slot, "GetCapacityForItem", 2)?.Invoke(slot, new[] { sample.Item, (object)true })
                    is not int free) return null;
                space += Math.Max(free, 0);
            }
            return found ? (int)Math.Min(int.MaxValue, space) : null;
        }

        internal static int? Move(Stock source, object target, int requested)
        {
            if (GameBridge.GetMember(source.Slot, "IsRemovalLocked") is true) return 0;
            int quantity = Math.Min(requested, SlotCount(source.Slot));
            var makeCopy = Method(source.Item, "GetCopy", 1);
            var change = QuantityMethod(source.Slot);
            if (quantity < 1 || makeCopy == null || change == null) return 0;

            // Fill a compatible visible stack before using an empty trade slot.
            foreach (var slot in Members(target, "ItemSlots").OrderBy(slot => SlotCount(slot) == 0))
            {
                // If the trunk refuses a debit we must be able to take back the copy.
                if (GameBridge.GetMember(slot, "IsAddLocked") is true ||
                    GameBridge.GetMember(slot, "IsRemovalLocked") is true ||
                    Method(slot, "GetCapacityForItem", 2)?.Invoke(slot, new object[] { source.Item, true }) is not int space ||
                    space < 1 || Method(slot, "AddItem", 2) is not { } add || QuantityMethod(slot) is not { } rollback)
                    continue;
                int count = Math.Min(quantity, space);
                if (makeCopy.Invoke(source.Item, new object[] { count }) is not { } copy) continue;
                int? moved = CargoTransfer.Move(count, () => SlotCount(source.Slot), () => SlotCount(slot),
                    () => add.Invoke(slot, new[] { copy, (object)true }),
                    amount => ChangeQuantity(change, source.Slot, -amount),
                    excess => ChangeQuantity(rollback, slot, -excess));
                if (moved != 0) return moved;
            }
            return 0;
        }

        private static int SlotCount(object slot) => GameBridge.GetMember(slot, "Quantity") is int value ? value : 0;

        private static MethodInfo? QuantityMethod(object slot) => Method(slot, "ChangeQuantity", 1) ??
            Method(slot, "ChangeQuantity", 2);

        private static void ChangeQuantity(MethodInfo method, object slot, int amount) => method.Invoke(slot,
            method.GetParameters().Length == 1 ? new object[] { amount } : new object[] { amount, false });

        internal static bool IsProduct(Stock stock) => ItemManager.GetDefinition(stock.Id) is ProductDefinition;

        internal static IEnumerable<object> Members(object? root, string name)
        {
            if (root == null || GameBridge.GetMember(root, name) is not { } list) yield break;
            foreach (var entry in Items(list)) yield return entry;
        }

        internal static IEnumerable<object> Items(object list)
        {
            if (list is System.Collections.IEnumerable enumerable)
            {
                foreach (object entry in enumerable)
                    if (entry != null) yield return entry;
                yield break;
            }
            if ((GameBridge.GetMember(list, "Count") ?? GameBridge.GetMember(list, "Length")) is not int count) yield break;
            if (count <= 0) yield break;
            var item = Indexers.GetOrAdd(list.GetType(), static type => type.GetProperty("Item", new[] { typeof(int) }));
            if (item == null) yield break;
            var arguments = new object[1];
            for (int index = 0; index < count; index++)
            {
                arguments[0] = index;
                if (item.GetValue(list, arguments) is { } entry) yield return entry;
            }
        }

        internal static string ReadString(object native, string member, string fallback = "") =>
            GameBridge.GetMember(native, member)?.ToString() ?? fallback;

        internal static bool SetMember(object? target, string name, object value)
        {
            if (target == null) return false;
            var member = Setters.GetOrAdd((target.GetType(), name), static key =>
                AccessTools.Property(key.Owner, key.Name) is { CanWrite: true } writable
                    ? (MemberInfo)writable : AccessTools.Field(key.Owner, key.Name));
            if (member is PropertyInfo property)
            {
                property.SetValue(target, value);
                return true;
            }
            if (member is not FieldInfo field) return false;
            field.SetValue(target, value);
            return true;
        }

        internal static object? Cast(object? value, Type? type)
        {
            if (value == null || type == null) return null;
            if (type.IsInstanceOfType(value)) return value;
            var tryCast = Casts.GetOrAdd((value.GetType(), type), static key =>
                key.Source.GetMethods().FirstOrDefault(method => method.Name == "TryCast" &&
                    method.IsGenericMethodDefinition && method.GetParameters().Length == 0)?.MakeGenericMethod(key.Target));
            return tryCast?.Invoke(value, null);
        }

        internal static MethodInfo? Method(object? native, string name, int parameters) =>
            native == null ? null : Methods.GetOrAdd((native.GetType(), name, parameters), static key =>
                AccessTools.GetDeclaredMethods(key.Owner).FirstOrDefault(method =>
                    method.Name == key.Name && method.GetParameters().Length == key.Arity) ??
                key.Owner.GetMethods(BindingFlags.Public | BindingFlags.Instance).FirstOrDefault(method =>
                    method.Name == key.Name && method.GetParameters().Length == key.Arity));

        internal static Vector3 RoadPoint(Vector3 position)
        {
            if (_sampleRoad == null && GameBridge.GetGameType("ScheduleOne.Vehicles.AI.NavigationUtility") is { } utility)
                _sampleRoad = AccessTools.Method(utility, "SampleVehicleGraph", new[] { typeof(Vector3) });
            return _sampleRoad?.Invoke(null, new object[] { position }) is Vector3 road ? road : position;
        }

        internal static IEnumerable<Vector3> NearbyRoads(Vector3 position)
        {
            var linkType = GameBridge.GetGameType("Pathfinding.NodeLink");
            if (linkType == null) yield break;
            _closestLinks ??= AccessTools.Method(linkType, "GetClosestLinks", new[] { typeof(Vector3), typeof(int) });
            _projectLink ??= AccessTools.Method(linkType, "GetClosestPoint", new[] { typeof(Vector3) });
            if (_closestLinks?.Invoke(null, new object[] { position, 8 }) is not { } links || _projectLink == null) yield break;
            var arguments = new object[] { position };
            foreach (var link in Items(links))
            {
                if (_projectLink.Invoke(link, arguments) is Vector3 road) yield return road;
            }
        }

        // Generated employees have no S1API.NPC wrapper. Use the same native movement
        // component the wrapper calls, so their routes also work after loading a save.
        internal sealed class Courier
        {
            private readonly Component _employee;
            private readonly Behaviour _movement;
            private readonly Func<Vector3, float, bool> _canGetTo;
            private readonly Action<Vector3> _setDestination;
            private readonly Action _stop;
            private readonly Action<Vector3, float> _facePoint;
            private readonly Action<Vector3> _warp;

            internal Courier(Component employee)
            {
                _employee = employee;
                _movement = GameBridge.GetMember(employee, "Movement") as Behaviour
                    ?? throw new InvalidOperationException("Delivery Driver has no movement component.");
                _canGetTo = MovementMethod<Func<Vector3, float, bool>>("CanGetTo", typeof(Vector3), typeof(float));
                _setDestination = MovementMethod<Action<Vector3>>("SetDestination", typeof(Vector3));
                _stop = MovementMethod<Action>("Stop");
                _facePoint = MovementMethod<Action<Vector3, float>>("FacePoint", typeof(Vector3), typeof(float));
                _warp = MovementMethod<Action<Vector3>>("Warp", typeof(Vector3));
            }

            private T MovementMethod<T>(string name, params Type[] parameters) where T : Delegate =>
                AccessTools.Method(_movement.GetType(), name, parameters)?.CreateDelegate(typeof(T), _movement) as T
                ?? throw new MissingMethodException(_movement.GetType().FullName, name);

            internal Transform Transform => _employee.transform;
            // NPCMovement exposes Agent on current builds. Keep the older
            // binding as a fallback for workers using the private backing field.
            internal NavMeshAgent? Agent => GameBridge.GetMember(_movement, "Agent") as NavMeshAgent ??
                GameBridge.GetMember(_movement, "_agent") as NavMeshAgent;
            internal Vector3 Position => Transform.position;
            internal Vector3 FootPosition => GameBridge.GetMember(_movement, "FootPosition") is Vector3 point ? point : Position;
            internal Vector3 CurrentDestination =>
                GameBridge.GetMember(_movement, "CurrentDestination") is Vector3 point ? point : Position;
            internal bool IsMoving => GameBridge.GetMember(_movement, "IsMoving") is true;
            internal bool CanGetTo(Vector3 point) => _canGetTo(point, 1f);

            internal Vector3? ApproachPoint(Vector3 point, Transform? target, int areaMask,
                Vector3[]? accessPoints)
            {
                if (accessPoints is { Length: > 0 })
                {
                    Vector3 feet = FootPosition;
                    foreach (Vector3 access in accessPoints.OrderBy(access => (access - feet).sqrMagnitude))
                    {
                        if (NavMesh.SamplePosition(access, out var space, .70f, areaMask) &&
                            WithinReach(space.position, access, target, 1.15f) && CanGetTo(space.position))
                            return space.position;
                    }
                }

                if (NavMesh.SamplePosition(point, out var closest, 1.25f, areaMask) &&
                    WithinReach(closest.position, point, target) && CanGetTo(closest.position))
                    return closest.position;

                // The closest polygon can be behind a shelf or on the far side of a wall.
                for (int i = 0; i < 8; i++)
                {
                    var sample = point + Quaternion.Euler(0f, 45f * i, 0f) * Vector3.forward * 1.45f;
                    if (NavMesh.SamplePosition(sample, out var side, .52f, areaMask) &&
                        WithinReach(side.position, point, target) && CanGetTo(side.position))
                        return side.position;
                }
                return null;
            }

            internal static bool WithinReach(Vector3 from, Vector3 to, Transform? target, float reach = 2.15f) =>
                (from - to).sqrMagnitude <= reach * reach && Mathf.Abs(from.y - to.y) <= .75f &&
                (!Physics.Linecast(from + Vector3.up, to + Vector3.up, out var hit,
                     LayerMask.GetMask("Default", "Terrain"), QueryTriggerInteraction.Ignore) ||
                 (target != null && hit.transform.IsChildOf(target)));

            internal void AllowPropertyNavigation()
            {
                int interior = NavMesh.GetAreaFromName("PropertyInterior");
                if (interior >= 0 && Agent is { } agent) agent.areaMask |= 1 << interior;
            }

            internal void SetDestination(Vector3 point)
            {
                if (!_movement.enabled) _movement.enabled = true;
                _setDestination(point);
            }

            internal void Stop() => _stop();
            internal void FacePoint(Vector3 point) => _facePoint(point, .5f);
            internal void Warp(Vector3 point) => _warp(point);
        }

        internal sealed class Stop
        {
            internal readonly LoadingDock Dock;
            internal readonly PropertyWrapper Property;
            internal readonly Component Native;
            internal readonly ParkingData Parking;
            private readonly Component _parking;
            private readonly object _nativeSpot;
            internal readonly Transform Marker;
            internal string Id => Dock.GUID;
            internal string Name => $"{Property.PropertyName} · {BayName}";
            internal readonly string BayName;
            internal readonly int BayNumber;

            internal Stop(LoadingDock dock, PropertyWrapper property, Component native, Component parking,
                string lotId, ParkingAlignment alignment, object nativeSpot, Transform marker)
            {
                Dock = dock;
                Property = property;
                Native = native;
                _parking = parking;
                Parking = new ParkingData(lotId, 0, alignment);
                _nativeSpot = nativeSpot;
                Marker = marker;
                string nativeName = native.gameObject.name;
                BayNumber = BunkerProperty.IsBunker(property) ? DispatchBoard.Number(nativeName) : 0;
                BayName = BayNumber == 0 ? dock.Name : BunkerSigns.BayName(BayNumber);
            }

            internal Vector3 DeparturePoint
            {
                get
                {
                    string member = GameBridge.GetMember(_parking, "UseExitPoint") is true ? "ExitPoint" : "EntryPoint";
                    return AccessPoint(member, 18f);
                }
            }

            internal Vector3 ArrivalPoint => AccessPoint("EntryPoint", 35f);

            private Vector3 AccessPoint(string member, float maxDistance) =>
                GameBridge.GetMember(_parking, member) is Transform point && point != null &&
                (point.position - Marker.position).sqrMagnitude <= maxDistance * maxDistance ? point.position : Marker.position;

            internal string? DockVehicle => OccupantId(Native, "DynamicOccupant", requireAtBay: true);
            internal string? ParkedVehicle => OccupantId(_nativeSpot, "OccupantVehicle", requireAtBay: true);

            internal bool HasVehicle(string vehicleId) => ParkedVehicle == vehicleId || DockVehicle == vehicleId;

            internal bool IsBlocked(string vehicleId) =>
                IsOtherVehicle(OccupantId(Native, "StaticOccupant"), vehicleId) ||
                IsOtherVehicle(DockVehicle, vehicleId) || IsOtherVehicle(ParkedVehicle, vehicleId);

            internal bool ReservedExcept(Component? preparing)
            {
                var detected = GameBridge.GetMember(Native, "DynamicOccupant") as Component;
                var parked = GameBridge.GetMember(_nativeSpot, "OccupantVehicle") as Component;
                bool ownDetector = preparing != null && (detected == preparing || parked == preparing);
                bool assignedOrParked = OccupantId(Native, "StaticOccupant") != null ||
                    (parked != null && parked != preparing && !BayReservation.HasLeft(DistanceSquared(parked)));
                return BayReservation.Occupied(Dock.IsInUse && !ownDetector, assignedOrParked,
                    detected == null || detected == preparing ? null : DistanceSquared(detected)) ||
                    DispatchSaveData.DriverReserves(Id);
            }

            internal bool AtMarker(Component vehicle, float radius = 4.5f) =>
                DistanceSquared(vehicle) <= radius * radius;

            private float DistanceSquared(Component vehicle)
            {
                var delta = vehicle.transform.position - Marker.position;
                // A van directly overhead is closer than the normal 4.5 m parking tolerance.
                return BayNumber != 0 && !GarageLayout.SameFloor(delta.y) ? float.MaxValue : delta.sqrMagnitude;
            }

            // The parking wrapper can wrap an empty native slot in a LandVehicle with a null backing reference.
            private string? OccupantId(object holder, string member, bool requireAtBay = false)
            {
                if (GameBridge.GetMember(holder, member) is not Component vehicle || vehicle == null) return null;
                if (requireAtBay && BayReservation.HasLeft(DistanceSquared(vehicle))) return null;
                return ReadString(vehicle, "GUID");
            }

            private static bool IsOtherVehicle(string? occupantId, string vehicleId) =>
                occupantId != null && occupantId != vehicleId;
        }

        internal sealed class Stock
        {
            internal readonly string Id;
            internal readonly string ItemName;
            internal readonly string Variant;
            internal readonly string VariantName;
            internal string Name => VariantName.Length == 0 ? ItemName : $"{ItemName} · {VariantName}";
            internal readonly int Quantity;
            internal readonly object Slot;
            internal readonly object Item;

            internal Stock(string id, string itemName, string variant, string variantName, int quantity, object slot, object item)
            {
                Id = id;
                ItemName = itemName;
                Variant = variant;
                VariantName = variantName;
                Quantity = quantity;
                Slot = slot;
                Item = item;
            }
        }
    }
}
