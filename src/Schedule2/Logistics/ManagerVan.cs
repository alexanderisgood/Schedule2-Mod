using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using S1API.Deliveries;
using S1API.Money;
using S1API.Vehicles;
using Schedule2.Core.Logistics;
using UnityEngine;
using static Schedule2.Logistics.DispatchNative;

namespace Schedule2.Logistics
{
    // Each bay gets its own network vehicle. Vanilla shops have just one
    // DeliveryVehicle each, so reusing them would move another bay's van.
    internal static class ManagerVan
    {
        private sealed class Parked
        {
            internal readonly Component Car;
            internal readonly object Storage;
            internal int Count = -1;
            internal float EmptySince = -1;
            internal Parked(Component car)
            {
                Car = car;
                Storage = GameBridge.GetMember(car, "Storage") ?? throw new InvalidOperationException("No van storage.");
            }
        }

        private static readonly Dictionary<ManagerOrder, Parked> Fleet = new();
        private static string _code = "";
        private static int _slots;
        private static object? Vehicles => GameBridge.NativeSingleton("ScheduleOne.Vehicles.VehicleManager");
        internal static int Capacity
        {
            get
            {
                if (_slots > 0) return _slots;
                foreach (var prefab in Members(Vehicles, "VehiclePrefabs"))
                {
                    string code = ReadString(prefab, "VehicleCode");
                    string name = ReadString(prefab, "VehicleName");
                    if (code.Length == 0 || !(name.Contains("Veeper", StringComparison.OrdinalIgnoreCase) ||
                        code.Equals("veeper", StringComparison.OrdinalIgnoreCase) || code.Equals("van", StringComparison.OrdinalIgnoreCase)) ||
                        GameBridge.GetMember(prefab, "Storage") is not { } trunk ||
                        GameBridge.GetMember(trunk, "SlotCount") is not int count || count <= 0) continue;
                    _code = code;
                    _slots = count;
                    break;
                }
                return _slots;
            }
        }

        internal static string Deliver(ManagerOrder order, Stop bay)
        {
            if (Capacity < 1) return "Waiting for van";
            var supply = ManagerSupply.Read(order.Store);
            var problem = ManagerOrder.Quote(order.Cart, supply.Listings, Capacity, out float total, out _);
            if (problem != null) return problem;
            if (!(Money.GetOnlineBalance() >= total)) return $"Need ${total:N0} in bank";
            var contents = supply.Packs(order.Cart);
            Place(order, bay, contents, () => supply.Charge(order, total, bay.Name));
            return $"Delivered · ${total:N0}";
        }

        private static void Place(ManagerOrder order, Stop bay, object?[] contents, Action? charge)
        {
            if (Vehicles is not { } manager || Capacity < 1 || Fleet.ContainsKey(order) ||
                Method(manager, "SpawnAndReturnVehicle", 4) is not { } spawn ||
                Method(bay.Native, "SetStaticOccupant", 1) is not { } reserve ||
                spawn.Invoke(manager, new object[] { _code, bay.Marker.position, bay.Marker.rotation, false })
                    is not Component car || car == null) throw new InvalidOperationException("Van unavailable.");
            try
            {
                var parked = new Parked(car);
                string guid = ReadString(car, "GUID");
                if (!Guid.TryParse(guid, out var key) || key == Guid.Empty || GameBridge.GetMember(car, "IsPlayerOwned") is true)
                    throw new InvalidOperationException("Invalid delivery vehicle.");
                var slots = Members(parked.Storage, "ItemSlots").ToArray();
                if (slots.Length < contents.Length || slots.Any(s => GameBridge.GetMember(s, "ItemInstance") != null))
                    throw new InvalidOperationException("Van is not empty and ready.");
                var align = Method(car, "AlignTo", 3) ?? throw new MissingMethodException("AlignTo");
                var alignment = Enum.ToObject(align.GetParameters()[1].ParameterType, (int)bay.Parking.Alignment);
                align.Invoke(car, new object[] { bay.Marker, alignment, true });
                reserve.Invoke(bay.Native, new object[] { car });
                for (int i = 0; i < contents.Length; i++)
                {
                    if (contents[i] is not { } item) continue;
                    Method(slots[i], "SetStoredItem", 2)!.Invoke(slots[i], new[] { item, (object)false });
                    if (GameBridge.GetMember(slots[i], "ItemInstance") is not { } loaded ||
                        ReadString(loaded, "ID") != ReadString(item, "ID") ||
                        !Equals(GameBridge.GetMember(slots[i], "Quantity"), GameBridge.GetMember(item, "Quantity")))
                        throw new InvalidOperationException("Could not load van.");
                }
                var cargo = ReadCargo(parked);
                if (!cargo.Any(s => !string.IsNullOrEmpty(s))) throw new InvalidOperationException("No cargo.");
                charge?.Invoke();
                order.VanId = guid;
                order.Cargo = cargo;
                Fleet.Add(order, parked);
            }
            catch
            {
                Release(bay, car);
                throw;
            }
        }

        private static string[] ReadCargo(Parked van)
        {
            var slots = GameBridge.GetMember(van.Storage, "ItemSlots")!;
            var type = GameBridge.GetGameType("ScheduleOne.Persistence.Datas.ItemSet")!;
            var set = Activator.CreateInstance(type, new[] { slots })!;
            string json = (string)Method(set, "GetJSON", 0)!.Invoke(set, null)!;
            var data = JObject.Parse(json)["Items"]?.ToObject<string[]>() ?? throw new InvalidOperationException("Invalid cargo.");
            int i = 0;
            foreach (var slot in Items(slots))
            {
                if (GameBridge.GetMember(slot, "ItemInstance") == null) data[i] = "";
                else if (string.IsNullOrEmpty(data[i])) throw new InvalidOperationException("Missing cargo.");
                i++;
            }
            if (i == 0 || i != data.Length) throw new InvalidOperationException("Invalid van slot count.");
            return data;
        }

        internal static void Snapshot(ManagerOrder order)
        {
            if (Fleet.TryGetValue(order, out var van) && van.Car != null)
                order.Cargo = ReadCargo(van);
        }

        private static void Release(Stop bay, Component car)
        {
            if (GameBridge.GetMember(bay.Native, "StaticOccupant") is Component current && current == car)
                Method(bay.Native, "SetStaticOccupant", 1)!.Invoke(bay.Native, new object?[] { null });
            Method(car, "DestroyVehicle", 0)!.Invoke(car, null);
        }

        internal static string? Check(ManagerOrder job, Stop bay, int now)
        {
            if (!Fleet.TryGetValue(job, out var van))
            {
                if (job.VanId.Length == 0 && !job.HasCargo) return null;
                var existing = VehicleRegistry.GetByGUID(job.VanId);
                if (existing != null && GameBridge.GetMember(existing, "S1LandVehicle") is Component car && car != null)
                {
                    if (existing.IsPlayerOwned || ReadString(car, "GUID") != job.VanId ||
                        (car.transform.position - bay.Marker.position).sqrMagnitude > 25f) return "Check van";
                    Fleet.Add(job, van = new Parked(car));
                    Method(bay.Native, "SetStaticOccupant", 1)?.Invoke(bay.Native, new object[] { car });
                }
                else
                {
                    if (!job.HasCargo) { job.Depart(now); return "Van departed"; }
                    if (ManagerService.Reserved(bay, DeliveryRegistry.GetAll())) return "Paid cargo waiting";
                    var type = GameBridge.GetGameType("ScheduleOne.Persistence.ItemDeserializer")!;
                    var load = type.GetMethod("LoadItem", new[] { typeof(string) })!;
                    var contents = job.Cargo.Select(raw => string.IsNullOrEmpty(raw) ? null :
                        load.Invoke(null, new object[] { raw }) ?? throw new InvalidOperationException("Waiting for saved cargo.")).ToArray();
                    Place(job, bay, contents, null);
                    return "Ready to unload";
                }
            }
            if (van.Car == null)
            {
                Fleet.Remove(job);
                return "Waiting for van";
            }
            int count = Members(van.Storage, "ItemSlots").Sum(slot => GameBridge.GetMember(slot, "Quantity") as int? ?? 0);
            bool open = GameBridge.GetMember(van.Storage, "IsOpened") is true ||
                GameBridge.GetMember(van.Storage, "CurrentPlayerAccessor") is Component user && user != null;
            if (van.Count != count || open)
            {
                Snapshot(job);
                van.Count = count;
            }
            if (count > 0 || open || GameBridge.GetMember(van.Car, "IsOccupied") is true)
            {
                van.EmptySince = -1;
                return count > 0 ? $"Unload · {count} left" : "Waiting to leave";
            }
            if (van.EmptySince < 0) van.EmptySince = Time.unscaledTime;
            if (Time.unscaledTime - van.EmptySince < 3f) return "Leaving";
            Snapshot(job);
            if (job.HasCargo) return "Ready to unload";
            Release(bay, van.Car);
            Fleet.Remove(job);
            job.Depart(now);
            return "Van departed";
        }

        internal static void Clear()
        {
            Fleet.Clear();
            _slots = 0;
            _code = "";
        }
    }
}
