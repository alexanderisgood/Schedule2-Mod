using System;
using System.Collections.Generic;
using S1API.Logging;
using Schedule2.Core.Logistics;
using Schedule2.Logistics;
using Schedule2.Products;
using UnityEngine;
using UnityEngine.AI;

namespace Schedule2.Properties
{
    // Only the host steers NPCs. Retarget the game's WaitOutside behaviour so it
    // can still yield normally when a new job, dialogue or transfer starts.
    internal sealed class BunkerIdleCrew
    {
        private static readonly Log Logger = new("Schedule2.BunkerCrew");
        private readonly BunkerSite _site;
        private readonly object _property;
        private readonly Transform?[] _anchors;
        private readonly List<Component> _roster = new();
        private readonly Entry?[] _entries = new Entry?[BunkerLayout.Employees];
        private int _cursor;
        private float _next;
        private bool _warned;

        private sealed class Entry
        {
            internal readonly Component Worker;
            internal readonly bool Manager;
            internal DispatchNative.Courier? Walker;
            internal Vector3? Home;
            internal bool Placed, Waiting;
            internal float Retry, NextPlacement;
            internal Entry(Component worker)
            {
                Worker = worker;
                Manager = ManagerService.IsManager(worker);
            }
        }

        internal BunkerIdleCrew(BunkerSite site, object property, Transform?[] anchors)
        {
            _site = site;
            _property = property;
            _anchors = anchors;
        }

        internal void Tick()
        {
            try
            {
                if (_cursor >= _roster.Count)
                {
                    if (Time.unscaledTime < _next) return;
                    _next = Time.unscaledTime + 1.25f;
                    _cursor = 0;
                    _roster.Clear();
                    foreach (var employee in DispatchNative.Members(_property, "Employees"))
                        if (employee is Component worker && worker != null) _roster.Add(worker);
                    for (int i = 0; i < _entries.Length; ++i)
                        if (_entries[i] is { } prior && (prior.Worker == null || !_roster.Contains(prior.Worker)))
                            _entries[i] = null;
                }
                // Budget the work across several refreshes in a fully staffed bunker.
                for (int n = 0; n < 5 && _cursor < _roster.Count; n++) Update(_roster[_cursor++]);
            }
            catch (Exception error)
            {
                if (!_warned) Logger.Warning("Checking crew lockers. " + error.GetBaseException().Message);
                _warned = true;
            }
        }

        private void Update(Component worker)
        {
            if (worker == null || GameBridge.GetMember(worker, "Fired") is true ||
                GameBridge.GetMember(worker, "AssignedProperty") is not { } property ||
                DispatchNative.ReadString(property, "PropertyCode") != BunkerProperty.Code ||
                GameBridge.GetMember(worker, "EmployeeIndex") is not int slot || (uint)slot >= _anchors.Length ||
                _anchors[slot] is not { } anchor || anchor == null) return;
            var entry = _entries[slot];
            if (entry == null || entry.Worker != worker) entry = _entries[slot] = new Entry(worker);
            var idle = GameBridge.GetMember(worker, "WaitOutside");
            if (idle == null && !entry.Manager) return;
            var home = DispatchNative.Method(worker, "GetHome", 0)?.Invoke(worker, null) as Component;
            Vector3? locker = home != null && _site.ContainsInterior(home.transform.position)
                ? home.transform.position : null;
            bool changed = !entry.Placed || entry.Home != locker;
            if (changed)
            {
                if (entry.Home == locker && Time.unscaledTime < entry.NextPlacement) return;
                int level = BunkerLayout.WaitingLevel(slot, entry.Manager,
                    locker.HasValue ? _site.InteriorOffset(locker.Value).y : null);
                entry.Home = locker;
                entry.Placed = Place(anchor, slot, level, locker, entry.Manager);
                entry.NextPlacement = Time.unscaledTime + 4f;
                if (!entry.Placed) return;
                entry.Retry = 0;
            }

            // Loaded employees may hold an old reference to the template's street
            // marker even after EmployeeIdlePoints has been expanded by S1API.
            if (idle != null && GameBridge.GetMember(idle, "IdlePoint") as Transform != anchor)
            {
                if (!DispatchNative.SetMember(idle, "IdlePoint", anchor)) return;
                changed = true;
            }
            // Managers skip the native Handler work loop, which normally starts WaitOutside.
            bool waiting = entry.Manager || idle != null && GameBridge.GetMember(idle, "Active") is true;
            bool start = waiting && !entry.Waiting;
            entry.Waiting = waiting;
            if (!waiting || !worker.gameObject.activeInHierarchy || Time.unscaledTime < entry.Retry) return;
            string id = DispatchNative.ReadString(worker, "ID");
            if (LabStations.OnTrip(id) || DispatchSaveData.Drivers?.Exists(d => d.Id == id && d.Job != null) == true)
                return;

            var walker = entry.Walker ??= new DispatchNative.Courier(worker);
            if ((walker.FootPosition - anchor.position).sqrMagnitude < 1f) return;
            if (!changed && !start && walker.IsMoving &&
                (walker.CurrentDestination - anchor.position).sqrMagnitude < .6f) return;
            entry.Retry = Time.unscaledTime + 3f;
            walker.AllowPropertyNavigation();
            // The surface has no walkable link to the bunker. Recover a stranded
            // idle employee with the game's replicated Warp. Otherwise use the stairs.
            if (!_site.ContainsInterior(walker.FootPosition) || !walker.CanGetTo(anchor.position))
            {
                walker.Stop();
                walker.Warp(anchor.position);
            }
            else walker.SetDestination(anchor.position);
        }

        private bool Place(Transform anchor, int slot, int level, Vector3? locker, bool manager)
        {
            float height = level * BunkerLayout.Rise;
            bool Try(Vector3 local, float yaw)
            {
                var requested = _site.At(new Vector3(local.x, height, local.z));
                if (!NavMesh.SamplePosition(requested, out var floor, .55f, NavMesh.AllAreas) ||
                    Mathf.Abs(floor.position.y - requested.y) > .30f) return false;
                if (BunkerLayout.CanBuild(level, local.x, local.z) &&
                    Physics.CheckCapsule(floor.position + Vector3.up * .4f,
                        floor.position + Vector3.up * 1.45f, .32f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
                for (int i = 0; i < _anchors.Length; i++)
                    if (i != slot && _entries[i]?.Placed == true && _anchors[i] is { } other && other != null &&
                        (other.position - floor.position).sqrMagnitude < .85f * .85f) return false;
                anchor.SetPositionAndRotation(floor.position, _site.Facing * Quaternion.Euler(0, yaw, 0));
                return true;
            }

            if (manager && !locker.HasValue &&
                Try(new Vector3(BunkerLayout.ManagerX, height, BunkerLayout.ManagerZ), -90f)) return true;

            // Prefer a dedicated hall spot on the correct deck. If the whole crew
            // shares a floor, also sample clear walkable space around their lockers.
            for (int i = 0; i < BunkerLayout.Employees; i++)
            {
                var p = BunkerLayout.IdlePoint((slot + i) % BunkerLayout.Employees);
                if (p.Level == level && Try(new Vector3(p.X, height, p.Z), p.Yaw)) return true;
            }
            if (locker.HasValue)
            {
                var center = _site.InteriorOffset(locker.Value);
                for (int i = 0; i < 24; i++)
                {
                    float angle = (i % 8) * 45f;
                    var candidate = center + Quaternion.Euler(0, angle, 0) * Vector3.forward * (1.25f + i / 8);
                    if (!BunkerLayout.CanBuild(level, candidate.x, candidate.z)) continue;
                    if (Try(candidate, angle + 180)) return true;
                }
            }
            // A bank of lockers can exhaust every local candidate. Try a few
            // other walkable spaces on that same deck, outside the circulation lanes.
            for (int i = 0; i < 40; i++)
            {
                int k = (slot + i) % 40;
                int side = (k & 1) == 0 ? -1 : 1;
                float x = side * (4.5f + (k / 2 % 5) * 1.75f);
                float z = -9f + k / 10 * 2.75f;
                if (Try(new Vector3(x, height, z), -side * 90f)) return true;
            }
            return false;
        }
    }
}
