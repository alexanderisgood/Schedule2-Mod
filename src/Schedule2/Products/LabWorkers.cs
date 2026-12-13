using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using S1API.GameTime;
using Schedule2.Clinic;
using Schedule2.Core.Clinic;
using Schedule2.Core.Lab;
using Schedule2.Logistics;
using Schedule2.UI;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        private static bool _workersEnabled;
        private static float _nextWorkerTick;
        private static readonly Dictionary<string, Bench> Benches = new();
        private static readonly Dictionary<string, Trip> Trips = new();
        private static readonly Dictionary<string, string> LastServed = new();

        private static void InstallWorkers()
        {
            try
            {
                if (GameBridge.GetGameType(ChemistType) is not { } type ||
                    AccessTools.DeclaredMethod(type, "UpdateBehaviour", Type.EmptyTypes) is not { } method)
                    throw new MissingMethodException(ChemistType, "UpdateBehaviour");
                new HarmonyLib.Harmony("Schedule2.LabWork").Patch(method,
                    prefix: new HarmonyMethod(typeof(LabStations), nameof(AllowNativeJob)));
                _workersEnabled = true;
            }
            catch (Exception e) { Logger.Warning($"Chemist assignments unavailable: {e.GetBaseException().Message}"); }
        }

        // Leave native tasks and wage collection alone whenever the employee
        // isn't actually making a trip. A running batch doesn't need a sitter.
        private static bool AllowNativeJob(object __instance) => Trips.Count == 0 || !GameBridge.IsHost ||
            !Trips.TryGetValue(DispatchNative.ReadString(__instance, "ID"), out var trip) ||
            trip.Worker == null || trip.Worker != __instance as Component;

        private static void ResetWorkers()
        {
            foreach (var t in Trips.Values) t.Stop();
            Trips.Clear();
            Benches.Clear();
            LastServed.Clear();
            _nextWorkerTick = 0;
            ClearStrokes();
        }

        private static void Forget(LabOrder order)
        {
            if (Trips.TryGetValue(order.Chemist, out var t) && t.Job.Order == order) EndTrip(order.Chemist);
            Benches.Remove(order.Id);
            LastServed.Remove(order.Chemist);
        }

        private static void EndTrip(string id)
        {
            if (Trips.TryGetValue(id, out var t))
            {
                Trips.Remove(id);
                LastServed[id] = t.Job.Order.Id;
                t.Stop();
            }
        }

        internal static (string Note, bool Issue)? WorkNote(string id)
        {
            if (Benches.Count == 0) return null;
            var job = Benches.Values.Where(b => b.Order.Chemist == id)
                .OrderByDescending(b => b.Issue).ThenByDescending(b => Trips.TryGetValue(id, out var t) && t.Job == b)
                .FirstOrDefault();
            return job == null ? null : (job.Status, job.Issue);
        }

        internal static string JobNote(LabOrder order) =>
            Benches.TryGetValue(order.Id, out var b) ? b.Status : "Waiting for the next shift";

        private static void TickWorkers(float now)
        {
            UpdateStrokes();
            if (!_workersEnabled || now < _nextWorkerTick || !GameBridge.IsHost || Time.timeScale <= 0 ||
                LabSaveData.Orders is not { Count: > 0 } orders || LabSaveData.Batches == null) return;
            _nextWorkerTick = now + .5f;
            if (TimeManager.SleepInProgress || TimeManager.IsEndOfDay)
            {
                foreach (string active in Trips.Keys.ToArray()) EndTrip(active);
                return;
            }
            var employees = DispatchNative.Employees().ToLookup(e => DispatchNative.ReadString(e, "ID"));
            foreach (var group in orders.ToLookup(o => o.Chemist))
            {
                string id = group.Key;
                try
                {
                    var employee = employees[id].FirstOrDefault();
                    if (employee != null && GameBridge.GetMember(employee, "Fired") is true)
                    {
                        foreach (var job in group) { orders.Remove(job); Forget(job); }
                        continue;
                    }
                    var worker = employee == null ? null : AsChemist(employee);
                    var tasks = group.Select(o => Benches.TryGetValue(o.Id, out var b) ? b :
                        Benches[o.Id] = new Bench(o)).ToList();
                    var wait = worker == null || !worker.gameObject.activeInHierarchy ?
                        ("Waiting for Chemist", false) : WaitReason(worker);
                    if (worker == null || wait.Item1 != null)
                    {
                        EndTrip(id);
                        foreach (var bench in tasks) bench.Report(wait.Item1 ?? "Waiting for Chemist", wait.Item2);
                        continue;
                    }
                    var (used, limit) = NativeSlots(worker);
                    int slots = Math.Clamp(limit - used, 0, tasks.Count);
                    foreach (var excess in tasks.Skip(slots)) excess.Report("Free a station slot on the clipboard.", true);
                    if (Trips.TryGetValue(id, out var trip))
                    {
                        if (trip.Worker != worker || !tasks.Take(slots).Contains(trip.Job) || trip.Advance())
                            EndTrip(id);
                        continue;
                    }
                    // Rotate after each leg pair, including blocked walks. Don't
                    // starve a second machine while a shelf is empty or full.
                    int start = tasks.FindIndex(t => LastServed.TryGetValue(id, out var last) && t.Order.Id == last) + 1;
                    for (int i = 0; i < slots; i++)
                    {
                        var bench = tasks[(start + i) % slots];
                        if (bench.Ready(worker) is not (LabStep.Load or LabStep.Store)) continue;
                        var next = new Trip(worker, bench);
                        Trips[id] = next;
                        if (next.Advance()) EndTrip(id);
                        break;
                    }
                }
                catch (Exception e)
                {
                    EndTrip(id);
                    foreach (var o in group)
                        if (Benches.TryGetValue(o.Id, out var job)) job.Report("Check station and shelf access.", true);
                    ClinicUI.ReportFailure("Running Chemist assignment", e);
                }
            }
        }

        private static (string? Note, bool Issue) WaitReason(Component worker)
        {
            if (DispatchNative.Method(worker, "GetHome", 0)?.Invoke(worker, null) == null)
                return ("Assign a locker on the clipboard.", true);
            if (GameBridge.GetMember(worker, "PaidForToday") is not true)
                return ("Waiting for today's wages.", true);
            if (GameBridge.GetMember(worker, "IsConscious") is false ||
                GameBridge.GetMember(worker, "IsPanicked") is true || GameBridge.GetMember(worker, "IsInVehicle") is true ||
                GameBridge.GetMember(worker, "DialogueHandler") is { } dialogue &&
                GameBridge.GetMember(dialogue, "IsDialogueInProgress") is true ||
                AccessTools.Method(worker.GetType(), "CanWork", Type.EmptyTypes)?.Invoke(worker, null) is not true ||
                AccessTools.Method(worker.GetType(), "IsAnyWorkInProgress", Type.EmptyTypes)?.Invoke(worker, null) is true)
                return ("Waiting for the Chemist to be free.", false);
            return (null, false);
        }

        private sealed partial class Bench
        {
            internal readonly LabOrder Order;
            internal string Status = "";
            internal bool Issue;
            internal Component? Source, Machine, Output;
            internal LabStep Step;
            internal LabBatch? Batch;
            private float _retry, _rescan;
            internal Bench(LabOrder order) { Order = order; }

            internal LabStep Report(string info, bool issue = false)
            {
                Status = (Order.Equipment == PillPress ? "Pill Press" : "Blotter Station") + " · " + info;
                Issue = issue;
                return LabStep.Busy;
            }

            internal void Blocked()
            {
                _retry = Time.time + 8f;
                Report("Clear a path to the station and shelves.", true);
            }

            internal LabStep Ready(Component worker)
            {
                if (Time.time < _retry) return LabStep.Busy;
                var o = Order;
                if (SiteCode(worker, "AssignedProperty") != o.Site) return Report("Property changed. Reassign this job.", true);
                var station = Locate(o.Station);
                Machine = station?.Buildable;
                if (station == null || station.Station.Id != o.Equipment || !station.HasStationItem ||
                    !Placed(Machine, o.Station, o.Site)) return Report("Station missing. Reassign this job.", true);
                var batches = LabSaveData.Batches!;
                batches.TryGetValue(o.Station, out Batch);
                Step = o.Next(Batch, ClinicModule.Now, Reserved(o.Station) || PressLever.Using(station.Target));
                if (Step == LabStep.Busy) return Report("In use by a player.");
                if (Step == LabStep.Manual || Batch == null && FindBatchKey(station, batches) != null)
                    return Report("Collect the existing batch by hand.", true);
                if (Step == LabStep.Running)
                    return Report(ClinicMemory.FormatRemaining(Batch!.ReadyAt - ClinicModule.Now) + " left");
                if ((!Placed(Source, o.Source, o.Site) || !Placed(Output, o.Destination, o.Site)) && Time.time >= _rescan)
                {
                    _rescan = Time.time + 4f;
                    foreach (var (id, rack) in Racks(worker))
                    {
                        if (id == o.Source) Source = rack;
                        if (id == o.Destination) Output = rack;
                    }
                }
                if (!Placed(Output, o.Destination, o.Site) || Step == LabStep.Load && !Placed(Source, o.Source, o.Site))
                    return Report("Shelf missing. Reassign this job.", true);
                if (Step == LabStep.Load && !Input(out _, out _)) return LabStep.Busy;
                if (Step == LabStep.Store && !CanStore(out _, out _, out _)) return LabStep.Busy;
                return Step;
            }
        }

        private sealed class Trip
        {
            internal readonly Component Worker;
            internal readonly Bench Job;
            private readonly DispatchNative.Courier _npc;
            private readonly LabStep _step;
            private readonly LabBatch? _batch;
            private bool _second, _pressing;
            private float _deadline, _retry, _arrived = -1;
            private Vector3? _walking;

            internal Trip(Component worker, Bench job)
            {
                Worker = worker;
                Job = job;
                _step = job.Step;
                _batch = job.Batch;
                _npc = new DispatchNative.Courier(worker);
                _npc.AllowPropertyNavigation();
                DispatchNative.Method(worker, "SetIdle", 1)?.Invoke(worker, new object[] { false });
                _deadline = Time.time + 60;
            }

            internal void Stop()
            {
                try
                {
                    if (Worker != null && _walking is { } at && _npc.IsMoving &&
                        (_npc.CurrentDestination - at).sqrMagnitude < .25f) _npc.Stop();
                }
                catch (Exception e) { ClinicUI.ReportFailure("Ending Chemist walk", e); }
            }

            // Visit both ends before changing inventory. The first stop never
            // takes an item, so a cancelled walk needs no synthetic refund.
            internal bool Advance()
            {
                var o = Job.Order;
                if (_pressing) return !Strokes.Exists(s => s.Key == o.Station);
                bool load = _step == LabStep.Load;
                var item = load ? (_second ? Job.Machine : Job.Source) : (_second ? Job.Output : Job.Machine);
                var key = load ? (_second ? o.Station : o.Source) : (_second ? o.Destination : o.Station);
                if (item == null || !Placed(item, key, o.Site) || SiteCode(Worker, "AssignedProperty") != o.Site ||
                    Reserved(o.Station) || Locate(o.Station) is not { } station || PressLever.Using(station.Target) ||
                    LabSaveData.Batches!.TryGetValue(o.Station, out var current) != !load || current != _batch)
                    return true;
                if (Time.time > _deadline) { Job.Blocked(); return true; }
                AccessTools.Method(Worker.GetType(), "MarkIsWorking", Type.EmptyTypes)?.Invoke(Worker, null);
                var root = item.transform;
                var access = DispatchNative.Members(item, "accessPoints").OfType<Transform>()
                    .Where(t => t != null).Select(t => t.position).ToArray();
                Job.Report(load ? (_second ? "Loading station" : "Fetching supplies") :
                    (_second ? "Storing finished batch" : "Collecting batch"));
                if (!DispatchNative.Courier.WithinReach(_npc.FootPosition, root.position, root) &&
                    !access.Any(p => DispatchNative.Courier.WithinReach(_npc.FootPosition, p, root, 1.15f)))
                {
                    _arrived = -1;
                    if (Time.time < _retry) return false;
                    _retry = Time.time + 2;
                    if (_npc.Agent is not { enabled: true, isOnNavMesh: true } agent ||
                        _npc.ApproachPoint(root.position, root, agent.areaMask, access) is not { } point)
                    { Job.Blocked(); return true; }
                    _walking = point;
                    if (!_npc.IsMoving || (_npc.CurrentDestination - point).sqrMagnitude > .25f) _npc.SetDestination(point);
                    return false;
                }
                if (_arrived < 0)
                {
                    if (_npc.IsMoving) _npc.Stop();
                    _walking = null;
                    _npc.FacePoint(root.position);
                    _arrived = Time.time;
                    return false;
                }
                if (Time.time - _arrived < (_second && load ? 2f : 1f)) return false;
                if (Job.Ready(Worker) != _step || Job.Batch != _batch) return true;
                if (!_second)
                {
                    _second = true;
                    _arrived = -1;
                    _retry = 0;
                    _deadline = Time.time + 60;
                    return false;
                }
                if (load)
                {
                    Job.StartBatch();
                    _pressing = Strokes.Exists(s => s.Key == o.Station);
                    return !_pressing;
                }
                Job.FinishBatch();
                return true;
            }
        }
    }
}
