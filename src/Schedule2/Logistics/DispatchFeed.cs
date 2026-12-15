using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using S1API.Entities;
using Schedule2.Core.Logistics;
using Schedule2.Core.Market;
using Schedule2.Growing;
using Schedule2.Products;
using Schedule2.Properties;
using UnityEngine;
using static Schedule2.Core.Logistics.DispatchBoard;

namespace Schedule2.Logistics
{
    // The phone and motor pool share read-only data. The clipboard remains
    // the only place a host can change a driver's orders.
    internal static class DispatchFeed
    {
        private static readonly Dictionary<int, float> Replies = new();
        private static GroupTransfer? _request;
        private static DispatchBoard? _board, _bays;
        private static string? _serialized;
        private static float _next, _received, _nextBays;

        internal static void Reset()
        {
            Replies.Clear();
            _request = null;
            _board = _bays = null;
            _serialized = null;
            _received = _next = _nextBays = 0;
            DispatchPhoneApp.Reset();
        }

        internal static DispatchBoard? View(bool baysOnly = false)
        {
            if (!DispatchModule.Ready) return null;
            float now = Time.unscaledTime;
            // Host signs can reuse a recent full board. Never return a partial
            // snapshot to the phone or send it in response to a guest request.
            if (baysOnly && _bays != null && now < _nextBays) return _bays;
            if (now >= _next)
            {
                if (GameBridge.IsHost)
                {
                    _bays = Capture(baysOnly);
                    _nextBays = now + .9f;
                    if (baysOnly) return _bays;
                    _board = _bays;
                    _serialized = null;
                    _next = _nextBays;
                    _received = now;
                }
                else
                {
                    _next = now + 4;
                    _request = new GroupTransfer();
                    CoopLink.Send(null, 'T', _request.Ticket);
                }
            }
            return now - _received <= 10f ? _board : null;
        }

        internal static void Receive(int? peer, string body)
        {
            if (!DispatchModule.Ready || GameBridge.IsHost != peer.HasValue) return;
            float now = Time.unscaledTime;
            if (peer is int sender)
            {
                if (body.Length != 34 || CoopLink.Read<string>(body) is not { } ticket ||
                    !Guid.TryParseExact(ticket, "N", out _) ||
                    Replies.TryGetValue(sender, out float last) && now - last < 1f) return;
                Replies[sender] = now;
                if (View() is not { } current) return;
                string json = _serialized ??= JsonConvert.SerializeObject(current, Formatting.None);
                foreach (var part in GroupTransfer.Split(ticket, json))
                    if (!CoopLink.Send(sender, 'T', part)) break;
                return;
            }
            if (_request == null || CoopLink.Read<GroupTransfer.Part>(body) is not { } reply ||
                _request.Receive(reply) is not { } text || CoopLink.Read<DispatchBoard>(text) is not { } board ||
                !board.Valid()) return;
            _request = null;
            _board = board;
            _serialized = null;
            _received = now;
            _next = now + 1.5f;
        }

        private static Staff Describe(object employee, string id, Run? run)
        {
            var property = GameBridge.GetMember(employee, "AssignedProperty");
            bool bunker = property != null && DispatchNative.ReadString(property, "PropertyCode") == BunkerProperty.Code;
            string role = DispatchNative.ReadString(employee, "EmployeeType");
            string name = Clean(DispatchNative.ReadString(employee, "FullName"), 60);
            var staff = new Staff
            {
                Name = name.Length == 0 ? "Employee" : name,
                Site = bunker ? "Bunker" : property == null ? "Unassigned" :
                    Clean(DispatchNative.ReadString(property, "PropertyName", "Property"), 60),
                Bunker = bunker,
                ChemistId = role == "Chemist" && run == null ? id : null,
                Unpaid = GameBridge.GetMember(employee, "PaidForToday") is false,
                Role = run != null ? "Delivery Driver" : role switch
                {
                    "Packager" => "Handler", "" => "Employee", _ => Clean(role, 32)
                }
            };
            // A driver uses a Handler as the underlying native employee. Its
            // missing rack routes are intentional, so only show dispatch issues.
            if (ManagerService.IsManager(id))
            {
                staff.Role = "Manager";
                int recurring = ManagerSaveData.Orders?.Count(o => o.Employee == id && o.Enabled) ?? 0;
                staff.Issue = ManagerService.Home(employee) == null;
                staff.Note = staff.Issue ? "Assign a locker in Dispatch → Managers." :
                    staff.Unpaid ? "Put $1,500 in my locker." :
                    recurring == 0 ? "Set up a bay in Dispatch → Managers." : $"Standing orders · {recurring}";
            }
            else if (run != null)
            {
                staff.Issue = run.Stage == RunStage.MissingVehicle || run.Vehicle.Length == 0;
                staff.Note = staff.Unpaid && run.Stage == RunStage.Idle ? "Check locker and wages." :
                    run.Vehicle.Length == 0 ? "Assign a vehicle on the clipboard." :
                    run.Stage == RunStage.Idle ? $"Available · {run.Vehicle}" : Clean(run.Status, 120);
            }
            else if (role == "Chemist" && LabStations.WorkNote(id) is { } lab)
            {
                staff.Note = Clean(lab.Note, 120);
                staff.Issue = lab.Issue;
            }
            else if (DispatchNative.Members(employee, "WorkIssues").FirstOrDefault() is { } issue)
            {
                string why = DispatchNative.ReadString(issue, "Reason");
                string fix = DispatchNative.ReadString(issue, "Fix");
                staff.Note = Clean(why.Length == 0 || why == fix ? fix : fix.Length == 0 ? why : $"{why} · {fix}", 120);
                staff.Issue = staff.Note.Length != 0;
            }
            if (staff.Note.Length == 0 && MushroomMisting.Activity(id) is { } spray) staff.Note = spray;
            if (staff.Note.Length == 0)
                staff.Note = staff.Unpaid ? "Check locker and wages." : "No issues reported";
            return staff;
        }

        private static DispatchBoard Capture(bool baysOnly = false)
        {
            var garage = BunkerProperty.Garage;
            var drivers = DispatchSaveData.Drivers;
            var stops = garage != null || drivers?.Any(d => d.Job != null) == true
                ? DispatchNative.LoadingStops(bunkerOnly: baysOnly).ToArray() : Array.Empty<DispatchNative.Stop>();
            ILookup<string, Component>? vehicles = null;
            string Vehicle(string? id)
            {
                if (string.IsNullOrEmpty(id)) return "";
                vehicles ??= DispatchNative.Vehicles().ToLookup(v => DispatchNative.ReadString(v, "GUID"));
                var vehicle = vehicles[id!].FirstOrDefault();
                return vehicle == null ? "" : Clean(DispatchNative.ReadString(vehicle, "VehicleName", "Vehicle"), 60);
            }
            string Stop(string id) => Clean(stops.FirstOrDefault(s => s.Id == id)?.Name ?? "Unknown bay", 100);
            ILookup<string, object>? employees = null;
            ILookup<string, object> Employees() => employees ??= DispatchNative.Employees()
                .Where(e => GameBridge.GetMember(e, "Fired") is not true).ToLookup(e => DispatchNative.ReadString(e, "ID"));
            var active = new List<(DispatchSaveData.DeliveryDriver Driver, Run Row)>();
            for (int i = 0; drivers != null && i < drivers.Count && i < 128; i++)
            {
                var d = drivers[i];
                if (baysOnly && (d.Job == null || d.Job.PickedUp && d.Job.DealerDelivery)) continue;
                if (Employees()[d.Id].FirstOrDefault() is not { } employee) continue;
                string name = Clean(DispatchNative.ReadString(employee, "FullName"), 60);
                var row = new Run { Driver = name.Length == 0 ? "Delivery Driver" : name };
                active.Add((d, row));
                if (baysOnly) continue;
                row.Key = Clean(d.Id, 96);
                row.Vehicle = Vehicle(d.VehicleId);
                row.Status = Clean(d.LastUpdate, 200);
                if (d.Job is { } job)
                {
                    row.Pickup = Stop(job.PickupId);
                    row.Drop = job.DealerDelivery ? Clean(NPC.Get(job.DestinationId)?.FullName ?? "Dealer", 100) :
                        Stop(job.DestinationId);
                    row.Cargo = Clean(job.ItemName, 120);
                    row.Quantity = Math.Max(0, job.Quantity);
                    int remaining = Math.Clamp(job.Remaining, 0, row.Quantity);
                    row.Delivered = row.Quantity - remaining;
                    row.Aboard = Math.Clamp(job.Aboard, 0, remaining);
                    row.Stage = GameBridge.GetMember(employee, "PaidForToday") is false ? RunStage.Wages :
                        row.Vehicle.Length == 0 ? RunStage.MissingVehicle :
                        !job.PickedUp ? (job.AtBay ? RunStage.Load : RunStage.Pickup) :
                        job.HandingOver ? RunStage.Handoff : job.AtBay ? RunStage.Unload : RunStage.Deliver;
                }
            }
            var result = new DispatchBoard();
            if (!baysOnly)
            {
                var workers = new List<Staff>();
                var runs = active.ToLookup(a => a.Driver.Id, a => a.Row);
                foreach (var group in Employees().Take(128))
                    workers.Add(Describe(group.First(), group.Key, runs[group.Key].FirstOrDefault()));
                result.Drivers = active.OrderBy(a => a.Driver.Id, StringComparer.Ordinal).Select(a => a.Row).ToArray();
                result.Crew = workers.OrderByDescending(w => w.NeedsHelp()).ThenBy(w => w.Site, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(w => w.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            }
            if (garage == null) return result;
            result.Lift = garage.Lift.DispatchStatus;
            var bays = new List<Bay>();
            foreach (var stop in stops.Where(s => s.BayNumber > 0).OrderBy(s => s.BayNumber))
            {
                var id = stop.ParkedVehicle ?? stop.DockVehicle;
                // Several drivers may have the same destination. Always show the
                // one working this bay before showing the next approaching van.
                DispatchSaveData.DeliveryDriver? driver = null;
                string name = "", stopId = stop.Id;
                int priority = -1;
                foreach (var (candidate, row) in active)
                {
                    if (candidate.Job is not { } job ||
                        (job.PickedUp ? job.DealerDelivery || job.DestinationId != stopId : job.PickupId != stopId)) continue;
                    int rank = (job.AtBay ? 2 : 0) + (candidate.VehicleId == id ? 1 : 0);
                    if (rank <= priority) continue;
                    priority = rank;
                    driver = candidate;
                    name = row.Driver;
                }
                var order = driver?.Job;
                bool blocked = stop.IsBlocked(driver?.VehicleId ?? "");
                bool arrived = order?.AtBay == true;
                bays.Add(new Bay
                {
                    Number = stop.BayNumber, Name = BunkerSigns.BayCaption(stop.BayNumber),
                    Driver = name, Vehicle = Vehicle(id),
                    State = LoadPlan.State(id != null || blocked, order != null, blocked, arrived, order?.PickedUp == true)
                });
            }
            result.Bays = bays.ToArray();
            return result;
        }
    }
}
