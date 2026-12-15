using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Entities;
using S1API.Items;
using Schedule2.Clinic;
using Schedule2.Core.Lab;
using Schedule2.Core.Logistics;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        internal const string ChemistType = "ScheduleOne.Employees.Chemist";
        private const string RackType = "ScheduleOne.ObjectScripts.PlaceableStorageEntity";

        private static Component? AsChemist(object employee) =>
            GameBridge.GetGameType(ChemistType) is { } type ? DispatchNative.Cast(employee, type) as Component : null;

        private static string SiteCode(object item, string member) =>
            GameBridge.GetMember(item, member) is { } site ? DispatchNative.ReadString(site, "PropertyCode") : "";

        private static object? WorkerConfig(Component worker)
        {
            var config = GameBridge.GetMember(worker, "configuration") ?? GameBridge.GetMember(worker, "Configuration");
            return config != null && GameBridge.GetGameType("ScheduleOne.Management.ChemistConfiguration") is { } type
                ? DispatchNative.Cast(config, type) ?? config : config;
        }

        private static (int Used, int Limit) NativeSlots(Component worker)
        {
            var config = WorkerConfig(worker);
            if (config == null) return (0, 4);
            var stations = GameBridge.GetMember(config, "Stations");
            int used = GameBridge.GetMember(config, "TotalStations") as int? ?? 0;
            if (stations == null) return (used, 4);
            int limit = GameBridge.GetMember(stations, "MaxItems") as int? ?? 0;
            return (Math.Max(used, DispatchNative.Members(stations, "SelectedObjects").Count()), limit > 0 ? limit : 4);
        }

        private static bool Placed(Component? c, string key, string site) =>
            c != null && c.gameObject.activeInHierarchy && DispatchNative.ReadString(c, "GUID") == key &&
            GameBridge.GetMember(c, "IsDestroyed") is not true && GameBridge.GetMember(c, "isGhost") is not true &&
            SiteCode(c, "ParentProperty") == site;

        private static IEnumerable<(string Id, Component Item)> Racks(Component worker, bool recoverStations = false)
        {
            if (GameBridge.GetMember(worker, "AssignedProperty") is not { } site ||
                GameBridge.GetGameType(RackType) is not { } type) yield break;
            foreach (var item in DispatchNative.Members(site, "BuildableItems").OfType<Component>())
            {
                if (item == null) continue;
                // Opening either assignment editor already visits all placed
                // items at this property. Recover a missed station immediately.
                if (recoverStations) RestoreItem(item, missingOnly: true);
                if (DispatchNative.Cast(item, type) is not Component rack || rack == null ||
                    !rack.gameObject.activeInHierarchy || GameBridge.GetMember(rack, "StorageEntity") is not { } inventory ||
                    GameBridge.GetMember(inventory, "EmptyOnSleep") is true ||
                    GameBridge.GetMember(rack, "ItemInstance") is not { } def ||
                    DispatchNative.ReadString(def, "ID").IndexOf("locker", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                string id = DispatchNative.ReadString(rack, "GUID");
                if (Guid.TryParseExact(id, "D", out var key) && key != Guid.Empty) yield return (id, rack);
            }
        }

        internal sealed class Choice
        {
            public readonly string Id, Name, Detail;
            public Choice(string id, string name, string detail)
            {
                Id = id;
                Name = DispatchBoard.Clean(name, 58);
                Detail = DispatchBoard.Clean(detail, 84);
            }
        }

        // Both editors show a preview. Construct a fresh desk before saving
        // so a transferred worker or a picked-up shelf can't commit stale IDs.
        internal sealed class LabDesk
        {
            internal readonly string Name, Site, Worker;
            internal readonly int Free;
            internal readonly List<LabOrder> Jobs;
            private readonly int _used, _limit;
            private readonly Dictionary<string, Component> _racks;
            private readonly Dictionary<string, InstalledStation> _machines;
            private readonly Vector3 _here;

            internal static LabDesk? Open(string id) => Open(id, out _);

            internal static LabDesk? Open(string id, out string reason, Vector3? viewer = null)
            {
                if (!GameBridge.IsHost) { reason = "Only the host can manage lab jobs."; return null; }
                if (!_workersEnabled) { reason = "Chemist automation failed to load. Check the MelonLoader log."; return null; }
                if (!ClinicModule.Ready || LabSaveData.Orders == null)
                { reason = "Lab jobs are still loading. Reopen this menu in a moment."; return null; }
                if (DispatchModule.Employee(id) is not { } employee || AsChemist(employee) is not { } worker || worker == null)
                { reason = "This Chemist is no longer on your crew."; return null; }
                if (GameBridge.GetMember(worker, "AssignedProperty") == null)
                { reason = "Assign this Chemist to the property with your lab equipment first."; return null; }
                reason = "";
                return new LabDesk(id, worker, viewer);
            }

            private LabDesk(string id, Component worker, Vector3? viewer)
            {
                Worker = id;
                Name = DispatchBoard.Clean(DispatchNative.ReadString(worker, "FullName", "Chemist"), 48);
                Site = SiteCode(worker, "AssignedProperty");
                Jobs = LabSaveData.Orders!.Where(o => o.Chemist == id).ToList();
                (_used, _limit) = NativeSlots(worker);
                Free = Math.Max(0, _limit - _used - Jobs.Count);
                _here = viewer ?? Player.Local?.Position ?? worker.transform.position;
                _racks = Racks(worker, recoverStations: true).Where(r => Placed(r.Item, r.Id, Site)).GroupBy(r => r.Id)
                    .ToDictionary(g => g.Key, g => g.First().Item);
                _machines = Stations.Values.Where(m => m.Target != null && m.HasStationItem && m.Id is { } key &&
                    Placed(m.Buildable, key, Site)).GroupBy(m => m.Id!).ToDictionary(g => g.Key, g => g.First());
            }

            internal string MachineName(string id)
            {
                if (!_machines.TryGetValue(id, out var m)) return "Missing station";
                var same = _machines.Where(e => e.Value.Station.Id == m.Station.Id).Select(e => e.Key)
                    .OrderBy(k => k, StringComparer.Ordinal).ToList();
                return same.Count <= 1 ? m.Station.Name : $"{m.Station.Name} {same.IndexOf(id) + 1:00}";
            }

            internal string RackName(string id)
            {
                if (!_racks.TryGetValue(id, out var item)) return "Missing shelf";
                string? label = DispatchNative.Method(item, "GetManagementName", 0)?.Invoke(item, null) as string;
                if (string.IsNullOrWhiteSpace(label)) label = DispatchNative.ReadString(item, "Name", "Shelf");
                return DispatchBoard.Clean(label, 44);
            }

            internal string RecipeName(LabOrder order)
            {
                if (LabRecipe.ForInput(order.Equipment, order.Input) is { } plain) return plain.Name;
                if (ResolveInput(order.Equipment, order.Input, 1, ClinicModule.Now) is { } batch &&
                    MixFor(batch) is { } mix) return DispatchBoard.Clean(mix.Name, 58);
                return "Unknown mix";
            }

            // A fired employee may already have left the native roster before
            // the next worker tick. Only replace orphan orders on confirmation.
            private static bool Orphan(LabOrder order) =>
                DispatchModule.Employee(order.Chemist) is not { } owner ||
                SiteCode(owner, "AssignedProperty") != order.Site;

            internal Choice[] Machines() => _machines.Where(pair =>
                    !LabSaveData.Orders!.Any(o => o.Station == pair.Key && !Orphan(o)))
                .OrderBy(pair => Distance(pair.Value.Target.transform))
                .Select(pair => new Choice(pair.Key, MachineName(pair.Key),
                    $"{Distance(pair.Value.Target.transform):0.0} m from you  ·  " +
                    (pair.Value.Station.Id == PillPress ? "1 hour per batch" : "2 hours per batch"))).ToArray();

            private float Distance(Transform t) => Vector3.Distance(t.position, _here);

            internal Choice[] Shelves() => _racks.OrderBy(pair => Distance(pair.Value.transform)).Select(pair =>
            {
                var store = GameBridge.GetMember(pair.Value, "StorageEntity")!;
                var stock = DispatchNative.Stocks(store, false).FirstOrDefault();
                return new Choice(pair.Key, RackName(pair.Key),
                    $"{Distance(pair.Value.transform):0.0} m from you  ·  {stock?.ItemName ?? "Empty"}");
            }).ToArray();

            internal string Equipment(string id) => _machines.TryGetValue(id, out var machine) ? machine.Station.Id : "";

            internal IEnumerable<Choice> Recipes(LabOrder order)
            {
                if (!_racks.TryGetValue(order.Source, out var rack) || GameBridge.GetMember(rack, "StorageEntity") is not { } inv)
                    yield break;
                var options = DispatchNative.Stocks(inv, false).Where(s => !MixingStations.Packaged(s.Item))
                    .GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First().Quantity);
                // Standard recipes can be set up before the first refill.
                foreach (var basic in new[] { LabRecipe.Ecstasy, LabRecipe.TwoCb, LabRecipe.Lsd })
                    if (basic.Station == order.Equipment) options.TryAdd(basic.Input, 1);
                foreach (var pair in options)
                {
                    var batch = ResolveInput(order.Equipment, pair.Key, pair.Value, ClinicModule.Now);
                    if (batch == null || !Allowed(batch, out _)) continue;
                    var plain = batch.Recipe();
                    var input = plain?.InputName ?? ItemManager.GetDefinition(pair.Key)?.Name;
                    string? output = plain?.Name ?? MixFor(batch)?.Name;
                    yield return new Choice(pair.Key, output ?? "Pill mix", batch.UnpressedId != null ?
                        $"Repress each loose stack of {input}" : $"1 {input} → {batch.OutputCount()} per batch");
                }
            }

            internal bool Assign(LabOrder order)
            {
                if (!GameBridge.IsHost || LabSaveData.Orders is not { } jobs || Worker != order.Chemist ||
                    Site != order.Site || Equipment(order.Station) != order.Equipment ||
                    !_racks.ContainsKey(order.Source) || !_racks.ContainsKey(order.Destination) ||
                    !Recipes(order).Any(c => c.Id == order.Input)) return false;
                var stale = jobs.Where(o => o.Station == order.Station && Orphan(o)).ToList();
                if (!order.CanAssign(jobs.Except(stale), _used, _limit)) return false;
                foreach (var old in stale) { jobs.Remove(old); Forget(old); }
                jobs.Add(order);
                return true;
            }

            internal void Unassign(LabOrder order)
            {
                if (GameBridge.IsHost && order.Chemist == Worker && LabSaveData.Orders?.Remove(order) == true)
                    Forget(order);
            }
        }

        private static bool Allowed(LabBatch batch, out string message)
        {
            var plain = batch.Recipe();
            var mix = MixFor(batch);
            if (plain == null && mix == null || batch.OutputCount() is < 1 or > PillBatches.StackLimit)
            { message = "Check the saved recipe."; return false; }
            var gate = mix == null ? plain : LabRecipe.Restriction(mix.Composition);
            if (gate != null && !gate.Available(ClinicModule.Rank))
            { message = $"Requires {LabProducts.RequiredRank(gate)}."; return false; }
            message = "";
            return true;
        }
    }
}
