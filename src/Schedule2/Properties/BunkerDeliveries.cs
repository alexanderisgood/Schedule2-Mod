using System;
using System.Linq;
using HarmonyLib;
using S1API.Deliveries;
using S1API.Logging;
using Schedule2.Core.Logistics;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Properties
{
    internal static class BunkerDeliveries
    {
        private static readonly Log Logger = new("Schedule2.BunkerOrders");
        private static int _first = -1, _count;
        private static float _inspectAt = float.PositiveInfinity;
        private static bool _warned;
        private static float _expires;
        private static int _cachedFrom, _cachedBay;

        internal static void Register(HarmonyLib.Harmony harmony)
        {
            // MapExpansions appends the motor pool to the Barn's array. Never renumber
            // the actual array: GUID leases, existing orders and driver saves refer to it.
            void Hook(string type, string name, string method, bool after = false)
            {
                if (GameBridge.GetGameType("ScheduleOne." + type) is not { } owner ||
                    AccessTools.Method(owner, name) is not { } target) return;
                try
                {
                    var hook = new HarmonyMethod(typeof(BunkerDeliveries), method);
                    if (after) harmony.Patch(target, postfix: hook);
                    else harmony.Patch(target, prefix: hook);
                }
                catch (Exception e) { Logger.Warning($"Bunker delivery hook {name} failed. {e.GetBaseException().Message}"); }
            }
            const string shop = "UI.Phone.Delivery.DeliveryShop";
            Hook(shop, "RefreshLoadingDockUI", nameof(LabelBays), after: true);
            Hook(shop, "CanOrder", nameof(CheckOrder), after: true);
            Hook(shop, "SubmitOrder", nameof(RouteOrder));
            Hook("Delivery.DeliveryManager", "IsLoadingBayFree", nameof(CheckAvailability));
            Hook("Delivery.DeliveryManager", "SendDelivery", nameof(Sending));
            Hook("Delivery.DeliveryVehicle", "Activate", nameof(Arriving));
            DeliveryRegistry.Created += Changed;
            DeliveryRegistry.StatusChanged += (order, _, _) => Changed(order);
        }

        internal static void Configure(int first, int count)
        {
            _expires = 0f;
            _first = first;
            _count = count;
            _warned = false;
            _inspectAt = first < 0 ? float.PositiveInfinity : 0f;
        }

        private static void Changed(Delivery order)
        {
            if (order.DestinationCode != BunkerProperty.Code) return;
            _expires = 0;
            _inspectAt = Time.unscaledTime + .4f;
        }

        private static bool IsBunker(object? property) => property != null &&
            DispatchNative.ReadString(property, "PropertyCode") == BunkerProperty.Code;

        private static bool IsOrder(object? order) => order != null &&
            DispatchNative.ReadString(order, "DestinationCode") == BunkerProperty.Code;

        private static bool IsBay(int index) => MotorPoolOrders.IsBay(index, _first, _count);

        private static int Resolve(int index, bool preview = false)
        {
            if (IsBay(index)) return index;
            if (_count != GarageLayout.BayCount) return -1;
            if (preview && _cachedFrom == index && Time.unscaledTime < _expires) return _cachedBay;
            try
            {
                int bay = FreeBay(index);
                _cachedFrom = index;
                _cachedBay = bay;
                _expires = Time.unscaledTime + .4f;
                return bay;
            }
            catch (Exception e)
            {
                if (!_warned) Logger.Warning("No reachable motor pool dock. " + e.GetBaseException().Message);
                _warned = true;
                return -1;
            }
        }

        private static int FreeBay(int index)
        {
            var orders = DeliveryRegistry.GetAll();
            var bays = DispatchNative.LoadingStops(bunkerOnly: true).ToArray();
            return MotorPoolOrders.Resolve(index, _first, _count, i =>
            {
                var stop = bays.FirstOrDefault(bay => bay.BayNumber == i - _first + 1);
                return stop != null && !stop.Dock.IsInUse && !stop.IsBlocked("") &&
                    !orders.Any(o => o.DestinationCode == BunkerProperty.Code && o.LoadingDockIndex == i &&
                        o.Status != DeliveryStatus.Completed) &&
                    DispatchSaveData.Drivers?.Any(d => d.Job != null &&
                        (d.Job.PickupId == stop.Id || d.Job.DestinationId == stop.Id)) != true;
            });
        }

        private static void LabelBays(object __instance)
        {
            if (!IsBunker(GameBridge.GetMember(__instance, "destinationProperty")) ||
                GameBridge.GetMember(__instance, "LoadingDockDropdown") is not { } dropdown) return;
            int index = 0;
            foreach (var option in DispatchNative.Members(dropdown, "options"))
            {
                int bay = Resolve(index, preview: true);
                var text = IsBay(index) ? BunkerSigns.BayName(index - _first + 1) :
                    bay >= 0 ? $"Auto · Bay {bay - _first + 1:00}" : "No free motor pool bay";
                DispatchNative.SetMember(option, "text", text);
                index++;
            }
            DispatchNative.Method(dropdown, "RefreshShownValue", 0)?.Invoke(dropdown, null);
        }

        private static bool CheckAvailability(object __0, ref int __1, ref bool __result)
        {
            // Only inherited slots need translating. The game's own checks still apply to real bays.
            if (!IsBunker(__0) || IsBay(__1)) return true;
            int bay = Resolve(__1, preview: true);
            if (bay >= 0) __1 = bay;
            else __result = false;
            return bay >= 0;
        }

        private static bool Destination(object shop) => IsBunker(GameBridge.GetMember(shop, "destinationProperty"));

        private static void CheckOrder(object __instance, ref bool __result, ref string __0)
        {
            if (!__result || !Destination(__instance)) return;
            if (GameBridge.GetMember(__instance, "loadingDockIndex") is int index && Resolve(index, preview: true) >= 0) return;
            __result = false;
            __0 = "No free motor pool bay";
        }

        private static bool RouteOrder(object __instance)
        {
            if (!Destination(__instance)) return true;
            if (GameBridge.GetMember(__instance, "loadingDockIndex") is not int chosen) return false;
            int bay = Resolve(chosen);
            return bay >= 0 && (bay == chosen || DispatchNative.SetMember(__instance, "loadingDockIndex", bay));
        }

        private static void Sending(object __0) => Redirect(__0);

        private static void Arriving(object __0)
        {
            if (!IsOrder(__0)) return;
            Redirect(__0);
            _inspectAt = Time.unscaledTime + .4f;
        }

        private static void Redirect(object order)
        {
            if (!IsOrder(order) || GameBridge.GetMember(order, "LoadingDockIndex") is not int index ||
                IsBay(index) || GameBridge.GetMember(order, "ActiveVehicle") is Component existing && existing != null) return;
            int bay = Resolve(index);
            if (bay >= 0) DispatchNative.SetMember(order, "LoadingDockIndex", bay);
        }

        // On load and delivery events only. Recover the original paid van in place,
        // without replaying the order, charging money or recreating its contents.
        internal static void Tick()
        {
            if (Time.unscaledTime < _inspectAt || !GameBridge.IsHost || _count != GarageLayout.BayCount) return;
            _inspectAt = float.PositiveInfinity;
            try
            {
                foreach (var order in DeliveryRegistry.GetAll())
                {
                    if (order.DestinationCode != BunkerProperty.Code || order.Status == DeliveryStatus.Completed ||
                        GameBridge.GetMember(order, "NativeDelivery") is not { } native) continue;
                    if (order.Status != DeliveryStatus.Arrived)
                    {
                        Redirect(native);
                        if (!IsBay(order.LoadingDockIndex)) Retry();
                        continue;
                    }
                    if (order.ActiveVehicle is not { } vehicle ||
                        GameBridge.GetMember(vehicle, "S1LandVehicle") is not Component car || car == null)
                    { Retry(); continue; }
                    int index = Resolve(order.LoadingDockIndex);
                    var stop = DispatchNative.LoadingStops(bunkerOnly: true)
                        .FirstOrDefault(dock => dock.BayNumber == index - _first + 1);
                    if (index < 0 || stop == null || stop.IsBlocked(DispatchNative.ReadString(car, "GUID")))
                    { Retry(); continue; }
                    bool moved = index != order.LoadingDockIndex;
                    var original = moved && order.LoadingDockIndex >= 0 && order.LoadingDockIndex < _first
                        ? GameBridge.GetMember(native, "LoadingDock") : null;
                    bool needsAlignment = moved || (car.transform.position - stop.Marker.position).sqrMagnitude > 4.5f * 4.5f;
                    if (needsAlignment) vehicle.AlignTo(stop.Marker, stop.Parking.Alignment, true);
                    // The network transform can settle on a later frame. Reserve the
                    // destination now so retries don't pick a new bay for the same van.
                    if (moved)
                    {
                        if (!DispatchNative.SetMember(native, "LoadingDockIndex", index)) { Retry(); continue; }
                        DispatchNative.Method(stop.Native, "SetStaticOccupant", 1)?.Invoke(stop.Native, new object[] { car });
                        if (original != null && GameBridge.GetMember(original, "StaticOccupant") is Component old && old == car)
                            DispatchNative.Method(original, "SetStaticOccupant", 1)?.Invoke(original, new object?[] { null });
                    }
                    if (needsAlignment)
                    {
                        if ((car.transform.position - stop.Marker.position).sqrMagnitude > 4.5f * 4.5f)
                        { Retry(); continue; }
                        Logger.Msg($"Recovered a bunker delivery at {stop.BayName}.");
                    }
                }
            }
            catch (Exception error)
            {
                if (!_warned) Logger.Warning("Checking the motor pool order failed. " + error.GetBaseException().Message);
                _warned = true;
                Retry();
            }
        }

        private static void Retry() => _inspectAt = Time.unscaledTime + 5f;
    }
}
