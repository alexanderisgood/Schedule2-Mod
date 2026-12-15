using System;
using System.Collections.Generic;
using S1API.Logging;
using UnityEngine;

namespace Schedule2.Logistics
{
    internal static class HandlerWalking
    {
        private static readonly Log Logger = new("Schedule2.Handlers");
        private static readonly Dictionary<Component, (Component Movement, float Original, float Applied)> Adjusted = new();
        private static bool _warned;

        // Packagers also back the Manager and Delivery Driver roles. Only
        // change a regular Handler's base walking pace, once per worker.
        internal static void Update(Component worker, bool handler)
        {
            if (Adjusted.TryGetValue(worker, out var entry))
            {
                if (handler && entry.Movement != null) return;
                Adjusted.Remove(worker);
                Restore(entry);
            }
            if (!handler) return;
            try
            {
                if (GameBridge.GetMember(worker, "Movement") is not Component movement || movement == null ||
                    GameBridge.GetMember(movement, "WalkSpeed") is not float speed || !(speed > 0)) return;
                float faster = speed * 1.1f;
                if (!float.IsInfinity(faster) && DispatchNative.SetMember(movement, "WalkSpeed", faster))
                    Adjusted[worker] = (movement, speed, faster);
            }
            catch (Exception error) { Warn(error); }
        }

        private static void Restore((Component Movement, float Original, float Applied) entry)
        {
            try
            {
                // Keep a later speed change made by the game or another mod.
                if (entry.Movement != null && GameBridge.GetMember(entry.Movement, "WalkSpeed") is float current &&
                    current == entry.Applied)
                    DispatchNative.SetMember(entry.Movement, "WalkSpeed", entry.Original);
            }
            catch (Exception error) { Warn(error); }
        }

        internal static void Clear()
        {
            foreach (var entry in Adjusted.Values) Restore(entry);
            Adjusted.Clear();
            _warned = false;
        }

        private static void Warn(Exception error)
        {
            if (_warned) return;
            _warned = true;
            Logger.Warning($"Handler walk speed unavailable. {error.GetBaseException().Message}");
        }
    }
}
