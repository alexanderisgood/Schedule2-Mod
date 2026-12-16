using System;
using System.Collections.Generic;
using S1API.Logging;
using Schedule2.Core.Logistics;
using UnityEngine;

namespace Schedule2.Logistics
{
    internal static class EmployeeWalking
    {
        private static readonly Log Logger = new("Schedule2.Employees");
        private static readonly Dictionary<Component, EmployeeWalkSpeed> Adjusted = new();
        private static readonly HashSet<Component> Pending = new();
        private static bool _warned;

        // The host steers all employees. Load and hire can report the same
        // movement component, even through different employee wrappers.
        internal static void Register(object? employee)
        {
            if (!DispatchModule.Ready || !GameBridge.IsHost || employee is not Component worker || worker == null) return;
            if (!TryApply(worker)) Pending.Add(worker);
        }

        // Some newly spawned employees get their movement component later.
        // Revisit only those workers, without repeatedly scanning the roster.
        internal static void RetryPending()
        {
            if (Pending.Count != 0 && DispatchModule.Ready && GameBridge.IsHost)
                Pending.RemoveWhere(TryApply);
        }

        private static bool TryApply(Component worker)
        {
            try
            {
                if (worker == null || GameBridge.GetMember(worker, "Fired") is true) return true;
                if (GameBridge.GetMember(worker, "Movement") is not Component movement || movement == null) return false;
                if (GameBridge.GetMember(movement, "WalkSpeed") is not float speed)
                    throw new MissingMemberException("Movement.WalkSpeed");
                // Manny creates a Handler before Dispatch registers a new driver.
                // Reclassify that hire against the original pace, never the bonus.
                bool known = Adjusted.TryGetValue(movement, out var previous);
                if (known && !previous.CanRestore(speed)) return true;
                if (speed == 0f) return false;
                bool handler = DispatchNative.ReadString(worker, "EmployeeType") is ("Handler" or "Packager") &&
                    !ManagerService.IsManager(worker) && !DispatchModule.IsDriver(worker);
                if (!EmployeeWalkSpeed.TryCreate(known ? previous.Original : speed, out var pace, handler) ||
                    speed == pace.Applied) return true;
                if (!DispatchNative.SetMember(movement, "WalkSpeed", pace.Applied))
                    throw new MissingMemberException("Movement.WalkSpeed");
                Adjusted[movement] = pace;
            }
            catch (Exception error) { Warn(error); }
            return true;
        }

        internal static void Clear()
        {
            Pending.Clear();
            foreach (var entry in Adjusted)
            {
                try
                {
                    if (entry.Key != null && GameBridge.GetMember(entry.Key, "WalkSpeed") is float current &&
                        entry.Value.CanRestore(current))
                        DispatchNative.SetMember(entry.Key, "WalkSpeed", entry.Value.Original);
                }
                catch (Exception error) { Warn(error); }
            }
            Adjusted.Clear();
            _warned = false;
        }

        private static void Warn(Exception error)
        {
            if (_warned) return;
            _warned = true;
            Logger.Warning($"Employee walk speed unavailable. {error.GetBaseException().Message}");
        }
    }
}
