using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using S1API.Deliveries;
using S1API.Money;
using S1API.Vehicles;
using Schedule2.Core.Logistics;
using Schedule2.Core.Performance;
using UnityEngine;
using static Schedule2.Logistics.DispatchNative;

namespace Schedule2.Logistics
{
    // Each bay gets its own network vehicle. Vanilla shops have just one
    // DeliveryVehicle each, so reusing them would move another bay's van.
    internal static partial class ManagerVan
    {
        private sealed class Parked
        {
            internal readonly Component Car;
            internal readonly object Storage;
            internal RearDoor? Door;
            internal bool NeedsReplication;
            internal List<object>? RefilledSlots;
            internal int Count = -1;
            internal float EmptySince = -1;
            internal Parked(Component car)
            {
                Car = car;
                Storage = GameBridge.GetMember(car, "Storage") ?? throw new InvalidOperationException("No van storage.");
            }
        }

        private static readonly Dictionary<ManagerOrder, Parked> Fleet = new();
        // A network spawn can return before its inventory has initialized.
        // Hold only the empty vehicle. Recheck eligibility, price and stock
        // from scratch on the next dispatch pass, before charging anything.
        private static readonly Dictionary<ManagerOrder, (Component Car, float Since)> Preparing = new();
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

        internal static string Deliver(ManagerOrder order, Stop bay, ref float available)
        {
            bool refill = order.VanId.Length != 0;
            if (!GameBridge.IsHost || order.PendingPayment != null || order.HasRefill ||
                (refill ? !order.RefillScheduled || !Fleet.ContainsKey(order) : order.HasCargo))
                throw new InvalidOperationException("Order already in progress.");
            if (Capacity < 1) return "Waiting for van";
            var purchase = refill ? order.Missing : order.Cart;
            var supply = ManagerSupply.Read(order.Store);
            var problem = ManagerOrder.Quote(purchase, supply.Listings, Capacity, out float total, out _);
            if (problem != null) return problem;
            float balance = Math.Min(available, Money.GetOnlineBalance());
            if (!(balance >= total)) return $"Need ${total:N0} in bank";
            var contents = supply.Packs(purchase);
            void Charge() => supply.Charge(order, purchase, total, bay.Name);
            if (refill)
            {
                var van = Fleet[order];
                var plan = PlanRefill(van, contents);
                if (plan == null) return "Make room in van";
                order.RefillCargo = contents.Select(SavePack).ToArray();
                try { Charge(); }
                catch { order.RefillCargo = Array.Empty<string>(); throw; }
                available = balance - total;
                if (order.PendingPayment != null) return "Checking bank";
                ApplyRefill(order, bay, van, plan);
                return $"Refilled · ${total:N2}";
            }
            if (!Place(order, bay, contents, Charge)) return "Preparing van";
            available = balance - total;
            return order.PendingPayment == null ? $"Delivered · ${total:N2}" : "Checking bank";
        }

        private static bool Place(ManagerOrder order, Stop bay, object?[] contents, Action? charge)
        {
            if (Capacity < 1 || Fleet.ContainsKey(order) ||
                Method(bay.Native, "SetStaticOccupant", 1) == null)
                throw new InvalidOperationException("Van unavailable.");
            if (!Preparing.TryGetValue(order, out var pending) || pending.Car == null)
            {
                if (Vehicles is not { } manager || Method(manager, "SpawnAndReturnVehicle", 4) is not { } spawn ||
                    spawn.Invoke(manager, new object[] { _code, bay.Marker.position, bay.Marker.rotation, false })
                        is not Component created || created == null) throw new InvalidOperationException("Van unavailable.");
                pending = (created, Time.unscaledTime);
            }
            var car = pending.Car;
            if (GameBridge.GetMember(car, "IsPlayerOwned") is true)
                throw new InvalidOperationException("Invalid delivery vehicle.");
            Parked? parked = null;
            try
            {
                if (!Ready(car) || !EnsureGuid(car, out var guid))
                {
                    Preparing[order] = pending;
                    return false;
                }
                Preparing.Remove(order);
                parked = new Parked(car);
                var align = Method(car, "AlignTo", 3) ?? throw new MissingMethodException("AlignTo");
                var alignment = Enum.ToObject(align.GetParameters()[1].ParameterType, (int)bay.Parking.Alignment);
                align.Invoke(car, new object[] { bay.Marker, alignment, true });
                // Preflight access before payment. Don't publish the van to
                // players or the dock's Handler routes until payment clears.
                parked.Door = new RearDoor(car, parked.Storage, bay.Marker.position);
                var cargo = Fill(parked, contents, stage: charge != null);
                charge?.Invoke();
                order.Cargo = cargo;
                if (order.PendingPayment != null) return true;
                order.VanId = guid;
                Fleet.Add(order, parked);
                BindDock(bay, parked);
                return true;
            }
            finally
            {
                // A preparing van remains empty. A declined or unconfirmed
                // debit must leave no physical items, even for one frame.
                if (!Preparing.ContainsKey(order) && !Fleet.ContainsKey(order))
                {
                    try
                    {
                        parked?.Door?.Dispose();
                        if (parked?.NeedsReplication == true)
                            foreach (var slot in Members(parked.Storage, "ItemSlots"))
                                if (GameBridge.GetMember(slot, "ItemInstance") != null)
                                    Method(slot, "ClearStoredInstance", 1)?.Invoke(slot, new object[] { true });
                    }
                    finally { Release(bay, car); }
                }
            }
        }

        private static bool EnsureGuid(Component car, out string guid)
        {
            guid = ReadString(car, "GUID");
            if (!Guid.TryParse(guid, out var key)) return false;
            if (key != Guid.Empty) return true;
            // Only brand new non-player vehicles can need a host-assigned ID.
            if (Method(car, "SetGUID", 1) is not { } set) return false;
            var type = set.GetParameters()[0].ParameterType;
            var id = Guid.NewGuid();
            object? native = type == typeof(Guid) ? id : Activator.CreateInstance(type, id.ToString());
            set.Invoke(car, new[] { native });
            guid = ReadString(car, "GUID");
            return Guid.TryParse(guid, out key) && key == id;
        }

        private static bool Ready(Component car) =>
            GameBridge.GetMember(car, "IsSpawned") is not false &&
            GameBridge.GetMember(car, "Storage") is { } storage &&
            GameBridge.GetMember(storage, "SlotCount") is int expected && expected > 0 &&
            GameBridge.GetMember(storage, "ItemSlots") is { } slots &&
            (GameBridge.GetMember(slots, "Count") ?? GameBridge.GetMember(slots, "Length")) is int count &&
            count == expected;

        private static string[] Fill(Parked van, object?[] contents, bool stage = false)
        {
            var slots = Members(van.Storage, "ItemSlots").ToArray();
            if (slots.Length < contents.Length || slots.Any(s => GameBridge.GetMember(s, "ItemInstance") != null))
                throw new InvalidOperationException("Van is not empty and ready.");
            for (int i = 0; i < contents.Length; i++)
            {
                if (contents[i] is not { } item) continue;
                if (stage && (Method(slots[i], "ReplicateStoredInstance", 0) == null ||
                    Method(slots[i], "ClearStoredInstance", 1) == null))
                    throw new InvalidOperationException("Van storage cannot sync.");
                if (GameBridge.GetMember(item, "Quantity") is not int size || size < 1 ||
                    Method(slots[i], "GetCapacityForItem", 2)?.Invoke(slots[i], new[] { item, (object)true }) is not int space ||
                    size > space) throw new InvalidOperationException("Order exceeds available van space.");
            }
            van.NeedsReplication = stage;
            for (int i = 0; i < contents.Length; i++)
            {
                if (contents[i] is not { } item) continue;
                string? id = NativeMetadata.ReadItemId(item);
                var quantity = GameBridge.GetMember(item, "Quantity");
                Method(slots[i], "SetStoredItem", 2)!.Invoke(slots[i], new[] { item, (object)stage });
                if (GameBridge.GetMember(slots[i], "ItemInstance") is not { } loaded ||
                    string.IsNullOrEmpty(id) || NativeMetadata.ReadItemId(loaded) != id ||
                    !Equals(GameBridge.GetMember(slots[i], "Quantity"), quantity))
                    throw new InvalidOperationException("Could not load van.");
            }
            var cargo = ReadCargo(van);
            if (!cargo.Any(s => !string.IsNullOrEmpty(s))) throw new InvalidOperationException("No cargo.");
            return cargo;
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
            if (Fleet.TryGetValue(order, out var van) && van.Car != null && Ready(van.Car))
                order.Cargo = ReadCargo(van);
        }

        private static void Release(Stop bay, Component car)
        {
            try
            {
                if (GameBridge.GetMember(bay.Native, "StaticOccupant") is Component current && current == car)
                    Method(bay.Native, "SetStaticOccupant", 1)!.Invoke(bay.Native, new object?[] { null });
            }
            finally
            {
                Method(car, "DestroyVehicle", 0)!.Invoke(car, null);
            }
        }

        internal static Component? Pending(ManagerOrder job) =>
            Preparing.TryGetValue(job, out var pending) ? pending.Car : null;

        // An empty van can still be spawning or waiting for a player to
        // close the trunk. Keep its record until Check has released it.
        internal static bool CanForget(ManagerOrder job) =>
            !job.HasOrder && job.PendingPayment == null && job.VanId.Length == 0 && !job.HasCargo && !job.HasRefill &&
            !Preparing.ContainsKey(job) && !Fleet.ContainsKey(job);

        private static bool Open(object storage) => GameBridge.GetMember(storage, "IsOpened") is true ||
            GameBridge.GetMember(storage, "CurrentPlayerAccessor") is Component user && user != null;

        private static object?[] SavedContents(string[] cargo)
        {
            var type = GameBridge.GetGameType("ScheduleOne.Persistence.ItemDeserializer")!;
            var load = type.GetMethod("LoadItem", new[] { typeof(string) })!;
            // Trailing empty slots in an older, larger inventory aren't cargo.
            int length = Array.FindLastIndex(cargo, raw => !string.IsNullOrEmpty(raw)) + 1;
            return cargo.Take(length).Select(raw => string.IsNullOrEmpty(raw) ? null :
                load.Invoke(null, new object[] { raw }) ?? throw new InvalidOperationException("Waiting for saved cargo.")).ToArray();
        }

        private static Component? Resolve(string id, Stop bay)
        {
            if (!Guid.TryParse(id, out var key) || key == Guid.Empty) return null;
            if (GameBridge.GetMember(bay.Native, "StaticOccupant") is Component occupant &&
                occupant != null && ReadString(occupant, "GUID") == id) return occupant;
            var existing = VehicleRegistry.GetByGUID(id);
            if (existing != null && GameBridge.GetMember(existing, "S1LandVehicle") is Component car &&
                car != null && ReadString(car, "GUID") == id) return car;
            // GUIDManager can be behind the vehicle list while a save is loading.
            return Members(Vehicles, "AllVehicles").OfType<Component>()
                .FirstOrDefault(vehicle => vehicle != null && ReadString(vehicle, "GUID") == id);
        }

        internal static string? Check(ManagerOrder job, Stop bay, int now)
        {
            if (!ManagerSupply.ConfirmFromLedger(job)) return "Checking bank";
            if (Preparing.TryGetValue(job, out var pending))
            {
                var staged = pending.Car;
                if (staged == null) Preparing.Remove(job);
                else if (GameBridge.GetMember(staged, "IsPlayerOwned") is true)
                {
                    Preparing.Remove(job);
                    return "Check van";
                }
                else if (GameBridge.GetMember(staged, "IsOccupied") is true ||
                    (GameBridge.GetMember(staged, "Storage") is { } storage && (Open(storage) ||
                        Members(storage, "ItemSlots").Any(s => GameBridge.GetMember(s, "ItemInstance") != null))))
                    return "Waiting for van";
                else if (Time.unscaledTime - pending.Since > 12f || (!job.Enabled && !job.HasCargo))
                {
                    Preparing.Remove(job);
                    Release(bay, staged);
                    return "Waiting for van";
                }
            }
            if (!Fleet.TryGetValue(job, out var van))
            {
                if (job.VanId.Length == 0 && !job.HasCargo && !job.HasRefill) return null;
                var car = Resolve(job.VanId, bay);
                if (car == null)
                {
                    // The last items could have been unloaded while the bank
                    // was confirming a refill. Only its paid additions remain.
                    if (!job.HasCargo && job.HasRefill)
                    {
                        job.Cargo = job.RefillCargo;
                        job.FinishRefill();
                    }
                    if (!job.HasCargo) { job.Depart(now); return "Van departed"; }
                    if (ManagerService.Reserved(bay, DeliveryRegistry.GetAll(), job)) return "Paid cargo waiting";
                    return Place(job, bay, SavedContents(job.Cargo), null) ? "Ready to unload" : "Preparing van";
                }
                if (GameBridge.GetMember(car, "IsPlayerOwned") is true ||
                    !bay.AtMarker(car, 5f)) return "Check van";
                if (bay.IsBlocked(job.VanId)) return "Waiting for bay";
                if (!Ready(car)) return "Loading van";
                van = new Parked(car);
                // Only a newly rebound empty trunk may need its saved contents.
                if (job.HasCargo && !Members(van.Storage, "ItemSlots").Any(s => GameBridge.GetMember(s, "ItemInstance") != null))
                {
                    if (Open(van.Storage) || GameBridge.GetMember(car, "IsOccupied") is true) return "Loading van";
                    var contents = SavedContents(job.Cargo);
                    try { job.Cargo = Fill(van, contents); }
                    catch { Release(bay, car); throw; }
                }
                if (GameBridge.GetMember(bay.Native, "StaticOccupant") is not Component current || current != car)
                    Method(bay.Native, "SetStaticOccupant", 1)?.Invoke(bay.Native, new object[] { car });
                Fleet.Add(job, van);
            }
            if (van.Car == null)
            {
                van.Door?.Dispose();
                Fleet.Remove(job);
                return "Waiting for van";
            }
            if (!Ready(van.Car)) return "Loading van";
            if (GameBridge.GetMember(van.Car, "IsPlayerOwned") is true || ReadString(van.Car, "GUID") != job.VanId ||
                !bay.AtMarker(van.Car, 5f)) return "Check van";
            if (van.Door == null || !van.Door.Active)
            {
                van.Door?.Dispose();
                van.Door = new RearDoor(van.Car, van.Storage, bay.Marker.position);
            }
            BindDock(bay, van);
            int count = job.CountStock(StockOnBoard(van), now);
            bool open = Open(van.Storage);
            if (van.Count != count || open)
            {
                Snapshot(job);
                van.Count = count;
            }
            bool busy = open || GameBridge.GetMember(van.Car, "IsOccupied") is true;
            if (count > 0 || busy || job.HasRefill || Members(van.Storage, "ItemSlots").Any(Locked))
            {
                van.EmptySince = -1;
                if (job.HasRefill)
                {
                    if (busy || bay.IsBlocked(job.VanId)) return "Paid refill waiting";
                    var plan = PlanRefill(van, SavedContents(job.RefillCargo));
                    if (plan == null) return "Paid · make room";
                    ApplyRefill(job, bay, van, plan);
                    return $"Refilled · ${job.LastPaid:N2}";
                }
                if (count > 0 && job.RefillScheduled)
                    return busy ? "Close van to refill" : null;
                return count > 0 ? $"Unload · {count} left" : "Waiting to leave";
            }
            if (van.EmptySince < 0) van.EmptySince = Time.unscaledTime;
            if (Time.unscaledTime - van.EmptySince < 3f) return "Leaving";
            Snapshot(job);
            if (job.HasCargo) return "Ready to unload";
            van.Door?.Dispose();
            Release(bay, van.Car);
            Fleet.Remove(job);
            job.Depart(now);
            return "Van departed";
        }

        internal static void Clear()
        {
            ClearAccess();
            Fleet.Clear();
            Preparing.Clear();
            _slots = 0;
            _code = "";
        }
    }
}
