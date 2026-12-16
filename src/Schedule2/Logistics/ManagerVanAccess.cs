using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Interaction;
using Schedule2.Core.Logistics;
using UnityEngine;
using static Schedule2.Logistics.DispatchNative;

namespace Schedule2.Logistics
{
    internal static partial class ManagerVan
    {
        // A spawned Veeper has a trunk but isn't a player-owned vehicle or a
        // shop DeliveryVehicle. Give only this van a local rear interaction.
        private sealed class RearDoor : IDisposable
        {
            internal readonly Component Car;
            private readonly object _storage;
            private readonly GameObject _target;
            private readonly InteractionPrompt _prompt;
            private readonly object _previous, _full;
            private readonly float _originalDistance, _distance;
            private readonly Vector3 _parkedAt;
            private bool _enabled;
            internal bool Active => Car != null && _target != null && !_prompt.IsRemoved;

            internal RearDoor(Component car, object storage, Vector3 parkedAt)
            {
                Car = car;
                _storage = storage;
                _parkedAt = parkedAt;
                _previous = GameBridge.GetMember(storage, "AccessSettings") ?? throw new MissingMemberException("AccessSettings");
                _full = Enum.Parse(_previous.GetType(), "Full");
                _originalDistance = GameBridge.GetMember(storage, "MaxAccessDistance") as float? ?? 0;
                if (Method(storage, "CanBeOpened", 0) == null || Method(storage, "Open", 0) == null)
                    throw new MissingMethodException("Vehicle storage access");
                float rear = GameBridge.GetMember(car, "BoundingBoxDimensions") is Vector3 size && size.z > 1f
                    ? size.z * .5f : 2.5f;
                _target = new GameObject("Schedule2 delivery van rear");
                try
                {
                    _target.transform.SetParent(car.transform, false);
                    _target.transform.localPosition = new Vector3(0, 1.1f, -rear - .08f);
                    var box = _target.AddComponent<BoxCollider>();
                    box.isTrigger = true;
                    box.size = new Vector3(1.65f, 1.55f, .28f);
                    // The game's auto-close distance is measured from storage,
                    // which can be several metres ahead of the rear bumper.
                    var origin = storage is Component trunk ? trunk.transform.position : car.transform.position;
                    _distance = Math.Max(_originalDistance, Math.Min(10f, Vector3.Distance(origin, _target.transform.position) + 3.2f));
                    _prompt = InteractionPrompt.CreateBuilder(_target).WithDisplayLocation(box)
                        .WithMessage("Open delivery van").WithRange(2.7f).WithPriority(8).WithoutAngleLimit()
                        .OnInteractionStarted(Interact).Build();
                    _target.SetActive(false);
                }
                catch { UnityEngine.Object.Destroy(_target); throw; }
            }

            internal void Enable()
            {
                if (!Equals(GameBridge.GetMember(_storage, "AccessSettings"), _full))
                    SetMember(_storage, "AccessSettings", _full);
                if (_distance > (GameBridge.GetMember(_storage, "MaxAccessDistance") as float? ?? 0))
                    SetMember(_storage, "MaxAccessDistance", _distance);
                _enabled = true;
                if (!_target.activeSelf) _target.SetActive(true);
            }

            private void Interact()
            {
                if (!_enabled || !Active || !GarageLayout.SameFloor(Car.transform.position.y - _parkedAt.y) ||
                    (Car.transform.position - _parkedAt).sqrMagnitude > 25f ||
                    GameBridge.GetMember(Car, "IsPlayerOwned") is not false || GameBridge.GetMember(Car, "IsOccupied") is true ||
                    !Ready(Car) || Open(_storage) || Method(_storage, "CanBeOpened", 0)?.Invoke(_storage, null) is not true) return;
                // Use the game's own accessor RPC, menu, locks and inventory.
                Method(_storage, "Open", 0)!.Invoke(_storage, null);
            }

            public void Dispose()
            {
                bool restore = _enabled;
                _enabled = false;
                if (_target != null)
                {
                    _target.SetActive(false);
                    _prompt.Dispose();
                    UnityEngine.Object.Destroy(_target);
                }
                if (!restore || Car == null || GameBridge.GetMember(Car, "IsPlayerOwned") is true) return;
                if (Equals(GameBridge.GetMember(_storage, "AccessSettings"), _full))
                    SetMember(_storage, "AccessSettings", _previous);
                if (Equals(GameBridge.GetMember(_storage, "MaxAccessDistance"), _distance))
                    SetMember(_storage, "MaxAccessDistance", _originalDistance);
            }
        }

        // Handlers read the loading dock, never the player's interaction.
        // Keep the actual slot objects so locks, filters and removals are shared.
        private static void BindDock(Stop bay, Parked van)
        {
            if (van.NeedsReplication)
            {
                foreach (var slot in van.RefilledSlots ?? Members(van.Storage, "ItemSlots"))
                    if (GameBridge.GetMember(slot, "ItemInstance") != null)
                        Method(slot, "ReplicateStoredInstance", 0)!.Invoke(slot, null);
                van.RefilledSlots = null;
                van.NeedsReplication = false;
            }
            van.Door!.Enable();
            if (GameBridge.GetMember(bay.Native, "StaticOccupant") is not Component current || current != van.Car)
            {
                if (bay.IsBlocked(ReadString(van.Car, "GUID"))) return;
                Method(bay.Native, "SetStaticOccupant", 1)?.Invoke(bay.Native, new object[] { van.Car });
                if (GameBridge.GetMember(bay.Native, "StaticOccupant") is not Component bound || bound != van.Car) return;
            }
            var slots = GameBridge.GetMember(van.Storage, "ItemSlots")!;
            bool Linked()
            {
                var list = GameBridge.GetMember(bay.Native, "OutputSlots");
                if (list == null) return false;
                if (Products.MixingStations.SameSlot(slots, list)) return true;
                using var outputs = Items(list).GetEnumerator();
                foreach (var slot in Items(slots))
                    if (!outputs.MoveNext() || !Products.MixingStations.SameSlot(slot, outputs.Current)) return false;
                return !outputs.MoveNext();
            }
            if (Linked()) return;
            Method(bay.Native, "RefreshOccupant", 0)?.Invoke(bay.Native, null);
            if (Linked() || GameBridge.GetMember(bay.Native, "StaticOccupant") is not Component owner || owner != van.Car) return;
            // Use an independent list. Clearing a dock must never clear a trunk.
            var copy = Activator.CreateInstance(slots.GetType())!;
            var add = Method(copy, "Add", 1) ?? throw new MissingMethodException("OutputSlots.Add");
            foreach (var slot in Items(slots)) add.Invoke(copy, new[] { slot });
            SetMember(bay.Native, "OutputSlots", copy);
        }

        // Late joins receive a small absolute roster. No inventory data or
        // guest spending requests travel over this channel.
        internal const char Channel = 'H';
        private sealed class Arrival
        {
            public int Id = -1;
            public float X, Y, Z;
            internal bool Matches(Component car) => car != null && CoopLink.NetworkId(car) == Id &&
                GameBridge.GetMember(car, "IsPlayerOwned") is false && ReadString(car, "VehicleCode") == _code &&
                (car.transform.position - new Vector3(X, Y, Z)).sqrMagnitude <= 4f;
        }

        private static readonly Dictionary<int, RearDoor> GuestDoors = new();
        private static float _nextRoster, _expires;
        private static bool _sentVans;

        internal static void NetworkTick()
        {
            if (!GameBridge.IsHost)
            {
                if (GuestDoors.Count != 0 && Time.unscaledTime > _expires) ClearAccess();
                return;
            }
            if ((Fleet.Count == 0 && !_sentVans) || Time.unscaledTime < _nextRoster) return;
            _nextRoster = Time.unscaledTime + 4f;
            var vans = new List<Arrival>();
            foreach (var van in Fleet.Values)
            {
                if (van.NeedsReplication || van.Door?.Active != true || GameBridge.GetMember(van.Car, "IsPlayerOwned") is not false) continue;
                int id = CoopLink.NetworkId(van.Car);
                if (id < 0) continue;
                var p = van.Car.transform.position;
                vans.Add(new Arrival { Id = id, X = p.x, Y = p.y, Z = p.z });
            }
            if (vans.Count > 0 || _sentVans) CoopLink.Broadcast(Channel, vans);
            _sentVans = vans.Count > 0;
        }

        internal static void Receive(int? peer, string body)
        {
            if (peer.HasValue || GameBridge.IsHost || !DispatchModule.Ready || body.Length > 4096 ||
                CoopLink.Read<Arrival[]>(body) is not { Length: <= 32 } vans ||
                vans.Any(v => v == null || v.Id < 0) || vans.Select(v => v.Id).Distinct().Count() != vans.Length) return;
            _expires = Time.unscaledTime + 14f;
            foreach (var pair in GuestDoors.ToArray())
            {
                if (pair.Value.Active && vans.Any(v => pair.Key == v.Id && v.Matches(pair.Value.Car)))
                { pair.Value.Enable(); continue; }
                pair.Value.Dispose();
                GuestDoors.Remove(pair.Key);
            }
            if (vans.Length == GuestDoors.Count || Capacity < 1) return;
            foreach (var car in Members(Vehicles, "AllVehicles").OfType<Component>())
            {
                if (car == null || ReadString(car, "VehicleCode") != _code) continue;
                int id = CoopLink.NetworkId(car);
                if (GuestDoors.ContainsKey(id) || !vans.Any(v => v.Id == id && v.Matches(car)) || !Ready(car)) continue;
                var door = new RearDoor(car, GameBridge.GetMember(car, "Storage")!, car.transform.position);
                GuestDoors.Add(id, door);
                door.Enable();
            }
        }

        private static void ClearAccess()
        {
            foreach (var van in Fleet.Values) van.Door?.Dispose();
            foreach (var door in GuestDoors.Values) door.Dispose();
            GuestDoors.Clear();
            _sentVans = false;
            _nextRoster = _expires = 0;
        }
    }
}
