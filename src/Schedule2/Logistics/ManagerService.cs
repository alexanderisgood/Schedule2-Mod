using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using S1API.Deliveries;
using S1API.Internal.Abstraction;
using S1API.Logging;
using S1API.Money;
using S1API.Property;
using S1API.Saveables;
using Schedule2.Clinic;
using Schedule2.Core.Logistics;
using UnityEngine;
using static Schedule2.Logistics.DispatchNative;

namespace Schedule2.Logistics
{
    public sealed class ManagerSaveData : Saveable
    {
        [SaveableField("StandingOrders")]
        private List<ManagerOrder> _orders = new();
        private static readonly SaveBinding<ManagerSaveData> Binding = new(data => data._orders = new());
        internal static List<ManagerOrder>? Orders => Binding.Current?._orders;
        protected override void OnCreated() => Binding.Created(this);
        protected override void OnLoaded() => Binding.Loaded(this);

        internal static void Reset() => Binding.Leave();
    }

    // Like a driver, a manager has a native employee, home, pay state and save ID.
    // The host creates the employee directly, without paying Manny's Handler fee.
    internal static partial class ManagerService
    {
        private static readonly Log Logger = new("Schedule2.Managers");
        private static readonly HashSet<string> Warnings = new();
        private static float _next;
        private static bool _hiring, _active;
        internal static bool IsManager(string id) => id.StartsWith(ManagerOrder.IdPrefix, StringComparison.Ordinal);
        internal static bool IsManager(object worker) => IsManager(ReadString(worker, "ID"));
        internal static PropertyWrapper? Owned(string code) => ManagerOrder.Eligible(code)
            ? PropertyManager.GetOwnedProperties().FirstOrDefault(p =>
                string.Equals(p.PropertyCode, code, StringComparison.OrdinalIgnoreCase)) : null;

        private static object? Native(PropertyWrapper? property) => property == null ? null :
            GameBridge.GetMember(property, "InnerProperty");

        internal static object? Worker(PropertyWrapper? property) =>
            Members(Native(property), "Employees").FirstOrDefault(e => IsManager(e) &&
                GameBridge.GetMember(e, "Fired") is not true);

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (GameBridge.GetGameType("ScheduleOne.Employees.Employee") is { } employee)
                foreach (var transfer in AccessTools.GetDeclaredMethods(employee).Where(m => m.Name == "TransferToProperty"))
                    harmony.Patch(transfer, prefix: new HarmonyMethod(typeof(ManagerService), nameof(CanTransfer)));
            // Capture trunks before S1API serializes StandingOrders in its Save postfix.
            if (GameBridge.GetGameType("ScheduleOne.Persistence.SaveManager") is { } saves &&
                AccessTools.Method(saves, "Save", new[] { typeof(string) }) is { } save)
                harmony.Patch(save, prefix: new HarmonyMethod(typeof(ManagerService), nameof(Capture)));
            else if (GameBridge.GetGameType("ScheduleOne.PlayerScripts.Player") is { } player &&
                AccessTools.Method(player, "GetInventoryString") is { } inventory)
                harmony.Patch(inventory, prefix: new HarmonyMethod(typeof(ManagerService), nameof(Capture)));
            if (GameBridge.GetGameType("ScheduleOne.Employees.EmployeeManager") is { } employees &&
                AccessTools.Method(employees, "CreateEmployee_Server") is { } create)
                harmony.Patch(create, postfix: new HarmonyMethod(typeof(ManagerService), nameof(Spawned)));
        }

        internal static void Loaded()
        {
            _active = Employees().Any(e => IsManager(e));
            _next = Time.unscaledTime + 3f;
        }

        // A Manager is hired for one property and its standing orders.
        private static bool CanTransfer(object __instance) => !IsManager(__instance);

        private static void Spawned(object? __result)
        {
            // CreateEmployee_Server also handles standard employees and drivers.
            EmployeeWalking.Register(__result);
            if (__result == null || !IsManager(__result)) return;
            _active = true;
            SetWage(__result);
        }

        private static bool SetWage(object worker)
        {
            if (GameBridge.GetMember(worker, "DailyWage") is float wage && wage == ManagerOrder.DailyWage)
                return true;
            SetMember(worker, "SigningFee", (float)ManagerOrder.HiringFee);
            return SetMember(worker, "DailyWage", (float)ManagerOrder.DailyWage);
        }

        internal static string? HiringProblem(string code) => CheckHire(code, out _, out _);

        private static string? CheckHire(string code, out PropertyWrapper? property, out object? building)
        {
            property = null;
            building = null;
            if (!DispatchModule.Ready || !GameBridge.IsHost || _hiring || ManagerSaveData.Orders == null)
                return "Host only. Wait until the save is loaded.";
            property = Owned(code);
            building = Native(property);
            if (property == null || building == null) return "Property unavailable.";
            int staff = Members(building, "Employees").Count();
            bool filled = Worker(property) != null;
            float balance = Money.GetOnlineBalance();
            if (!ManagerOrder.CanHire(code, true, filled, staff, property.EmployeeCapacity, balance))
                return filled ? "This site already has a Manager." : staff >= property.EmployeeCapacity ?
                    "No employee slots left." : "Need $20,000 in the bank.";
            return null;
        }

        internal static string Hire(string code)
        {
            var problem = CheckHire(code, out var property, out var building);
            if (problem != null || property == null || building == null) return problem ?? "Property unavailable.";
            if (GameBridge.NativeSingleton("ScheduleOne.Employees.EmployeeManager") is not { } manager ||
                Method(manager, "CreateEmployee_Server", 10) is not { } create ||
                Method(manager, "GetRandomAppearance", 3) is not { } look ||
                Method(manager, "GenerateRandomName", 3) is not { } name)
                return "Recruitment unavailable.";
            _hiring = true;
            try
            {
                var type = Enum.Parse(create.GetParameters()[1].ParameterType, "Handler");
                object?[] appearance = { true, 0, null }, names = { true, null, null };
                look.Invoke(manager, appearance);
                name.Invoke(manager, names);
                if (!MeetingPoint(code, building, out var position, out var rotation))
                    return "The meeting point isn't ready yet. No charge.";
                string id = ManagerOrder.IdPrefix + Guid.NewGuid().ToString("N");
                object?[] args = { building, type, names[1], names[2], id, true, appearance[1],
                    position, rotation, Guid.NewGuid().ToString() };
                if (create.Invoke(manager, args) is not { } worker || ReadString(worker, "ID") != id)
                    return "No employee created. No charge.";
                _active = true;
                SetWage(worker);
                Money.CreateOnlineTransaction("Manager hire", -ManagerOrder.HiringFee, 1, property.PropertyName);
                return $"Meet {ReadString(worker, "FullName", "your Manager")} {MeetingPlace(code)}. Assign a locker in Dispatch under Managers.";
            }
            catch (Exception error) { Report(code, error); return "Check the roster and bank before retrying."; }
            finally { _hiring = false; }
        }

        internal static IEnumerable<Stop> Bays(string site) => LoadingStops(site: site)
            .Where(s => site != ManagerOrder.Bunker || s.BayNumber is >= 1 and <= GarageLayout.BayCount)
            .OrderBy(s => s.BayNumber);

        internal static string Save(string code, string id, string dock, string shop, Dictionary<string, int> cart)
        {
            if (!GameBridge.IsHost || !DispatchModule.Ready || ManagerSaveData.Orders is not { } orders ||
                Worker(Owned(code)) is not { } worker || ReadString(worker, "ID") != id ||
                !Bays(code).Any(s => s.Id == dock)) return "Check Manager and bay.";
            var offer = ManagerSupply.Read(shop);
            var problem = ManagerOrder.Quote(cart, offer.Listings, ManagerVan.Capacity, out _, out _);
            if (problem != null) return problem;
            ManagerOrder.Configure(orders, code, id, dock, shop, cart, ClinicModule.Now);
            return "";
        }

        private static bool Paid(object worker)
        {
            if (!SetWage(worker) || Home(worker) == null) return false;
            if (GameBridge.GetMember(worker, "PaidForToday") is true) return true;
            if (Method(worker, "IsPayAvailable", 0)?.Invoke(worker, null) is not true ||
                Method(worker, "RemoveDailyWage", 0) is not { } debit || Method(worker, "SetIsPaid", 0) is not { } paid)
                return false;
            debit.Invoke(worker, null);
            paid.Invoke(worker, null);
            return GameBridge.GetMember(worker, "PaidForToday") is true;
        }

        internal static void Tick()
        {
            if (!DispatchModule.Ready || Time.unscaledTime < _next || Time.timeScale <= 0f) return;
            _next = Time.unscaledTime + 1.8f;
            try
            {
                ManagerVan.NetworkTick();
                if (!GameBridge.IsHost || ManagerSaveData.Orders is not { } orders || (!_active && orders.Count == 0)) return;
                int now = ClinicModule.Now;
                // A bank update can reach the host after several bays are served.
                // Track what is still available to spend across both properties.
                float available = Money.GetOnlineBalance();
                foreach (var job in orders)
                    if (job?.PendingPayment is { } payment) available -= payment.Amount;
                foreach (var property in PropertyManager.GetOwnedProperties())
                {
                    string code = property.PropertyCode;
                    if (!ManagerOrder.Eligible(code)) continue;
                    try { ProcessSite(property, code.ToLowerInvariant(), orders, now, ref available); }
                    catch (Exception error) { Report(code, error); }
                }
            }
            catch (Exception error) { Report("Dispatch", error); }
        }

        private static void ProcessSite(PropertyWrapper property, string code, List<ManagerOrder> orders,
            int now, ref float available)
        {
            var jobs = orders.Where(o => o != null && o.Site == code).ToArray();
            bool paid = false;
            string id = "";
            try
            {
                var worker = Worker(property);
                if (worker != null)
                {
                    id = ReadString(worker, "ID");
                    paid = Paid(worker);
                    if (paid && jobs.Any(o => o.Enabled && o.Employee == id))
                        Method(worker, "MarkIsWorking", 0)?.Invoke(worker, null);
                }
            }
            catch (Exception error) { Report(code + " payroll", error); }

            if (jobs.Length == 0) return;
            var bays = Bays(code).ToArray();
            IReadOnlyList<Delivery>? deliveries = null;
            foreach (var job in jobs)
            {
                try
                {
                    long before = (long)job.Due - now;
                    job.MinutesUntilDue(now);
                    if (before > ManagerOrder.LeadMinutes && !job.HasCargo && job.VanId.Length == 0)
                        Logger.Msg($"Recovered a {before}-minute Manager countdown at {code}, dock {job.Dock}.");
                    var bay = bays.FirstOrDefault(b => b.Id == job.Dock);
                    if (bay == null) { job.Status = "Bay unavailable"; continue; }
                    // Cargo that has already been paid for survives a paused order
                    // or a missing employee. Only new purchases require their pay.
                    string? state = ManagerVan.Check(job, bay, now);
                    if (ManagerVan.CanForget(job)) { orders.Remove(job); continue; }
                    if (state != null) { job.Status = state; continue; }
                    if (!job.Enabled || job.Employee != id) { job.Status = "Paused"; continue; }
                    if (!paid) { job.Status = "Check locker and pay"; continue; }
                    bool refill = job.VanId.Length != 0;
                    int wait = job.MinutesUntilDue(now);
                    if (wait > 0)
                    {
                        job.Status = refill ? $"Refill in {wait} min" : $"Due in {wait} min";
                        continue;
                    }
                    bool blocked = Reserved(bay, deliveries ??= DeliveryRegistry.GetAll(), job, refill);
                    if (!(refill ? job.CanRefill(id, paid, blocked, now) : job.CanOrder(id, paid, blocked, now)))
                    { job.Status = "Waiting for bay"; continue; }
                    job.Status = ManagerVan.Deliver(job, bay, ref available);
                }
                catch (Exception error) { job.Status = "Check delivery"; Report(job.Dock, error); }
            }
        }

        internal static bool Reserved(Stop bay, IReadOnlyList<Delivery> deliveries, ManagerOrder job, bool refill = false) =>
            (refill ? bay.IsBlocked(job.VanId) || DispatchSaveData.DriverReserves(bay.Id) :
                bay.ReservedExcept(ManagerVan.Pending(job))) || deliveries.Any(d => d.Status != DeliveryStatus.Completed &&
                string.Equals(d.DestinationCode, bay.Property.PropertyCode, StringComparison.OrdinalIgnoreCase) &&
                d.LoadingDock?.GUID == bay.Id);

        private static void Capture()
        {
            if (!GameBridge.IsHost || ManagerSaveData.Orders is not { } orders) return;
            foreach (var job in orders)
                try { ManagerVan.Snapshot(job); } catch (Exception error) { Report(job.Dock, error); }
        }

        private static void Report(string key, Exception error)
        {
            if (Warnings.Add(key)) Logger.Warning($"Manager {key} • {error.GetBaseException().Message}");
        }

        internal static void Clear()
        {
            _next = Time.unscaledTime + 3f;
            _active = _hiring = false;
            Warnings.Clear();
            ManagerVan.Clear();
            ManagerSaveData.Reset();
        }
    }
}
