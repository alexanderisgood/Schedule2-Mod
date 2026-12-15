using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MelonLoader;
using S1API.Entities;
using S1API.Logging;
using S1API.Vehicles;
using Schedule2.Core.Performance;
using Schedule2.Properties;
using UnityEngine;
using UnityEngine.AI;

namespace Schedule2.Logistics
{
    public sealed partial class DispatchModule : ISchedule2Module
    {
        private static readonly Log Logger = new("Schedule2.Dispatch");
        private static readonly Dictionary<string, DriveLeg> Legs = new();
        private const string Prefix = "schedule2_driver_";
        private const string NativeGateType = "ScheduleOne.Map.Gate";
        private object? _update;

        public int Order => 55;
        internal static bool Ready { get; private set; }

        public void Initialize()
        {
            var harmony = new HarmonyLib.Harmony("Schedule2.Dispatch");
            ClientConfigurationSync.Install(harmony);
            ManagementUiGuards.Install(harmony);
            ClientVehicleVisibility.Install(harmony);
            if (GameBridge.GetGameType("ScheduleOne.Employees.Packager") is { } handler &&
                AccessTools.Method(handler, "UpdateBehaviour", Type.EmptyTypes) is { } work)
                harmony.Patch(work, prefix: new HarmonyMethod(typeof(DispatchModule), nameof(AllowHandlerWork)));
            if (GameBridge.GetGameType("ScheduleOne.Vehicles.LandVehicle") is { } landVehicle &&
                AccessTools.Method(landVehicle, "ShouldBePhysicallySimulated", Type.EmptyTypes) is { ReturnType: var result } simulation &&
                result == typeof(bool))
                harmony.Patch(simulation, postfix: new HarmonyMethod(typeof(DispatchModule), nameof(KeepManeuverSimulated)));
            if (GameBridge.GetGameType(NativeGateType) is { } gate &&
                AccessTools.Method(gate, "Close", Type.EmptyTypes) is { } closeGate)
                harmony.Patch(closeGate, prefix: new HarmonyMethod(typeof(DispatchModule), nameof(AllowGateToClose)));
            if (GameBridge.GetGameType("ScheduleOne.Vehicles.AI.VehicleAgent") is { } vehicleAgent &&
                AccessTools.GetDeclaredMethods(vehicleAgent).FirstOrDefault(method =>
                    method.Name == "NavigationCalculationCallback" && method.GetParameters().Length == 2) is { } calculation)
            {
                try
                {
                    var trace = AccessTools.Method(typeof(DispatchModule), nameof(RecordNavigationCalculation));
                    harmony.Patch(calculation, postfix: new HarmonyMethod(trace.MakeGenericMethod(
                        calculation.GetParameters()[0].ParameterType)));
                }
                catch (Exception ex) { Logger.Warning($"Vehicle route diagnostics unavailable: {ex.GetBaseException().Message}"); }
            }
            DispatchClipboard.Install(harmony);
            try { ManagerService.Install(harmony); }
            catch (Exception error) { Logger.Warning($"Manager setup failed. {error.GetBaseException().Message}"); }
            DriverHiring.Install(harmony);
        }

        private static bool AllowHandlerWork(object __instance)
        {
            if (!Ready || !GameBridge.IsHost) return true;
            bool handler = !IsDriver(__instance) && !ManagerService.IsManager(__instance);
            if (__instance is Component worker && worker != null) HandlerWalking.Update(worker, handler);
            return handler;
        }

        private static bool AllowGateToClose(Component __instance)
        {
            if (!Ready || Legs.Count == 0 || !GameBridge.IsHost) return true;
            foreach (var leg in Legs.Values)
                if (leg.KeepsWarehouseGateOpen(__instance)) return false;
            return true;
        }

        private static void KeepManeuverSimulated(Component __instance, ref bool __result)
        {
            if (__result || !Ready || Legs.Count == 0) return;
            // Short parking maneuvers still need wheel physics when the player is across town.
            foreach (DriveLeg leg in Legs.Values)
            {
                if (!leg.UsesManualControls(__instance)) continue;
                if (BunkerProperty.Garage?.Lift.Carries(__instance) == true) return;
                __result = true;
                return;
            }
        }

        private static void RecordNavigationCalculation<TResult>(Component __instance, TResult __0, object? __1)
            where TResult : struct, Enum
        {
            foreach (var leg in Legs.Values)
            {
                if (leg.RecordCalculation(__instance, __0, __1)) return;
            }
        }

        internal static bool IsDriver(object employee)
        {
            string id = DispatchNative.ReadString(employee, "ID");
            if (id.StartsWith(Prefix, StringComparison.Ordinal)) return true;
            if (DispatchSaveData.Drivers is { } drivers)
                foreach (var driver in drivers)
                    if (driver.Id == id) return true;
            return false;
        }

        public void OnPreLoad()
        {
            Ready = false;
            ClientConfigurationSync.Clear();
            ClientVehicleVisibility.BeginLoad();
        }

        public void OnLoadComplete()
        {
            ClientConfigurationSync.Completing();
            ClientVehicleVisibility.FinishLoad();
            if (_update != null) MelonCoroutines.Stop(_update);
            Ready = true;
            if (GameBridge.IsHost)
            {
                ManagerService.Loaded();
                foreach (var employee in DispatchNative.Employees().Where(IsDriver))
                    RegisterDriver(DispatchNative.ReadString(employee, "ID"));
                if (DispatchSaveData.Drivers is { Count: > 0 } drivers)
                {
                    foreach (var driver in drivers.Where(driver => driver.Job is { DockRun: false }))
                    {
                        Cancel(driver);
                        driver.LastUpdate += " Choose loading spots to set a new delivery.";
                    }
                    Logger.Msg($"Loaded {drivers.Count} saved Delivery Driver(s).");
                }
            }
            _update = MelonCoroutines.Start(UpdateWorld());
        }

        public void OnPreSceneChange()
        {
            HandlerWalking.Clear();
            ClientConfigurationSync.Clear();
            ManagementUiGuards.Clear();
            ClientVehicleVisibility.Clear();
            Ready = false;
            if (_update != null) MelonCoroutines.Stop(_update);
            _update = null;
            Legs.Clear();
            DriverHiring.Clear();
            ManagerService.Clear();
            DispatchClipboard.Clear();
            DispatchSaveData.Reset();
        }

        internal static void RegisterDriver(string id)
        {
            if (string.IsNullOrEmpty(id) || DispatchSaveData.Drivers is not { } drivers ||
                drivers.Any(driver => driver.Id == id)) return;
            if (Employee(id) is Component worker && worker != null) HandlerWalking.Update(worker, false);
            drivers.Add(new DispatchSaveData.DeliveryDriver
            {
                Id = id,
                LastUpdate = "Assign a vehicle with your clipboard and leave my wages at my locker."
            });
            Logger.Msg($"Hired Delivery Driver {Name(id)}.");
            SendUpdate(id, "Manny gave me your number. Get me a locker and use the clipboard to assign my vehicle and deliveries.");
        }

        internal static object? Employee(string id)
        {
            foreach (var employee in DispatchNative.Employees())
                if (DispatchNative.ReadString(employee, "ID") == id &&
                    GameBridge.GetMember(employee, "Fired") is not true) return employee;
            return null;
        }

        internal static string Name(string id) => Employee(id) is { } npc
            ? DispatchNative.ReadString(npc, "FullName", "Delivery Driver") : "Delivery Driver";

        internal static string AssignVehicle(DispatchSaveData.DeliveryDriver driver, Component car)
        {
            if (!GameBridge.IsHost || DispatchSaveData.Drivers is not { } drivers || Employee(driver.Id) == null)
                return "The host manages drivers.";
            if (driver.Job != null) return "Finish the current delivery first.";
            string guid = DispatchNative.ReadString(car, "GUID");
            if (drivers.Any(other => other.Id != driver.Id && other.VehicleId == guid && Employee(other.Id) != null))
                return "Another driver has those keys.";
            if (guid.Length == 0) return "This vehicle can't be assigned.";
            driver.VehicleId = guid;
            driver.LastUpdate = $"Assigned {DispatchNative.ReadString(car, "VehicleName", "vehicle")}.";
            return driver.LastUpdate;
        }

        internal static string Schedule(DispatchSaveData.DeliveryDriver driver, DispatchNative.Stop source,
            DispatchNative.Stock stock, string destinationId, bool dealer, int quantity)
        {
            if (!GameBridge.IsHost || Employee(driver.Id) == null) return "The host manages deliveries.";
            if (driver.Job != null) return "Finish the current delivery first.";
            if (driver.VehicleId.Length == 0) return "Assign an owned vehicle first.";
            if (quantity < 1) return "Choose how much cargo to load.";
            if (dealer && !DispatchNative.IsProduct(stock)) return "Dealers only accept finished product.";
            if (!dealer && source.Id == destinationId) return "Choose a different drop-off spot.";
            driver.Job = new DispatchSaveData.Delivery
            {
                DockRun = true, PickupId = source.Id, DestinationId = destinationId,
                DealerDelivery = dealer, ItemId = stock.Id, ItemName = stock.Name, Variant = stock.Variant,
                HasProductVariant = true,
                Quantity = quantity, RemainingQuantity = quantity
            };
            driver.LastUpdate = $"Heading to {source.Name}.";
            return driver.LastUpdate;
        }

        internal static void Cancel(DispatchSaveData.DeliveryDriver driver)
        {
            if (!GameBridge.IsHost || driver.Job == null) return;
            if (Legs.TryGetValue(driver.Id, out var leg)) leg.Stop();
            Legs.Remove(driver.Id);
            driver.Job.RestoreProgress();
            int delivered = driver.Job.Quantity - driver.Job.Remaining;
            string progress = delivered > 0 ? $" Delivered {delivered} × {driver.Job.ItemName}." : "";
            string cargo = driver.Job.PickedUp ? " Check the van for remaining cargo." : "";
            driver.LastUpdate = "Run cancelled." + progress + cargo;
            driver.Job = null;
        }

        private static IEnumerator UpdateWorld()
        {
            var wait = new WaitForSecondsRealtime(.65f);
            var maneuverWait = new WaitForSecondsRealtime(.16f);
            var pending = new List<DispatchSaveData.DeliveryDriver>();
            float nextJobUpdate = 0f;
            while (true)
            {
                var timing = FrameTiming.Measure(FrameArea.Dispatch);
                bool updateJobs = Time.unscaledTime >= nextJobUpdate;
                bool steering = false;
                if (Time.timeScale > 0f && GameBridge.IsHost && DispatchSaveData.Drivers is { } drivers)
                {
                    if (updateJobs) DriverHiring.Update();
                    foreach (var driver in drivers)
                    {
                        if (driver.Job == null) continue;
                        if (!updateJobs && (!Legs.TryGetValue(driver.Id, out var leg) || !leg.HasRoadManeuver)) continue;
                        pending.Add(driver);
                    }
                    // Copy only active drivers before invoking native code that could change the roster.
                    var round = pending.Count > 1 ? new DriverRound(pending) : null;
                    foreach (var driver in pending)
                    {
                        try { Tick(driver, round); }
                        catch (Exception error)
                        {
                            if (driver.LastUpdate != "Dispatch paused. Check the van and loading spots.")
                                Logger.Warning($"Driver job {driver.Id}: {error.GetBaseException()}");
                            driver.LastUpdate = "Dispatch paused. Check the van and loading spots.";
                        }
                    }
                    pending.Clear();
                    foreach (var leg in Legs.Values)
                        if (leg.HasRoadManeuver) { steering = true; break; }
                }
                if (updateJobs)
                {
                    DispatchClipboard.Refresh();
                    nextJobUpdate = Time.unscaledTime + .65f;
                }
                timing.Dispose();
                yield return steering ? maneuverWait : wait;
            }
        }

        private static void Tick(DispatchSaveData.DeliveryDriver driver, DriverRound? round = null)
        {
            if (driver.Job is not { } job) return;
            job.AtBay = job.HandingOver = false;
            if ((round == null ? Employee(driver.Id) : round.Employee(driver.Id)) is not Component employee || employee == null)
            {
                Cancel(driver);
                return;
            }
            if (GameBridge.GetMember(employee, "PaidForToday") is false)
            {
                var pay = DispatchNative.Method(employee, "RemoveDailyWage", 0);
                var markPaid = DispatchNative.Method(employee, "SetIsPaid", 0);
                if (DispatchNative.Method(employee, "GetHome", 0)?.Invoke(employee, null) == null)
                {
                    driver.LastUpdate = "Assign me a locker on the clipboard before I can collect my wages.";
                    return;
                }
                if (pay == null || markPaid == null ||
                    DispatchNative.Method(employee, "IsPayAvailable", 0)?.Invoke(employee, null) is not true)
                {
                    driver.LastUpdate = "Waiting for wages. Leave today's pay in my locker.";
                    return;
                }
                pay.Invoke(employee, null);
                markPaid.Invoke(employee, null);
            }
            DispatchNative.Method(employee, "MarkIsWorking", 0)?.Invoke(employee, null);
            if (DispatchNative.AssignedVehicle(driver.VehicleId) is not { } car ||
                GameBridge.GetMember(car, "Storage") is not { } trunk)
            {
                driver.LastUpdate = "Can't find the assigned vehicle.";
                return;
            }
            if (!Legs.TryGetValue(driver.Id, out var leg) || leg.Car != car)
                Legs[driver.Id] = leg = new DriveLeg(employee, car);

            // Keep the original matching rules for orders saved before native product variants were recorded.
            // A Handler can reserve a stack before lifting it out. At a property
            // only a physical decrease in stock counts towards unloading.
            bool countReserved = job.PickedUp && !job.DealerDelivery;
            int inTrunk = 0;
            bool differentVariant = false;
            List<DispatchNative.Stock>? cargo = null;
            foreach (var item in DispatchNative.Stocks(trunk, job.HasProductVariant, countReserved, job.ItemId ?? ""))
            {
                if (item.Variant != job.Variant) { differentVariant = true; continue; }
                inTrunk = checked(inTrunk + item.Quantity);
                // Only a dealer handoff needs live slot references after counting.
                if (job.PickedUp && job.DealerDelivery) (cargo ??= new List<DispatchNative.Stock>()).Add(item);
            }
            job.Aboard = inTrunk;
            if (job.Remaining <= 0)
            {
                Complete(driver, leg, job);
                return;
            }
            if (!job.PickedUp)
            {
                var pickup = DriverRound.Stop(round, job.PickupId);
                if (pickup == null)
                {
                    driver.LastUpdate = "Can't find the assigned pickup spot.";
                    return;
                }
                if (!leg.ReachLoadingSpot(pickup, driver)) return;
                job.AtBay = true;
                if (inTrunk < job.Quantity)
                {
                    int needed = job.Quantity - inTrunk;
                    driver.LastUpdate = differentVariant
                        ? $"Only {inTrunk}/{job.Quantity} match. Check quality and packaging for {job.ItemName}."
                        : $"At {pickup.Name}. Load {needed} more × {job.ItemName}.";
                    if (!job.PickupNotified && job.PickupWait.Due(Time.time, needed))
                    {
                        job.PickupNotified = true;
                        SendUpdate(driver.Id, $"I'm at {pickup.Name}. Still need {needed} × {job.ItemName}. Close the trunk when it's ready.");
                    }
                    return;
                }
                if (GameBridge.GetMember(trunk, "IsOpened") is true)
                {
                    driver.LastUpdate = $"{job.Quantity} × {job.ItemName} loaded. Close the trunk to dispatch.";
                    return;
                }
                job.Loaded = job.Quantity;
                job.PickedUp = true;
                job.AtBay = false;
                leg.ResetDestination();
                driver.LastUpdate = $"Load ready. Leaving {pickup.Name}.";
                Logger.Msg($"{Name(driver.Id)} received {job.Loaded} × {job.ItemName} at {pickup.Name}.");
                return;
            }

            if (!job.DealerDelivery)
            {
                var dropOff = DriverRound.Stop(round, job.DestinationId);
                if (dropOff == null)
                {
                    driver.LastUpdate = "Can't find the drop-off spot. Check the van for cargo.";
                    return;
                }
                if (!leg.ReachLoadingSpot(dropOff, driver)) return;
                job.AtBay = true;
                if (job.CargoAtArrival < 0)
                {
                    if (inTrunk < job.Loaded)
                    {
                        driver.LastUpdate = $"Cargo missing. Put {job.Loaded - inTrunk} × {job.ItemName} back in the van.";
                        return;
                    }
                    job.CargoAtArrival = inTrunk;
                    Logger.Msg($"{Name(driver.Id)} parked at {dropOff.Name} with {inTrunk} × {job.ItemName}.");
                }
                int unloaded = Mathf.Clamp(job.CargoAtArrival - inTrunk, 0, job.Quantity);
                job.RemainingQuantity = job.Quantity - unloaded;
                job.Loaded = job.Remaining;
                if (job.Remaining == 0) Complete(driver, leg, job);
                else
                {
                    driver.LastUpdate = $"At {dropOff.Name}. Unload {job.Remaining} × {job.ItemName}.";
                    if (!job.DropNotified && job.DropWait.Due(Time.time, job.Remaining))
                    {
                        job.DropNotified = true;
                        SendUpdate(driver.Id, $"Parked at {dropOff.Name}. Can you or a Handler unload the last {job.Remaining} × {job.ItemName}?");
                    }
                }
                return;
            }

            var dealer = NPC.Get(job.DestinationId);
            if (dealer == null || !dealer.Dealer.IsRecruited())
            {
                leg.Stop();
                leg.ResetDestination();
                driver.LastUpdate = "The dealer is unavailable. The cargo is still in the trunk.";
                return;
            }
            if (!leg.ReachDealer(dealer, driver)) return;
            job.HandingOver = true;
            if (DispatchNative.DealerInventory(dealer) is not { } target)
            {
                driver.LastUpdate = $"{dealer.FullName}'s inventory is unavailable. The cargo is still in the van.";
                return;
            }
            if (inTrunk < job.Loaded)
            {
                driver.LastUpdate = "Cargo was taken out of the trunk. Cancel the run or put it back.";
                return;
            }
            for (int i = 0; cargo != null && i < cargo.Count; i++)
            {
                var stock = cargo[i];
                if (DispatchNative.Move(stock, target, job.Loaded) is not int moved)
                {
                    // Never replay a handoff if a slot changed by an unexpected amount.
                    driver.Job = null;
                    Legs.Remove(driver.Id);
                    driver.LastUpdate = $"Run stopped. Check {job.ItemName} in the van and with {dealer.FullName}. The counts don't match.";
                    Logger.Warning($"Stopped delivery from {driver.Id} to {dealer.ID} after an inconsistent {job.ItemId} transfer.");
                    leg.Stop();
                    SendUpdate(driver.Id, driver.LastUpdate);
                    return;
                }
                if (moved == 0) continue;
                job.Unload(moved);
                // Inventory callbacks may have changed the other slots. Read them again next tick.
                if (job.Loaded > 0)
                {
                    driver.LastUpdate = $"Handing over {job.ItemName} to {dealer.FullName}. {job.Loaded} left.";
                    return;
                }
                break;
            }
            if (job.Loaded > 0)
            {
                driver.LastUpdate = $"Waiting on space for {job.Loaded} × {job.ItemName}.";
                return;
            }
            Complete(driver, leg, job);
            if (dealer.Dialogue is { } dialogue && !dialogue.IsDialogueInProgress)
                dialogue.ShowWorldText("Got it. Thanks for the drop-off.", 3);
        }

        // Share only the current pass's lookups. Occupants, cargo and fired state
        // remain live, and a single active driver can stop each scan at the first match.
        private sealed class DriverRound
        {
            private readonly HashSet<string> _requested = new(StringComparer.Ordinal);
            private ILookup<string, object>? _employees;
            private ILookup<string, DispatchNative.Stop>? _stops;
            private bool _scanEmployees, _scanStops;

            internal DriverRound(List<DispatchSaveData.DeliveryDriver> drivers)
            {
                foreach (var driver in drivers)
                    if (driver.Job is { } job && (!job.PickedUp || !job.DealerDelivery))
                        _requested.Add(job.PickedUp ? job.DestinationId : job.PickupId);
            }

            internal object? Employee(string id)
            {
                // An unrelated despawning worker or dock can fail late in the
                // shared scan. Fall back to the original per-job query this round.
                if (_employees == null && !_scanEmployees)
                {
                    try { _employees = DispatchNative.Employees().ToLookup(e => DispatchNative.ReadString(e, "ID")); }
                    catch (Exception) { _scanEmployees = true; }
                }
                if (_employees == null) return DispatchModule.Employee(id);
                return _employees[id].FirstOrDefault(e => GameBridge.GetMember(e, "Fired") is not true);
            }

            internal static DispatchNative.Stop? Stop(DriverRound? round, string id)
            {
                if (round == null || round._scanStops || !round._requested.Contains(id))
                    return DispatchNative.LoadingStops(key => key == id).FirstOrDefault();
                if (round._stops == null)
                {
                    try { round._stops = DispatchNative.LoadingStops(round._requested.Contains).ToLookup(stop => stop.Id); }
                    catch (Exception)
                    {
                        round._scanStops = true;
                        return DispatchNative.LoadingStops(key => key == id).FirstOrDefault();
                    }
                }
                return round._stops[id].FirstOrDefault();
            }
        }

        private static void Complete(DispatchSaveData.DeliveryDriver driver, DriveLeg leg, DispatchSaveData.Delivery job)
        {
            leg.Stop();
            Legs.Remove(driver.Id);
            if (job.HasProductVariant) driver.LastDelivery = job.Order();
            driver.Job = null;
            driver.LastUpdate = $"Delivered {job.Quantity} × {job.ItemName}. Run complete.";
            SendUpdate(driver.Id, driver.LastUpdate);
            Logger.Msg($"{Name(driver.Id)} delivered {job.ItemId} to {job.DestinationId}.");
        }

        private static void SendUpdate(string id, string message)
        {
            try
            {
                if (Employee(id) is { } employee) DispatchNative.SendText(employee, message);
            }
            catch (Exception error) { Logger.Warning($"Couldn't send a driver update: {error.GetBaseException().Message}"); }
        }

        private sealed partial class DriveLeg
        {
            private const float RoadArrivalDistance = 5f;
            private const float MaxWalkFromParking = 65f;
            private static readonly Vector3 WarehouseGate = new(-68.16f, -2.50f, -56.30f);
            private static readonly Vector3 WarehouseLane = new(-72.56f, -2.43f, -58.90f);
            private static readonly Vector3 WarehouseOutward =
                Vector3.ProjectOnPlane(WarehouseGate - WarehouseLane, Vector3.up).normalized;
            private static readonly Vector3 WarehouseNorth = Vector3.Cross(WarehouseOutward, Vector3.up);
            private static readonly Vector3 WarehouseStreet = WarehouseGate + WarehouseOutward * 5.5f;
            private const float WarehouseTurnRadius = 5.25f;
            private static readonly Vector3 WarehouseRoadApproach = WarehouseGate + WarehouseOutward * 3.9f + WarehouseNorth * 6.2f;
            // Turn from the far lane to line up with the existing gate opening.
            private static readonly Vector3 WarehouseTurnStart = WarehouseGate + WarehouseOutward * 5.05f +
                WarehouseNorth * (WarehouseTurnRadius + 1.45f);
            private static readonly Vector3 WarehouseStaging = WarehouseTurnStart + WarehouseNorth * 1.55f;

            internal readonly Component Car;
            private readonly Component _employee;
            private readonly DispatchNative.Courier _courier;
            private readonly object? _agent;
            private Vector3? _destination;
            private Vector3? _alternateStop;
            private Queue<Vector3>? _dockApproaches;
            private Vector3 _stopLocation;
            private Vector3 _parkedAt;
            private Vector3 _lastVehiclePosition;
            private float _started;
            private float _lastVehicleMovement;
            private float _retryAt;
            private float _lastWalk = float.NegativeInfinity;
            private bool _arrived;
            private Vector3? _dockExit;
            private Vector3? _mergePoint;
            private Vector3 _mergeHeading;
            private float _mergeDeadline;
            private string? _approachedDock;
            private bool _leftDock;
            private bool _controlsOverridden;
            private bool _useGeneralGraph;
            private bool? _originalUseRoads;
            private string? _lastCalculation;
            private Vector3? _loadingYardTarget;
            private Vector3? _yardRecoveryPoint;
            private float? _yardDirection;
            private bool _attemptedYardRecovery;
            private bool _retriedWarehouseEntry;
            private bool _leavingWarehouseYard;
            private Component? _warehouseGate;
            private float _nextGateRequest;
            private float _keepGateOpenUntil;
            private bool _searchedForWarehouseGate;
            private Transform? _maneuverObstacle;
            private float _askToClearAt;

            internal DriveLeg(Component employee, Component car)
            {
                Car = car;
                (_wheelbase, _rearAxle) = MeasureAxles(car.transform);
                _employee = employee;
                _courier = new DispatchNative.Courier(employee);
                _courier.AllowPropertyNavigation();
                _agent = GameBridge.GetMember(car, "Agent") ??
                    GameBridge.GetNativeComponent(car.gameObject, "ScheduleOne.Vehicles.AI.VehicleAgent");
            }

            internal bool RecordCalculation<TResult>(Component agent, TResult result, object? path)
                where TResult : struct, Enum
            {
                if (_agent is not Component assigned || assigned != agent) return false;
                _lastCalculation = result.ToString();
                Logger.Msg($"Vehicle pathfinder returned {_lastCalculation} for {_stopLocation:F1} at {Car.transform.position:F1}. " +
                    $"Path returned {path != null}.");
                return true;
            }

            internal bool UsesManualControls(Component car) => _controlsOverridden && Car == car;
            // A full job tick can take the van nearly a metre past a turn or shutter.
            internal bool HasRoadManeuver => _usingGarageControls || _garageMerge != null || _loadingYardTarget.HasValue ||
                (_leavingWarehouseYard && !_leftDock) || _nearMotorPool;
            internal bool KeepsWarehouseGateOpen(Component gate) => _warehouseGate == gate &&
                Time.unscaledTime < _keepGateOpenUntil && Car != null &&
                (Car.transform.position - WarehouseGate).sqrMagnitude <= 15f * 15f;

            internal bool GoTo(Vector3 location, DispatchSaveData.DeliveryDriver driver, bool loadingSpot = false,
                bool dockApproach = false, bool warehouse = false)
            {
                if (BunkerProperty.Garage is { } garage && !LeaveGarage(garage, location, driver)) return false;
                return GoToRoad(location, driver, loadingSpot, dockApproach, warehouse);
            }

            private bool GoToRoad(Vector3 location, DispatchSaveData.DeliveryDriver driver, bool loadingSpot = false,
                bool dockApproach = false, bool warehouse = false)
            {
                if (_arrived && (Car.transform.position - _parkedAt).sqrMagnitude <= 5f * 5f &&
                    ((location - _stopLocation).sqrMagnitude <= 12f * 12f ||
                    (!loadingSpot && !dockApproach && CanWalkFromParking(_parkedAt, location)))) return true;
                if (_arrived) ResetDestination();
                if (_agent == null)
                {
                    driver.LastUpdate = "That vehicle can't drive a route. Cancel and assign a different one.";
                    return false;
                }
                Vector3 vehiclePosition = Car.transform.position;
                if (!dockApproach && (location - _stopLocation).sqrMagnitude > 12f * 12f) _alternateStop = null;
                Vector3 road = _destination ?? _alternateStop ??
                    (loadingSpot || dockApproach ? location : DispatchNative.RoadPoint(location));
                float arrivalDistance = loadingSpot ? 3.5f : warehouse && dockApproach ? 2.8f : RoadArrivalDistance;
                bool atStop = (road - vehiclePosition).sqrMagnitude <= arrivalDistance * arrivalDistance;
                float now = Time.unscaledTime;
                if (_loadingYardTarget.HasValue)
                {
                    if (atStop) return Arrive();
                    ApproachWarehouseDock(driver, vehiclePosition, location);
                    return false;
                }
                if (_destination.HasValue)
                {
                    if (atStop)
                    {
                        if ((location - _stopLocation).sqrMagnitude <= 12f * 12f) return Arrive();
                        DispatchNative.Method(_agent, "StopNavigating", 0)?.Invoke(_agent, null);
                        ResetDestination();
                        return false;
                    }
                    if ((vehiclePosition - _lastVehiclePosition).sqrMagnitude >= 1f)
                    {
                        _lastVehiclePosition = vehiclePosition;
                        _lastVehicleMovement = now;
                    }
                    if (now - _started < 4f || (now - _lastVehicleMovement < 12f && now - _started < 120f &&
                        (GameBridge.GetMember(_agent, "AutoDriving") is true ||
                        GameBridge.GetMember(_agent, "NavigationCalculationInProgress") is true))) return false;
                    // The native agent can finish one car length short of a projected destination.
                    // A dealer can meet the driver on foot from there.
                    if (!loadingSpot && !dockApproach && (location - _stopLocation).sqrMagnitude <= 12f * 12f &&
                        (FlatDistanceSquared(vehiclePosition, road) <= 8f * 8f || CanWalkFromParking(vehiclePosition, location)))
                        return Arrive();
                    Logger.Msg($"{Name(driver.Id)} stopped at {vehiclePosition:F1}. " +
                        $"Auto-driving {GameBridge.GetMember(_agent, "AutoDriving")}, " +
                        $"calculating {GameBridge.GetMember(_agent, "NavigationCalculationInProgress")}, " +
                        $"path result {_lastCalculation ?? "unreported"}, on graph " +
                        $"{DispatchNative.Method(_agent, "IsOnVehicleGraph", 0)?.Invoke(_agent, null)}.");
                    DispatchNative.Method(_agent, "StopNavigating", 0)?.Invoke(_agent, null);
                    if (_mergePoint is { } merge && (vehiclePosition - merge).sqrMagnitude < 12f * 12f)
                    {
                        _dockExit = merge;
                        _mergePoint = null;
                        _mergeDeadline = now + 22f;
                        _leftDock = false;
                        _destination = null;
                        _retryAt = now + .65f;
                        return false;
                    }
                    if (!_useGeneralGraph)
                    {
                        _useGeneralGraph = true;
                        _destination = null;
                        _retryAt = now + 1f;
                        driver.LastUpdate = "Trying another route.";
                        return false;
                    }
                    if (dockApproach && _dockApproaches is { Count: > 0 })
                    {
                        _alternateStop = _dockApproaches.Dequeue();
                        _useGeneralGraph = false;
                        RestoreRoadFlags();
                        _destination = null;
                        _retryAt = now + 1f;
                        driver.LastUpdate = "Trying another road into the loading spot.";
                        return false;
                    }
                    if (warehouse && loadingSpot && TryEnterWarehouse(vehiclePosition, location))
                    {
                        _destination = null;
                        return false;
                    }
                    if (!dockApproach && !loadingSpot)
                    {
                        _failedDealerParking.Add(road);
                        _alternateStop = FindAlternateStop(location, vehiclePosition);
                        if (!_alternateStop.HasValue) _failedDealerParking.Clear();
                        RestoreRoadFlags();
                        _useGeneralGraph = false;
                    }
                    _destination = null;
                    _retryAt = now + 12f;
                    driver.LastUpdate = loadingSpot ? "Can't pull into the loading spot. Check the driveway." :
                        _alternateStop.HasValue ? "Road blocked. Trying another place to park." :
                            "Driver couldn't reach the stop. Move the vehicle onto the road.";
                    return false;
                }
                if (now < _retryAt) return false;
                if (!EnterAssignedVehicle(driver, false)) return false;
                _stopLocation = location;
                if (atStop) return Arrive();
                if (!_leftDock && ClearLoadingBay(driver, vehiclePosition)) return false;
                DispatchNative.Method(Car, "ExitPark", 1)?.Invoke(Car, new object[] { false });
                DispatchNative.Method(Car, "StartVehicle", 0)?.Invoke(Car, null);
                var navigate = DispatchNative.Method(_agent, "Navigate", 3);
                if (navigate == null) return false;
                var settings = Activator.CreateInstance(navigate.GetParameters()[1].ParameterType);
                if (settings == null) return false;
                if (_useGeneralGraph && GameBridge.GetMember(_agent, "Flags") is { } flags &&
                    GameBridge.GetMember(flags, "UseRoads") is bool useRoads)
                {
                    _originalUseRoads ??= useRoads;
                    DispatchNative.SetMember(flags, "UseRoads", false);
                }
                DispatchNative.SetMember(settings, "endAtRoad", !loadingSpot && !_useGeneralGraph);
                DispatchNative.SetMember(settings, "ensureProximityToGraph", false);
                DispatchNative.SetMember(settings, "teleportToGraphIfCalculationFails", false);
                _lastCalculation = null;
                navigate.Invoke(_agent, new[] { (object)road, settings, null });
                _started = now;
                _lastVehicleMovement = now;
                _lastVehiclePosition = vehiclePosition;
                _destination = road;
                driver.LastUpdate = driver.Job?.PickedUp == true ? "On the road to the drop-off." : "On the road to the pickup.";
                string routing = _useGeneralGraph ? "the general vehicle graph" : "the road network";
                Logger.Msg($"{Name(driver.Id)} started a vehicle leg at {vehiclePosition:F1} toward {road:F1} using {routing}.");
                return false;
            }

            private bool EnterAssignedVehicle(DispatchSaveData.DeliveryDriver driver, bool underground)
            {
                if (GameBridge.GetMember(_employee, "IsInVehicle") is true) return true;
                if (GameBridge.GetMember(Car, "IsOccupied") is true)
                {
                    driver.LastUpdate = "Waiting for the vehicle to be free.";
                    return false;
                }
                if (BunkerProperty.RouteCrew(_courier, intoBunker: underground) is { } liftStatus)
                {
                    driver.LastUpdate = liftStatus;
                    return false;
                }
                var vehicle = Car.transform;
                var center = vehicle.position;
                var sides = GameBridge.GetMember(Car, "driverEntryPoint") is Transform door && door != null
                    ? new[] { door.position, center + vehicle.right * 1.6f, center - vehicle.right * 1.6f }
                    : new[] { center + vehicle.right * 1.6f, center - vehicle.right * 1.6f };
                if (!WalkTo(driver, center, vehicle, "Walking to the vehicle.",
                        "Can't reach the vehicle. Check the space around the driver's door.", sides)) return false;
                DispatchNative.Method(_employee, "EnterVehicle", 2)?.Invoke(_employee, new object?[] { null, Car });
                if (GameBridge.GetMember(_employee, "IsInVehicle") is true) return true;
                driver.LastUpdate = "Couldn't get into the vehicle. Check that the driver's door is clear.";
                return false;
            }

            internal void ResetDestination()
            {
                ReleaseDockControls();
                RestoreRoadFlags();
                _arrived = false;
                _destination = null;
                _alternateStop = null;
                _failedDealerParking.Clear();
                _dockApproaches = null;
                _loadingYardTarget = null;
                _warehouseTurn = null;
                _yardRecoveryPoint = null;
                _yardDirection = null;
                _attemptedYardRecovery = false;
                _retriedWarehouseEntry = false;
                _leavingWarehouseYard = false;
                _nextGateRequest = 0f;
                _keepGateOpenUntil = 0f;
                _maneuverObstacle = null;
                _askToClearAt = 0f;
                _dockExit = null;
                _mergePoint = null;
                _mergeDeadline = 0f;
                _approachedDock = null;
                _leftDock = false;
                _useGeneralGraph = false;
                _retryAt = 0f;
            }

            private bool ClearLoadingBay(DispatchSaveData.DeliveryDriver driver, Vector3 position)
            {
                if (!_dockExit.HasValue)
                {
                    var dock = DispatchNative.LoadingStops().FirstOrDefault(stop =>
                    {
                        float distance = (stop.Marker.position - position).sqrMagnitude;
                        return distance <= 4.5f * 4.5f && (stop.DockVehicle == driver.VehicleId ||
                            stop.ParkedVehicle == driver.VehicleId ||
                            (distance <= 3.5f * 3.5f && stop.Id == driver.Job?.PickupId && !stop.IsBlocked(driver.VehicleId)));
                    });
                    if (dock == null) return false;
                    if (IsWarehouse(dock))
                    {
                        // The game can park the same van either way round. Follow
                        // its axis towards the yard, never into the wall behind it.
                        var facing = Vector3.ProjectOnPlane(Car.transform.forward, Vector3.up).normalized;
                        _yardDirection = Vector3.Dot(facing, WarehouseLane - position) >= 0f ? 1f : -1f;
                        _dockExit = position + facing * (_yardDirection.Value * 4.8f);
                        _leavingWarehouseYard = true;
                        StartDockExit();
                        string gear = _yardDirection.Value > 0f ? "forward" : "in reverse";
                        Logger.Msg($"{Name(driver.Id)} is leaving {dock.Name} {gear} from {position:F1} toward {_dockExit.Value:F1}.");
                        return true;
                    }
                    var edge = DispatchNative.RoadPoint(dock.DeparturePoint);
                    var outward = Vector3.ProjectOnPlane(edge - dock.Marker.position, Vector3.up).normalized;
                    if (outward.sqrMagnitude < .5f) return false;
                    // A nearby road node can project to the apron. Cross the sidewalk before starting the road leg.
                    Vector3 street = edge + outward * Mathf.Max(0f, 8.5f - Vector3.Dot(edge - dock.Marker.position, outward));
                    Vector3 sampled = DispatchNative.RoadPoint(street);
                    Vector3 road = Vector3.Dot(sampled - street, outward) >= -.75f &&
                        (sampled - street).sqrMagnitude <= 3f * 3f ? sampled : street;
                    if ((road - position).sqrMagnitude > 17f * 17f) return false;
                    _dockExit = road;
                    // If the pathfinder cannot turn out of the driveway, follow the far lane away from the bay first.
                    _mergeHeading = Vector3.Cross(outward, Vector3.up);
                    _mergePoint = road + outward * 4f + _mergeHeading * 7f;
                    StartDockExit();
                    Logger.Msg($"{Name(driver.Id)} is pulling out of {dock.Name} from {position:F1} toward {road:F1}.");
                }

                Vector3 remaining = Vector3.ProjectOnPlane(_dockExit.Value - position, Vector3.up);
                if (_leavingWarehouseYard && _dockExit.Value != WarehouseStreet && remaining.sqrMagnitude < 1.8f * 1.8f)
                {
                    _dockExit = _dockExit.Value == WarehouseLane ? WarehouseStreet : WarehouseLane;
                    Logger.Msg($"Vehicle is crossing the Docks Warehouse yard from {position:F1} toward {_dockExit.Value:F1}.");
                    return true;
                }
                if (_leavingWarehouseYard && _dockExit.Value == WarehouseStreet && !RequestWarehouseGate())
                {
                    HoldManeuverBrake();
                    driver.LastUpdate = "Waiting for the warehouse gate to open.";
                    return true;
                }
                var forward = Vector3.ProjectOnPlane(Car.transform.forward, Vector3.up).normalized;
                bool merging = _mergeDeadline > 0f;
                bool aligned = merging && remaining.sqrMagnitude <= 4f * 4f &&
                    Vector3.Dot(forward, _mergeHeading) >= .78f;
                if (remaining.sqrMagnitude <= 1.1f * 1.1f || aligned ||
                    (merging && Time.unscaledTime >= _mergeDeadline))
                {
                    ReleaseDockControls();
                    _leftDock = true;
                    _leavingWarehouseYard = false;
                    _yardDirection = null;
                    Logger.Msg(merging ? $"{Name(driver.Id)} resumed navigation after merging at {position:F1}." :
                        $"{Name(driver.Id)} cleared the loading bay at {position:F1}.");
                    _mergeDeadline = 0f;
                    return false;
                }

                bool clear = _leavingWarehouseYard ? CreepToward(position, _dockExit.Value, 6f, .82f, _yardDirection) :
                    CreepToward(position, _dockExit.Value, 8f, .60f);
                driver.LastUpdate = clear ? (merging ? "Merging into traffic." : "Pulling out of the loading bay.") :
                    "Waiting for the loading bay exit to clear.";
                return true;
            }

            private void StartDockExit()
            {
                DispatchNative.Method(Car, "ExitPark", 1)?.Invoke(Car, new object[] { false });
                DispatchNative.Method(Car, "StartVehicle", 0)?.Invoke(Car, null);
            }

            private bool TryEnterWarehouse(Vector3 position, Vector3 bay)
            {
                // The existing gate connects the street and yard physically, but the vehicle graph stops at the curb.
                if ((position - WarehouseGate).sqrMagnitude > 22f * 22f) return false;
                Vector3 inward = -WarehouseOutward;
                Vector3 fromGate = position - WarehouseGate;
                float depth = Vector3.Dot(fromGate, inward);
                float lateral = Mathf.Abs(Vector3.Dot(fromGate, Vector3.Cross(Vector3.up, inward)));
                bool aligned = lateral <= 1.1f && Mathf.Abs(Vector3.Dot(Car.transform.forward, inward)) > .89f;
                _loadingYardTarget = depth >= 3.5f ? bay : aligned ? WarehouseLane : WarehouseStaging;
                _lastVehiclePosition = position;
                _lastVehicleMovement = Time.unscaledTime;
                StartDockExit();
                Logger.Msg($"Vehicle is approaching the Docks Warehouse gate from {position:F1} toward {_loadingYardTarget.Value:F1}.");
                return true;
            }

            private static bool IsInsideWarehouseYard(Vector3 position, Vector3 bay)
            {
                // A restored van between the gate and dock can finish parking from the yard.
                // Check the driveway itself so a nearby street on the other side isn't mistaken for it.
                if (Mathf.Abs(position.y - WarehouseLane.y) > 1.8f ||
                    Vector3.Dot(position - WarehouseGate, -WarehouseOutward) < 3.5f ||
                    (position - WarehouseGate).sqrMagnitude > 22f * 22f) return false;
                Vector3 driveway = Vector3.ProjectOnPlane(bay - WarehouseLane, Vector3.up);
                float distance = Vector3.Dot(position - WarehouseLane, driveway);
                float progress = driveway.sqrMagnitude > .01f ? Mathf.Clamp01(distance / driveway.sqrMagnitude) : 0f;
                return FlatDistanceSquared(position, WarehouseLane + driveway * progress) <= 3.5f * 3.5f;
            }

            private void ApproachWarehouseDock(DispatchSaveData.DeliveryDriver driver, Vector3 position, Vector3 bay)
            {
                float now = Time.unscaledTime;
                var forward = Vector3.ProjectOnPlane(Car.transform.forward, Vector3.up).normalized;
                if (_yardRecoveryPoint is { } retreat)
                {
                    if (FlatDistanceSquared(retreat, position) > 1f && now - _lastVehicleMovement < 9f)
                    {
                        driver.LastUpdate = CreepToward(position, retreat, 4.2f, .82f, -_yardDirection)
                            ? "Moving away from the gate to line up again."
                            : "Waiting for room to clear the gate.";
                        return;
                    }
                    _yardRecoveryPoint = null;
                    _yardDirection = null;
                    _lastVehiclePosition = position;
                    _lastVehicleMovement = now;
                }
                Vector3 target = _loadingYardTarget!.Value;
                bool liningUp = target == WarehouseStaging;
                bool readyToTurn = liningUp && FlatDistanceSquared(target, position) <= 1.4f * 1.4f;
                // Finish lining up before asking for the gate. The staging point is still on the street side.
                if (target != bay && (!liningUp || readyToTurn) && !RequestWarehouseGate())
                {
                    HoldManeuverBrake();
                    _lastVehicleMovement = now;
                    driver.LastUpdate = "Waiting for the warehouse gate to open.";
                    return;
                }
                if (readyToTurn)
                {
                    target = WarehouseLane;
                    Vector3 towardGate = -WarehouseNorth;
                    float direction = Vector3.Dot(forward, towardGate) >= 0f ? 1f : -1f;
                    var points = new List<Vector3> { WarehouseStaging + WarehouseNorth * 1.7f };
                    AddQuarterTurn(points, WarehouseTurnStart, towardGate, -WarehouseOutward, WarehouseTurnRadius);
                    // Leave room for the rear of the van to swing wide before entering the narrow opening.
                    points.Add(WarehouseGate - WarehouseOutward * 1.15f + WarehouseNorth * .85f);
                    points.Add(WarehouseLane + WarehouseNorth * .35f);
                    _warehouseTurn = new RoadManeuver(points, direction);
                    _yardDirection = direction;
                    _loadingYardTarget = target;
                    _lastVehicleMovement = now;
                    _lastVehiclePosition = position;
                    _attemptedYardRecovery = false;
                    Logger.Msg($"Vehicle lined up for the Docks Warehouse gate at {position:F2}, " +
                        $"heading {Car.transform.eulerAngles.y:F0}°.");
                }
                bool clear;
                if (_warehouseTurn is { } turn)
                {
                    if (DriveRoadManeuver(turn, out clear, speedLimit: 3.8f, followRearAxle: true))
                    {
                        _warehouseTurn = null;
                        _loadingYardTarget = bay;
                        _yardDirection = null;
                        _lastVehicleMovement = now;
                        _lastVehiclePosition = position;
                        Logger.Msg($"Vehicle cleared the Docks Warehouse gate at {position:F2}.");
                        return;
                    }
                }
                else
                {
                    if (target == WarehouseLane && FlatDistanceSquared(target, position) <= 1.4f * 1.4f)
                    {
                        target = bay;
                        _yardDirection = null;
                        _attemptedYardRecovery = false;
                    }
                    _loadingYardTarget = target;
                    var remaining = Vector3.ProjectOnPlane(target - position, Vector3.up).normalized;
                    float alignment = Vector3.Dot(forward, remaining);
                    _yardDirection ??= alignment < -.32f ? -1f : 1f;
                    if (alignment * _yardDirection.Value < -.90f) _yardDirection = -_yardDirection.Value;
                    clear = CreepToward(position, target, target == WarehouseStaging ? 3.8f : 6f, .82f, _yardDirection);
                }
                if ((position - _lastVehiclePosition).sqrMagnitude > .36f)
                {
                    _lastVehiclePosition = position;
                    _lastVehicleMovement = now;
                }
                bool stalled = now - _lastVehicleMovement >= 8f;
                if (stalled && !_attemptedYardRecovery)
                {
                    _lastVehicleMovement = now;
                    _attemptedYardRecovery = true;
                    _yardRecoveryPoint = position - forward * ((_yardDirection ?? 1f) * 3f);
                    if (!_retriedWarehouseEntry && _warehouseTurn != null)
                    {
                        _retriedWarehouseEntry = true;
                        _loadingYardTarget = WarehouseStaging;
                    }
                    _warehouseTurn = null;
                    Logger.Msg($"Vehicle is pulling clear of the Docks Warehouse gate at {position:F2}, " +
                        $"heading {Car.transform.eulerAngles.y:F0}°, obstacle {_maneuverObstacle?.name ?? "none"}.");
                }
                driver.LastUpdate = stalled || !clear ? "Driveway blocked. Waiting for room to line up." :
                    target == WarehouseStaging ? "Lining up with the gate." :
                    "Pulling into the loading yard.";
            }

            private bool RequestWarehouseGate()
            {
                // The native gate auto-closes without a nearby player. Give the scheduled van time to cross.
                _keepGateOpenUntil = Time.unscaledTime + 1.4f;
                // This is the centre of the owned warehouse's existing sliding gate.
                Vector3 entrance = WarehouseGate - WarehouseOutward * .6f + Vector3.up * 1.15f;
                if (!TryFindGatePanel(entrance, out var hit) &&
                    !TryFindGatePanel(entrance - WarehouseNorth * .75f, out hit) &&
                    !TryFindGatePanel(entrance + WarehouseNorth * .75f, out hit))
                {
                    _nextGateRequest = 0f;
                    return true;
                }
                if (_warehouseGate == null && !_searchedForWarehouseGate)
                {
                    _searchedForWarehouseGate = true;
                    for (Transform? node = hit.transform; node != null && node != hit.transform.root; node = node.parent)
                    {
                        _warehouseGate = GameBridge.GetNativeComponent(node.gameObject, NativeGateType) as Component;
                        if (_warehouseGate != null) break;
                    }
                    if (_warehouseGate == null && GameBridge.GetGameType(NativeGateType) is { } type &&
                        AccessTools.GetDeclaredMethods(typeof(UnityEngine.Object)).FirstOrDefault(method =>
                            method.Name == "FindObjectsOfType" && method.IsGenericMethodDefinition &&
                            method.GetParameters().Length == 0)?.MakeGenericMethod(type).Invoke(null, null) is { } gates)
                    {
                        var panel = hit.transform;
                        _warehouseGate = DispatchNative.Items(gates).OfType<Component>().FirstOrDefault(gate => gate != null &&
                            (GameBridge.GetMember(gate, "Gate1") is Transform first && panel.IsChildOf(first) ||
                             GameBridge.GetMember(gate, "Gate2") is Transform second && panel.IsChildOf(second)));
                    }
                    if (_warehouseGate == null) Logger.Warning("The closed Docks Warehouse gate has no available gate controller.");
                }
                if (_warehouseGate != null && GameBridge.GetMember(_warehouseGate, "IsOpen") is false &&
                    Time.unscaledTime >= _nextGateRequest && DispatchNative.Method(_warehouseGate, "Open", 0) is { } open)
                {
                    bool firstRequest = _nextGateRequest == 0f;
                    _nextGateRequest = Time.unscaledTime + 2f;
                    open.Invoke(_warehouseGate, null);
                    if (firstRequest) Logger.Msg("The delivery driver requested the Docks Warehouse gate to open.");
                }
                return false;
            }

            private static bool TryFindGatePanel(Vector3 origin, out RaycastHit hit) =>
                Physics.Raycast(origin, -WarehouseOutward, out hit, 3f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && string.Equals(hit.transform.name, "Gate", StringComparison.Ordinal);

            private bool CreepToward(Vector3 position, Vector3 target, float maxSpeed, float sensorHeight,
                float? travelDirection = null, float? steeringDemand = null, float sensorDistance = 3.5f)
            {
                Vector3 remaining = Vector3.ProjectOnPlane(target - position, Vector3.up);
                var forward = Vector3.ProjectOnPlane(Car.transform.forward, Vector3.up).normalized;
                float direction = travelDirection ?? (Vector3.Dot(forward, remaining) < 0f ? -1f : 1f);
                var travel = forward * direction;
                float turnAngle = Vector3.SignedAngle(travel, remaining, Vector3.up);
                float steering = steeringDemand ?? turnAngle / 40f * direction;
                // Look along the turn in the yard. A straight cast can see a wall beyond the swept path.
                if ((_loadingYardTarget.HasValue || _leavingWarehouseYard || _usingGarageControls) && Mathf.Abs(turnAngle) > 24f)
                {
                    travel = Vector3.RotateTowards(travel, remaining.normalized, .28f, 0f);
                    maxSpeed = Mathf.Min(maxSpeed, 4.5f);
                }
                bool onPath = Physics.SphereCast(position + Vector3.up * sensorHeight, .65f, travel, out var hit, sensorDistance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.transform != null &&
                    !hit.transform.IsChildOf(Car.transform) && !hit.transform.IsChildOf(_employee.transform) &&
                    hit.point.y > position.y - .30f;
                bool turning = _bayTurn is { Count: > 0 } || _streetTurn is { Count: > 0 };
                var obstacle = onPath ? hit.transform : turning ? GarageCornerObstacle(position, forward, direction, steering) : null;
                bool blocked = obstacle != null;
                if (obstacle != null && obstacle != _maneuverObstacle)
                {
                    _askToClearAt = 0f;
                    Vector3 at = onPath ? hit.point : obstacle.position;
                    Logger.Msg($"Vehicle stopped for {obstacle.root.name}/{obstacle.name} at {at:F1} while turning from {position:F1} toward {target:F1}.");
                }
                _maneuverObstacle = obstacle;
                if (_maneuverObstacle != null && (_leavingWarehouseYard || _loadingYardTarget.HasValue || _usingGarageControls) &&
                    Time.unscaledTime >= _askToClearAt)
                {
                    _askToClearAt = Time.unscaledTime + 3f;
                    AskWarehouseEmployeeToMove(_maneuverObstacle, position, travel);
                }
                bool tooFast = GameBridge.GetMember(Car, "Speed_Kmh") is float speed && Mathf.Abs(speed) >= maxSpeed;
                DispatchNative.SetMember(Car, "IsPhysicallySimulated", true);
                DispatchNative.SetMember(Car, "overrideControls", true);
                DispatchNative.SetMember(Car, "handbrakeOverride", blocked);
                DispatchNative.SetMember(Car, "throttleOverride", blocked || tooFast ? 0f : direction * .4f);
                float steeringLimit = steeringDemand.HasValue ? 1f : .8f;
                DispatchNative.SetMember(Car, "steerOverride", Mathf.Clamp(steering, -steeringLimit, steeringLimit));
                _controlsOverridden = true;
                return !blocked;
            }

            private static void AskWarehouseEmployeeToMove(Transform obstacle, Vector3 vehiclePosition, Vector3 travel)
            {
                // Characters can share the scene's NPCs root. Identify the one
                // whose capsule is actually in the swept path.
                var employee = DispatchNative.Employees().OfType<Component>()
                    .FirstOrDefault(person => person != null && obstacle.IsChildOf(person.transform));
                if (employee == null || IsDriver(employee) || GameBridge.GetMember(employee, "Fired") is true ||
                    GameBridge.GetMember(employee, "IsConscious") is false) return;
                var worker = new DispatchNative.Courier(employee);
                if (worker.Agent is not { } agent || GameBridge.GetMember(employee, "IsInVehicle") is true) return;
                Vector3 side = Vector3.Cross(Vector3.up, travel);
                Vector3 feet = worker.FootPosition;
                worker.AllowPropertyNavigation();
                if (!agent.enabled) agent.enabled = true;
                if (!agent.isOnNavMesh && NavMesh.SamplePosition(feet, out var ground, 1.2f, agent.areaMask))
                    worker.Warp(ground.position);
                if (!agent.isOnNavMesh) return;
                if (worker.IsMoving && agent.hasPath && agent.velocity.sqrMagnitude > .04f &&
                    Mathf.Abs(Vector3.Dot(worker.CurrentDestination - vehiclePosition, side)) >= 2.2f)
                    return;
                float preferredSide = Vector3.Dot(feet - vehiclePosition, side) < 0f ? -1f : 1f;
                foreach (float along in new[] { 0f, 2f, -2f, 4f, 6f })
                foreach (float direction in new[] { preferredSide, -preferredSide })
                {
                    var safePoint = feet + direction * side * 2.8f + along * travel;
                    if (!NavMesh.SamplePosition(safePoint, out var space, .95f, agent.areaMask) ||
                        Mathf.Abs(Vector3.Dot(space.position - vehiclePosition, side)) < 2.2f ||
                        !worker.CanGetTo(space.position)) continue;
                    worker.SetDestination(space.position);
                    string name = DispatchNative.ReadString(employee, "FullName", "Warehouse worker");
                    Logger.Msg($"{name} is clearing the driveway for the van.");
                    return;
                }
            }

            private void ReleaseDockControls()
            {
                if (!_controlsOverridden) return;
                if (Car != null)
                {
                    DispatchNative.SetMember(Car, "throttleOverride", 0f);
                    DispatchNative.SetMember(Car, "steerOverride", 0f);
                    DispatchNative.SetMember(Car, "handbrakeOverride", false);
                    DispatchNative.SetMember(Car, "overrideControls", false);
                }
                _controlsOverridden = false;
            }

            private bool Arrive()
            {
                ReleaseDockControls();
                bool traversedYard = _loadingYardTarget.HasValue;
                _loadingYardTarget = null;
                _warehouseTurn = null;
                if (_agent != null) DispatchNative.Method(_agent, "StopNavigating", 0)?.Invoke(_agent, null);
                RestoreRoadFlags();
                DispatchNative.Method(Car, "StopVehicle", 0)?.Invoke(Car, null);
                if (_destination.HasValue || traversedYard)
                    Logger.Msg($"Delivery vehicle reached {Car.transform.position:F1}.");
                _arrived = true;
                _parkedAt = Car.transform.position;
                _lastWalk = float.NegativeInfinity;
                return true;
            }

            private void RestoreRoadFlags()
            {
                if (_originalUseRoads is not bool useRoads) return;
                if (_agent != null && GameBridge.GetMember(_agent, "Flags") is { } flags)
                    DispatchNative.SetMember(flags, "UseRoads", useRoads);
                _originalUseRoads = null;
            }

            private Vector3? FindAlternateStop(Vector3 location, Vector3 vehiclePosition)
            {
                bool CanPark(Vector3 road) =>
                    _failedDealerParking.All(failed => FlatDistanceSquared(road, failed) > 5f * 5f) &&
                    (road - vehiclePosition).sqrMagnitude > RoadArrivalDistance * RoadArrivalDistance &&
                    CanWalkFromParking(road, location);

                foreach (var road in DispatchNative.NearbyRoads(location))
                    if (CanPark(road)) return road;

                foreach (float radius in new[] { 15f, 35f, 55f })
                {
                    for (int index = 0; index < 8; index++)
                    {
                        var offset = Quaternion.Euler(0f, index * 45f, 0f) * Vector3.forward * radius;
                        var road = DispatchNative.RoadPoint(location + offset);
                        if (CanPark(road)) return road;
                    }
                }
                return null;
            }

            private bool CanWalkFromParking(Vector3 parking, Vector3 location)
                => FindWalkableExit(parking, location) != null;

            private Vector3? FindWalkableExit(Vector3 parking, Vector3 location, Vector3? exit = null)
            {
                if ((parking - location).sqrMagnitude > MaxWalkFromParking * MaxWalkFromParking) return null;
                int areaMask = _courier.Agent?.areaMask ?? NavMesh.AllAreas;
                if (!NavMesh.SamplePosition(location, out var entrance, 3f, areaMask)) return null;
                var path = new NavMeshPath();
                for (int index = 0; index < 8; index++)
                {
                    // Roads and driveways can have separate navigation polygons on each side.
                    var side = parking + Quaternion.Euler(0f, index * 45f, 0f) * Vector3.forward * 3f;
                    if (NavMesh.SamplePosition(side, out var roadside, 2.5f, areaMask) &&
                        (!exit.HasValue || WithinReach(exit.Value, roadside.position, null, 5f)) &&
                        NavMesh.CalculatePath(roadside.position, entrance.position, areaMask, path) &&
                        path.status == NavMeshPathStatus.PathComplete) return roadside.position;
                }
                return null;
            }

            internal bool ReachLoadingSpot(DispatchNative.Stop stop, DispatchSaveData.DeliveryDriver driver)
            {
                if (stop.IsBlocked(driver.VehicleId))
                {
                    if (_destination.HasValue || _controlsOverridden) Stop();
                    ResetDestination();
                    driver.LastUpdate = $"Waiting for {stop.Name} to clear.";
                    return false;
                }
                // DynamicOccupant can register a bumper while the van is still
                // moving. Finish the current approach and let ParkAt align it.
                // An idle van already at its dock needs no second parking pass.
                bool approaching = _garageBay == stop.Id || _loadingYardTarget.HasValue || (!_arrived && _destination.HasValue);
                if (!approaching && stop.HasVehicle(driver.VehicleId))
                {
                    if (_controlsOverridden) Arrive();
                    LeaveVehicle(driver);
                    return true;
                }
                Vector3 parking = stop.Marker.position;
                if (BunkerProperty.Garage is { } garage && BunkerProperty.IsBunker(stop.Property) &&
                    garage.Site.IsGarageFloor(parking))
                {
                    if (!ReachGarageBay(garage, stop, driver)) return false;
                    return ParkAt(stop, driver);
                }
                bool warehouse = IsWarehouse(stop);
                if (_approachedDock != stop.Id)
                {
                    Vector3 carPosition = Car.transform.position;
                    if (warehouse && IsInsideWarehouseYard(carPosition, parking))
                    {
                        if (!EnterAssignedVehicle(driver, false)) return false;
                        if (_agent != null) DispatchNative.Method(_agent, "StopNavigating", 0)?.Invoke(_agent, null);
                        ResetDestination();
                        _approachedDock = stop.Id;
                        TryEnterWarehouse(carPosition, parking);
                        return false;
                    }
                    var entry = warehouse ? WarehouseRoadApproach : stop.ArrivalPoint;
                    if (_dockApproaches == null)
                    {
                        _dockApproaches = new Queue<Vector3>();
                        var roads = new List<Vector3>();
                        if (warehouse) roads.Add(entry);
                        // Use marked road segments for the trip to the property's entrance.
                        // The closest general graph point can be across a fence or on a separate lot.
                        foreach (var road in DispatchNative.NearbyRoads(entry).Append(DispatchNative.RoadPoint(entry)))
                        {
                            if ((road - parking).sqrMagnitude <= 55f * 55f &&
                                !roads.Any(other => (other - road).sqrMagnitude < 3f * 3f)) roads.Add(road);
                        }
                        foreach (var road in roads) _dockApproaches.Enqueue(road);
                        if (_dockApproaches.Count > 0) _alternateStop = _dockApproaches.Dequeue();
                    }
                    Vector3 approach = _alternateStop ?? entry;
                    float approachDistance = warehouse ? 2.8f : 18f;
                    bool readyForGate = warehouse && FlatDistanceSquared(carPosition, WarehouseRoadApproach) <= 4.2f * 4.2f &&
                        Mathf.Abs(Vector3.Dot(Car.transform.forward, WarehouseNorth)) >= .72f &&
                        GameBridge.GetMember(_employee, "IsInVehicle") is true;
                    if (!readyForGate && (_destination.HasValue || (carPosition - approach).sqrMagnitude > approachDistance * approachDistance) &&
                        !GoTo(entry, driver, dockApproach: true, warehouse: warehouse))
                        return false;
                    if (readyForGate && _agent != null)
                        DispatchNative.Method(_agent, "StopNavigating", 0)?.Invoke(_agent, null);
                    ResetDestination();
                    _approachedDock = stop.Id;
                    if (warehouse && (Car.transform.position - parking).sqrMagnitude > 3.5f * 3.5f &&
                        GameBridge.GetMember(_employee, "IsInVehicle") is true)
                        TryEnterWarehouse(Car.transform.position, parking);
                }
                if (!GoTo(parking, driver, loadingSpot: true, warehouse: warehouse)) return false;
                if ((Car.transform.position - parking).sqrMagnitude > 3.5f * 3.5f)
                {
                    ResetDestination();
                    return false;
                }
                return ParkAt(stop, driver);
            }

            private bool ParkAt(DispatchNative.Stop stop, DispatchSaveData.DeliveryDriver driver)
            {
                if (VehicleRegistry.GetByGUID(driver.VehicleId) is not { } vehicle) return false;
                if (stop.ParkedVehicle != driver.VehicleId)
                    vehicle.Park(stop.Parking, true);
                LeaveVehicle(driver);
                DispatchNative.Method(stop.Native, "RefreshOccupant", 0)?.Invoke(stop.Native, null);
                driver.LastUpdate = $"Parking at {stop.Name}.";
                return stop.HasVehicle(driver.VehicleId);
            }

            private static bool IsWarehouse(DispatchNative.Stop stop) =>
                string.Equals(stop.Property.PropertyCode, "dockswarehouse", StringComparison.OrdinalIgnoreCase);

            private bool LeaveVehicle(DispatchSaveData.DeliveryDriver driver)
            {
                if (GameBridge.GetMember(_employee, "IsInVehicle") is not true) return false;
                DispatchNative.Method(_employee, "ExitVehicle", 0)?.Invoke(_employee, null);
                _courier.AllowPropertyNavigation();
                driver.LastUpdate = "Parked. Heading in on foot.";
                return true;
            }

            private void RestoreWalking(Vector3 destination)
            {
                Vector3 feet = _courier.FootPosition;
                if ((feet - _parkedAt).sqrMagnitude > 6f * 6f || _courier.Agent is not { } agent) return;
                if (!agent.enabled) agent.enabled = true;
                if (agent.isOnNavMesh && NavMesh.SamplePosition(destination, out var walkable, 3f, agent.areaMask) &&
                    _courier.CanGetTo(walkable.position)) return;
                // The native exit can put an NPC on a disconnected road polygon.
                // Reattach beside the van before starting the normal walk to the entrance.
                if (FindWalkableExit(_parkedAt, destination, feet) is { } exit) _courier.Warp(exit);
            }

            private bool WalkTo(DispatchSaveData.DeliveryDriver driver, Vector3 point, Transform? target,
                string onFoot, string noPath, Vector3[]? accessPoints = null)
            {
                Vector3 feet = _courier.FootPosition;
                bool reached = accessPoints?.Any(access => WithinReach(feet, access, target, 1.15f)) == true ||
                    WithinReach(feet, point, target);
                if (reached)
                {
                    if (_courier.IsMoving) _courier.Stop();
                    if (target != null) _courier.FacePoint(point);
                    return true;
                }

                float now = Time.unscaledTime;
                if (now < _lastWalk + 3f) return false;
                _lastWalk = now;
                var agent = _courier.Agent;
                if (agent != null && agent.enabled && agent.isOnNavMesh &&
                    ApproachPoint(point, target, agent.areaMask, accessPoints) is { } approach)
                {
                    if (!_courier.IsMoving || (_courier.CurrentDestination - approach).sqrMagnitude > .25f)
                        _courier.SetDestination(approach);
                    driver.LastUpdate = onFoot;
                }
                else driver.LastUpdate = noPath;
                return false;
            }

            private Vector3? ApproachPoint(Vector3 point, Transform? target, int areaMask, Vector3[]? accessPoints) =>
                _courier.ApproachPoint(point, target, areaMask, accessPoints);

            private static bool WithinReach(Vector3 from, Vector3 to, Transform? target, float reach = 2.15f) =>
                DispatchNative.Courier.WithinReach(from, to, target, reach);

            internal void Stop()
            {
                EndDealerMeeting();
                _dealerRoadTarget = null;
                _keepGateOpenUntil = 0f;
                ReleaseDockControls();
                if (_agent != null) DispatchNative.Method(_agent, "StopNavigating", 0)?.Invoke(_agent, null);
                RestoreRoadFlags();
                if (BunkerProperty.Garage is { } garage)
                {
                    garage.Lift.Release(Car);
                    ClearGarageManeuver();
                    if (garage.Lift.DeferExit(Car, ExitAssignedVehicle)) return;
                }
                ExitAssignedVehicle();
            }

            private void ExitAssignedVehicle()
            {
                if (_employee != null && GameBridge.GetMember(_employee, "IsInVehicle") is true)
                    DispatchNative.Method(_employee, "ExitVehicle", 0)?.Invoke(_employee, null);
                if (Car != null) DispatchNative.Method(Car, "StopVehicle", 0)?.Invoke(Car, null);
            }
        }
    }
}
