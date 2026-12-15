using System;
using System.Linq;
using HarmonyLib;
using S1API.Entities;
using Schedule2.Core.Logistics;
using Schedule2.Properties;
using UnityEngine;
using static Schedule2.Logistics.DispatchNative;

namespace Schedule2.Logistics
{
    internal static partial class ManagerService
    {
        private const string HomeType = "ScheduleOne.Employees.EmployeeHome";

        private static string MeetingPlace(string code) =>
            code == ManagerOrder.Bunker ? "by the B1 lift" : "at the warehouse entrance";

        private static bool MeetingPoint(string code, object building, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;
            if (code == ManagerOrder.Bunker)
            {
                if (BunkerProperty.ReadySite is not { } site) return false;
                position = site.At(new Vector3(BunkerLayout.ManagerX, BunkerLayout.Rise * 2f, BunkerLayout.ManagerZ));
                rotation = site.Facing * Quaternion.Euler(0, -90, 0);
                return true;
            }
            var entrance = GameBridge.GetMember(building, "NPCSpawnPoint") as Transform;
            if (entrance == null)
                entrance = Members(building, "EmployeeIdlePoints").OfType<Transform>().FirstOrDefault(t => t != null);
            if (entrance == null) return false;
            position = entrance.position;
            rotation = entrance.rotation;
            return true;
        }

        private static Component? CurrentManager(string code, string id)
        {
            if (!DispatchModule.Ready || !GameBridge.IsHost || ManagerSaveData.Orders == null ||
                Worker(Owned(code)) is not Component worker || worker == null || ReadString(worker, "ID") != id ||
                GameBridge.GetMember(worker, "AssignedProperty") is not { } building ||
                !string.Equals(ReadString(building, "PropertyCode"), code, StringComparison.OrdinalIgnoreCase))
                return null;
            return worker;
        }

        internal static Component? Home(object worker) =>
            Method(worker, "GetHome", 0)?.Invoke(worker, null) as Component;

        internal static string Floor(string code, Component item)
        {
            if (code != ManagerOrder.Bunker || BunkerProperty.ReadySite is not { } site ||
                !site.ContainsInterior(item.transform.position)) return "";
            int level = BunkerLayout.LockerLevel(site.InteriorOffset(item.transform.position).y, -1);
            return level < 0 ? "" : $"B{3 - level} · ";
        }

        // Recover an existing hire in place. Keep the employee ID, wages and orders.
        internal static string CallManager(string code, string id)
        {
            var worker = CurrentManager(code, id);
            if (worker == null || GameBridge.GetMember(worker, "AssignedProperty") is not { } building ||
                !MeetingPoint(code, building, out var position, out var rotation))
                return "Manager or meeting point unavailable.";
            if (Home(worker) != null) return "Manager already has a locker.";
            var walker = new Courier(worker);
            walker.AllowPropertyNavigation();
            walker.Stop();
            walker.Warp(position);
            worker.transform.rotation = rotation;
            Method(worker, "SetVisible", 2)?.Invoke(worker, new object[] { true, true });
            Method(worker, "ShowWorldSpaceDialogue", 2)?.Invoke(worker, new object[] { "I'm your Manager.", 5f });
            return $"Meet your Manager {MeetingPlace(code)}.";
        }

        // Use the same home validator as the clipboard, then check occupancy again
        // when the player clicks. A locker may have changed hands since opening the list.
        private static bool FreeLocker(Component item, string code)
        {
            if (item == null || !item.gameObject.activeInHierarchy ||
                GameBridge.GetMember(item, "IsDestroyed") is true || GameBridge.GetMember(item, "isGhost") is true ||
                GameBridge.GetMember(item, "ParentProperty") is not { } building ||
                !string.Equals(ReadString(building, "PropertyCode"), code, StringComparison.OrdinalIgnoreCase) ||
                GameBridge.GetMember(item, "ItemInstance") is not { } definition ||
                ReadString(definition, "ID").IndexOf("locker", StringComparison.OrdinalIgnoreCase) < 0) return false;
            var home = GameBridge.Hierarchy(item.transform).Select(t => GameBridge.GetNativeComponent(t.gameObject, HomeType))
                .OfType<Component>().FirstOrDefault(h => h != null);
            if (home == null || GameBridge.GetMember(home, "AssignedEmployee") != null) return false;
            return GameBridge.GetGameType(HomeType) is { } type &&
                AccessTools.Method(type, "IsBuildableEntityAValidEmployeeHome") is { } validate &&
                validate.Invoke(null, new object?[] { item, null }) is true;
        }

        internal static (Component Item, string Label)[] FreeLockers(string code, string id, Vector3? viewer = null)
        {
            var worker = CurrentManager(code, id);
            if (worker == null || Home(worker) != null) return Array.Empty<(Component, string)>();
            var here = viewer ?? Player.Local?.Position ?? worker.transform.position;
            return Members(Native(Owned(code)), "BuildableItems").OfType<Component>()
                .Where(item => FreeLocker(item, code))
                .OrderBy(item => (item.transform.position - here).sqrMagnitude)
                .Select((item, index) =>
                {
                    string name = Method(item, "GetManagementName", 0)?.Invoke(item, null) as string ?? "";
                    if (string.IsNullOrWhiteSpace(name)) name = $"Locker {index + 1}";
                    return (item, $"{Floor(code, item)}{name} · {Vector3.Distance(here, item.transform.position):0.0} m");
                }).ToArray();
        }

        internal static string AssignLocker(string code, string id, Component item)
        {
            var worker = CurrentManager(code, id);
            if (worker == null || item == null ||
                !Members(Native(Owned(code)), "BuildableItems").OfType<Component>().Any(other => other == item) ||
                !FreeLocker(item, code)) return "Manager or locker no longer available.";
            var packager = Cast(worker, GameBridge.GetGameType("ScheduleOne.Employees.Packager")) ?? worker;
            var config = GameBridge.GetMember(packager, "configuration") ?? GameBridge.GetMember(packager, "Configuration");
            config = Cast(config, GameBridge.GetGameType("ScheduleOne.Management.PackagerConfiguration")) ?? config;
            if (config == null || GameBridge.GetMember(config, "Home") is not { } field ||
                Method(field, "SetObject", 2) is not { } assign) return "Locker setup unavailable. Try the clipboard.";
            if (Home(worker) != null || GameBridge.GetMember(field, "SelectedObject") != null)
                return "Use the clipboard to change an assigned locker.";
            // This triggers HomeChanged and the native save and replication path.
            assign.Invoke(field, new object[] { item, true });
            return Home(worker) != null && GameBridge.GetMember(field, "SelectedObject") as Component == item
                ? "Locker assigned. Daily wage is $1,500." : "Check the Manager's locker status.";
        }
    }
}
