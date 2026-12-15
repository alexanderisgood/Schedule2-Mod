using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
        private static readonly Dictionary<string, float> MixerRetry = new();
        private static readonly Dictionary<(Type, string), MethodInfo?> WorkerMethods = new();
        private static readonly Dictionary<Enum, bool> ChemistRoles = new();

        internal static bool OnTrip(string id) => Trips.ContainsKey(id);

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
                InstallMixerSelection(type);
            }
            catch (Exception e) { Logger.Warning($"Chemist assignments unavailable: {e.GetBaseException().Message}"); }
        }

        // Leave native tasks and wage collection alone whenever the employee
        // isn't actually making a trip. A running batch doesn't need a sitter.
        private static bool AllowNativeJob(object __instance) => Trips.Count == 0 || !GameBridge.IsHost ||
            !Trips.TryGetValue(DispatchNative.ReadString(__instance, "ID"), out var trip) ||
            trip.Worker == null || !MixingStations.SameSlot(trip.Worker, __instance);

        private static void ResetWorkers()
        {
            foreach (var t in Trips.Values) t.Stop();
            Trips.Clear();
            Benches.Clear();
            LastServed.Clear();
            MixerRetry.Clear();
            MixerNotes.Clear();
            _nextWorkerTick = 0;
            ClearStrokes();
        }

        private static void Forget(LabOrder order)
        {
            if (Trips.TryGetValue(order.Chemist, out var t) && t is BenchTrip b && b.Job.Order == order) EndTrip(order.Chemist);
            Benches.Remove(order.Id);
            LastServed.Remove(order.Chemist);
        }

        private static void EndTrip(string id)
        {
            if (Trips.TryGetValue(id, out var t))
            {
                Trips.Remove(id);
                LastServed[id] = t.Key;
                t.Stop();
            }
        }

        internal static (string Note, bool Issue)? WorkNote(string id)
        {
            Trips.TryGetValue(id, out var trip);
            if (trip is not BenchTrip && MixerNotes.TryGetValue(id, out var status)) return status;
            if (Benches.Count == 0) return null;
            var job = Benches.Values.Where(b => b.Order.Chemist == id)
                .OrderByDescending(b => b.Issue).ThenByDescending(b => trip is BenchTrip t && t.Job == b)
                .FirstOrDefault();
            return job == null ? null : (job.Status, job.Issue);
        }

        internal static string JobNote(LabOrder order) => JobNote(order.Id);

        internal static string JobNote(string id) =>
            Benches.TryGetValue(id, out var b) ? b.Status : "Waiting for the next shift";

        // The roster exposes EEmployeeType even through base Employee wrappers.
        // Re-read each worker's role, but resolve each enum name only once.
        private static bool HasChemistRole(object employee)
        {
            var value = GameBridge.GetMember(employee, "EmployeeType");
            if (value is not Enum role) return value?.ToString() == "Chemist";
            if (!ChemistRoles.TryGetValue(role, out bool chemist))
                ChemistRoles[role] = chemist = role.ToString() == "Chemist";
            return chemist;
        }

        private static void TickWorkers(float now)
        {
            if (Strokes.Count != 0) UpdateStrokes();
            if (!_workersEnabled || now < _nextWorkerTick || !ClinicModule.Ready || Time.timeScale <= 0 ||
                LabSaveData.Orders is not { } orders || LabSaveData.Batches == null) return;
            _nextWorkerTick = now + .5f;
            if (!GameBridge.IsHost) return;
            if (TimeManager.SleepInProgress || TimeManager.IsEndOfDay)
            {
                foreach (string active in Trips.Keys.ToArray()) EndTrip(active);
                MixerNotes.Clear();
                return;
            }
            // Keep missing workers in this tick's snapshot so transfers and
            // firing still cancel walks. Clipboard-only Chemists have no order.
            var assignments = orders.Count == 0 ? null : orders.ToLookup(o => o.Chemist);
            var crew = new Dictionary<string, object?>();
            if (assignments != null)
                foreach (var jobs in assignments) crew.Add(jobs.Key, null);
            foreach (string id in Trips.Keys) crew.TryAdd(id, null);
            foreach (string id in MixerNotes.Keys) crew.TryAdd(id, null);
            bool mixersOnly = crew.Count == 0;
            if (mixersOnly && !MixingStations.Ready) return;
            foreach (var employee in DispatchNative.Employees())
            {
                string? id = mixersOnly ? null : DispatchNative.ReadString(employee, "ID");
                if (id != null && crew.TryGetValue(id, out var found))
                {
                    if (found == null) crew[id] = employee;
                    continue;
                }
                if (HasChemistRole(employee))
                    crew.TryAdd(id ?? DispatchNative.ReadString(employee, "ID"), employee);
            }
            foreach (var (id, employee) in crew)
            {
                var group = assignments?[id] ?? Array.Empty<LabOrder>();
                bool hasOrders = assignments?.Contains(id) == true;
                try
                {
                    if (employee != null && GameBridge.GetMember(employee, "Fired") is true)
                    {
                        EndTrip(id);
                        MixerNotes.Remove(id);
                        foreach (var job in group) { orders.Remove(job); Forget(job); }
                        continue;
                    }
                    var worker = employee == null ? null : AsChemist(employee);
                    if (worker != null && !worker.gameObject.activeInHierarchy) worker = null;
                    var mixers = worker == null ? Array.Empty<Component>() : AssignedMixers(worker).ToArray();
                    if (mixers.Length == 0) MixerNotes.Remove(id);
                    if (mixers.Length == 0 && !hasOrders) { EndTrip(id); continue; }
                    var tasks = hasOrders ? group.Select(o => Benches.TryGetValue(o.Id, out var b) ? b :
                        Benches[o.Id] = new Bench(o)).ToArray() : Array.Empty<Bench>();
                    var wait = worker == null ? ("Waiting for Chemist", false) : WaitReason(worker);
                    if (worker == null || wait.Item1 != null)
                    {
                        EndTrip(id);
                        if (mixers.Length != 0) ReportMixer(id, wait.Item1 ?? "Waiting for Chemist", wait.Item2);
                        foreach (var bench in tasks) bench.Report(wait.Item1 ?? "Waiting for Chemist", wait.Item2);
                        continue;
                    }
                    // Mixers are already counted in used. Only extra lab orders
                    // need a free slot.
                    var (used, limit) = hasOrders ? NativeSlots(worker) : (0, 0);
                    int slots = Math.Clamp(limit - used, 0, tasks.Length);
                    for (int i = slots; i < tasks.Length; i++)
                        tasks[i].Report("Free a station slot on the clipboard.", true);
                    if (Trips.TryGetValue(id, out var trip))
                    {
                        if (!MixingStations.SameSlot(trip.Worker, worker) ||
                            trip is BenchTrip lab && Array.IndexOf(tasks, lab.Job, 0, slots) < 0 ||
                            trip is MixerTrip mix && !mixers.Any(m => MixingStations.SameSlot(m, mix.Machine)) || trip.Advance())
                            EndTrip(id);
                        continue;
                    }
                    // Rotate after each visit, including a blocked walk.
                    int count = slots + mixers.Length;
                    int start = 0;
                    if (LastServed.TryGetValue(id, out var last))
                        for (int i = 0; i < count; i++)
                            if ((i < slots ? tasks[i].Order.Id : DispatchNative.ReadString(mixers[i - slots], "GUID")) == last)
                                start = i + 1;
                    string? blocked = null;
                    for (int i = 0; i < count; i++)
                    {
                        int index = (start + i) % count;
                        Trip? next = index < slots ? BenchTrip.TryCreate(worker, tasks[index]) :
                            MixerTrip.TryCreate(worker, mixers[index - slots], id, ref blocked);
                        if (next == null) continue;
                        blocked = null;
                        StartTrip(id, next);
                        break;
                    }
                    if (blocked != null) ReportMixer(id, blocked, true);
                }
                catch (Exception e)
                {
                    EndTrip(id);
                    if (!hasOrders || MixerNotes.ContainsKey(id))
                        ReportMixer(id, "Check the station and assignment.", true);
                    foreach (var o in group)
                        if (Benches.TryGetValue(o.Id, out var job)) job.Report("Check station and shelf access.", true);
                    ClinicUI.ReportFailure("Running Chemist assignment", e);
                }
            }
        }

        private static void StartTrip(string id, Trip trip)
        {
            Trips[id] = trip;
            if (trip.Advance()) EndTrip(id);
        }

        // These methods can be protected on a base type. Cache the binding,
        // but always query the current employee before a handoff or walk.
        private static object? CallWorker(Component worker, string name)
        {
            var type = worker.GetType();
            if (!WorkerMethods.TryGetValue((type, name), out var method))
                WorkerMethods[(type, name)] = method = AccessTools.Method(type, name, Type.EmptyTypes);
            return method?.Invoke(worker, null);
        }

        private static (string? Note, bool Issue) WaitReason(Component worker)
        {
            if (DispatchNative.Method(worker, "GetHome", 0)?.Invoke(worker, null) == null)
                return ("Assign a locker on the clipboard.", true);
            if (GameBridge.GetMember(worker, "PaidForToday") is not true)
                return ("Waiting for today's wages.", true);
            if (GameBridge.GetMember(worker, "IsConscious") is false ||
                GameBridge.GetMember(worker, "IsPanicked") is true || GameBridge.GetMember(worker, "IsInVehicle") is true)
                return ("Waiting for the Chemist to be free.", false);
            if (GameBridge.GetMember(worker, "DialogueHandler") is { } dialogue &&
                GameBridge.GetMember(dialogue, "IsDialogueInProgress") is true)
                return ("Waiting for conversation to end.", false);
            if (CallWorker(worker, "CanWork") is not true)
                return ("Waiting for work hours or availability.", false);
            if (CallWorker(worker, "IsAnyWorkInProgress") is true)
                return ("Finishing another job.", false);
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
            private string? _lastInfo;
            internal Bench(LabOrder order) { Order = order; }

            internal LabStep Report(string info, bool issue = false)
            {
                if (info != _lastInfo)
                {
                    Status = (Order.Equipment == PillPress ? "Pill Press" : "Blotter Station") + " · " + info;
                    _lastInfo = info;
                }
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
                int now = ClinicModule.Now;
                Step = o.Next(Batch, now, Reserved(o.Station) || PressLever.Using(station.Target));
                if (Step == LabStep.Busy) return Report("In use by a player.");
                if (Step == LabStep.Manual || Batch == null && FindBatchKey(station, batches) != null)
                    return Report("Collect the existing batch by hand.", true);
                if (Step == LabStep.Running)
                    return Report(ClinicMemory.FormatRemaining(Batch!.ReadyAt - now) + " left");
                bool sourceReady = Step != LabStep.Load || Placed(Source, o.Source, o.Site);
                bool outputReady = Placed(Output, o.Destination, o.Site);
                if ((!sourceReady || !outputReady) && Time.time >= _rescan)
                {
                    _rescan = Time.time + 4f;
                    foreach (var (id, rack) in Racks(worker))
                    {
                        if (id == o.Source) { Source = rack; sourceReady = Placed(rack, id, o.Site); }
                        if (id == o.Destination) { Output = rack; outputReady = Placed(rack, id, o.Site); }
                        if (sourceReady && outputReady) break;
                    }
                }
                if (!outputReady || Step == LabStep.Load && !sourceReady)
                    return Report("Shelf missing. Reassign this job.", true);
                if (Step == LabStep.Load && !Input(out _, out _)) return LabStep.Busy;
                if (Step == LabStep.Store && !CanStore(out _, out _, out _)) return LabStep.Busy;
                return Step;
            }
        }

        private abstract class Trip
        {
            internal readonly Component Worker;
            internal readonly string Key;
            private readonly DispatchNative.Courier _npc;
            private float _deadline, _retry, _arrived = -1;
            private Vector3? _walking;

            protected Trip(Component worker, string key)
            {
                Worker = worker;
                Key = key;
                _npc = new DispatchNative.Courier(worker);
                _npc.AllowPropertyNavigation();
                DispatchNative.Method(worker, "SetIdle", 1)?.Invoke(worker, new object[] { false });
                NextLeg();
            }

            protected void NextLeg()
            {
                _arrived = -1;
                _retry = 0;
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

            internal abstract bool Advance();

            protected enum Visit { Walking, Blocked, Ready }

            protected string WalkIssue => _npc.Agent == null ? "Chemist navigation unavailable." :
                _npc.Agent is not { enabled: true, isOnNavMesh: true } ? "Chemist off the walking path." :
                "Clear a path to the mixer.";

            protected Visit Approach(Component item, float seconds)
            {
                if (Time.time > _deadline) return Visit.Blocked;
                CallWorker(Worker, "MarkIsWorking");
                var root = item.transform;
                var feet = _npc.FootPosition;
                bool close = DispatchNative.Courier.WithinReach(feet, root.position, root);
                var access = Array.Empty<Vector3>();
                if (!close)
                {
                    access = (GameBridge.GetMember(item, "AccessPoints") is { } points
                            ? DispatchNative.Items(points) : DispatchNative.Members(item, "accessPoints"))
                        .OfType<Transform>().Where(t => t != null).Select(t => t.position).ToArray();
                    foreach (var point in access)
                    {
                        if (!DispatchNative.Courier.WithinReach(feet, point, root, 1.15f)) continue;
                        close = true;
                        break;
                    }
                }
                if (!close)
                {
                    _arrived = -1;
                    if (Time.time < _retry) return Visit.Walking;
                    _retry = Time.time + 2;
                    if (_npc.Agent is not { enabled: true, isOnNavMesh: true } agent ||
                        _npc.ApproachPoint(root.position, root, agent.areaMask, access) is not { } point)
                        return Visit.Blocked;
                    _walking = point;
                    if (!_npc.IsMoving || (_npc.CurrentDestination - point).sqrMagnitude > .25f) _npc.SetDestination(point);
                    return Visit.Walking;
                }
                if (_arrived < 0)
                {
                    if (_npc.IsMoving) _npc.Stop();
                    _walking = null;
                    _npc.FacePoint(root.position);
                    _arrived = Time.time;
                    return Visit.Walking;
                }
                return Time.time - _arrived < seconds ? Visit.Walking : Visit.Ready;
            }
        }

        private sealed class BenchTrip : Trip
        {
            internal readonly Bench Job;
            private readonly LabStep _step;
            private readonly LabBatch? _batch;
            private bool _second, _pressing;

            private BenchTrip(Component worker, Bench job) : base(worker, job.Order.Id)
            {
                Job = job;
                _step = job.Step;
                _batch = job.Batch;
            }

            internal static BenchTrip? TryCreate(Component worker, Bench job) =>
                job.Ready(worker) is LabStep.Load or LabStep.Store ? new BenchTrip(worker, job) : null;

            // Visit both ends before changing inventory. The first stop never
            // takes an item, so a cancelled walk needs no synthetic refund.
            internal override bool Advance()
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
                Job.Report(load ? (_second ? "Loading station" : "Fetching supplies") :
                    (_second ? "Storing finished batch" : "Collecting batch"));
                var visit = Approach(item, _second && load ? 2f : 1f);
                if (visit == Visit.Walking) return false;
                if (visit == Visit.Blocked) { Job.Blocked(); return true; }
                if (Job.Ready(Worker) != _step || Job.Batch != _batch) return true;
                if (!_second)
                {
                    _second = true;
                    NextLeg();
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
