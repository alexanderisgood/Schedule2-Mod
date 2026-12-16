using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Schedule2.Core.Logistics;
using Schedule2.Core.Market;
using UnityEngine;
using static Schedule2.Logistics.DispatchNative;

namespace Schedule2.Logistics
{
    // Both phone screens use the same view. Guests need neither a local copy
    // of the save nor a fully replicated employee, shop or loading dock.
    internal sealed class ManagerMenu
    {
        public string Site = "", Worker = "", Name = "", Floor = "", Message = "", Error = "";
        public bool Owned, Assigned, Paid;
        public ManagerBay[] Bays = Array.Empty<ManagerBay>();
        public sealed class Locker { public string Id = "", Label = ""; }
        public Locker[] Lockers = Array.Empty<Locker>();
        public string[] Shops = Array.Empty<string>();
        public int Capacity;
        public Dictionary<string, ManagerOrder.Listing> Listings = new();
    }

    internal static partial class ManagerService
    {
        internal static ManagerMenu Serve(ManagerRequest request, Vector3? viewer)
        {
            string site = request.Site;
            var menu = new ManagerMenu { Site = site };
            if (!GameBridge.IsHost || !DispatchModule.Ready || ManagerSaveData.Orders is not { } orders || !request.Valid())
                return new ManagerMenu { Error = "Waiting for the host's Manager data." };
            var property = Owned(site);
            if (property == null) return menu;
            menu.Owned = true;
            if (request.Kind == ManagerAction.Hire) menu.Message = Hire(site);
            var worker = Worker(property);
            if (worker == null) return menu;
            string id = menu.Worker = ReadString(worker, "ID");
            menu.Name = ReadString(worker, "FullName", "Manager");
            if (request.Kind is not (ManagerAction.View or ManagerAction.Hire) && id != request.Worker)
                return new ManagerMenu { Error = "The Manager changed. Reopen this property." };

            // Keep the host scheduler on all 24 docks. Only send the eight carts
            // in the selected view, and validate edits against that same floor.
            var bays = Bays(site).Where(b => site != ManagerOrder.Bunker ||
                GarageLayout.FloorForBay(b.BayNumber) == request.GarageFloor).ToArray();
            ManagerOrder? Job(string dock) => orders.FirstOrDefault(o => o != null && o.Site == site && o.Dock == dock);
            switch (request.Kind)
            {
                case ManagerAction.Call:
                    menu.Message = CallManager(site, id);
                    break;
                case ManagerAction.Lockers:
                    menu.Lockers = FreeLockers(site, id, viewer)
                        .Select(o => new ManagerMenu.Locker { Id = ReadString(o.Item, "GUID"), Label = o.Label })
                        .Where(o => Guid.TryParseExact(o.Id, "D", out var key) && key != Guid.Empty).ToArray();
                    break;
                case ManagerAction.Assign:
                    // Resolve on the host, then recheck ownership, availability and the employee's existing home.
                    var locker = Members(Native(property), "BuildableItems").OfType<Component>()
                        .FirstOrDefault(item => item != null && ReadString(item, "GUID") == request.Locker);
                    menu.Message = locker == null ? "Locker no longer available." : AssignLocker(site, id, locker);
                    break;
                case ManagerAction.Shops:
                    menu.Shops = ManagerSupply.Stores();
                    break;
                case ManagerAction.Catalog:
                    menu.Capacity = ManagerVan.Capacity;
                    menu.Listings = ManagerSupply.Read(request.Shop).Listings;
                    break;
                case ManagerAction.Save:
                case ManagerAction.Pause:
                case ManagerAction.Remove:
                    var job = Job(request.Dock);
                    if (!bays.Any(b => b.Id == request.Dock) || !request.Matches(job))
                        menu.Message = "Bay changed. Check the current order before editing.";
                    else if (request.Kind == ManagerAction.Pause)
                        job!.Pause();
                    else if (request.Kind == ManagerAction.Remove)
                    {
                        job!.Remove();
                        if (ManagerVan.CanForget(job)) orders.Remove(job);
                        menu.Message = "Order removed. No more repeats.";
                    }
                    else
                    {
                        menu.Message = Save(site, id, request.Dock, request.Shop, request.Cart);
                        if (menu.Message.Length == 0)
                            menu.Message = "Order saved. Repeats 30 game minutes after the van leaves.";
                    }
                    break;
            }
            var home = Home(worker);
            menu.Assigned = home != null;
            if (home != null) menu.Floor = Floor(site, home);
            menu.Paid = GameBridge.GetMember(worker, "PaidForToday") is true;
            menu.Bays = bays.Select((bay, index) => ManagerBay.Capture(bay.Id,
                bay.BayNumber > 0 ? bay.BayName : $"Dock {index+1} · {bay.BayName}", id, Job(bay.Id))).ToArray();
            return menu;
        }
    }

    internal static class ManagerLink
    {
        internal const char Channel = 'O';
        private static readonly Dictionary<int, Queue<(string Ticket, float At)>> Recent = new();
        private static readonly Dictionary<string, (GroupTransfer Transfer, Action<ManagerMenu> Apply)> Waiting = new();

        internal static void Reset() { Recent.Clear(); Waiting.Clear(); }
        internal static void Cancel(string ticket) => Waiting.Remove(ticket);

        internal static void Send(ManagerRequest request, GroupTransfer transfer, Action<ManagerMenu> apply)
        {
            request.Ticket = transfer.Ticket;
            if (GameBridge.IsHost) { apply(ManagerService.Serve(request, null)); return; }
            Waiting[transfer.Ticket] = (transfer, apply);
            if (CoopLink.Send(null, Channel, request)) return;
            Cancel(transfer.Ticket);
            apply(new ManagerMenu { Error = "Could not reach the host. Reopen Managers." });
        }

        internal static void Receive(int? peer, string body)
        {
            // CoopLink has already checked that the queued connection is still current.
            if (!DispatchModule.Ready || GameBridge.IsHost != peer.HasValue) return;
            if (peer is int sender)
            {
                if (body.Length >= CoopLink.MaxLength || CoopLink.Read<ManagerRequest>(body) is not { } request ||
                    !request.Valid() || CoopLink.PlayerFor(sender) is not { } player) return;
                // A status poll and a tap can arrive in the same network frame.
                // Limit bursts per player without dropping the second action.
                if (!Recent.TryGetValue(sender, out var queue)) Recent[sender] = queue = new();
                float now = Time.unscaledTime;
                while (queue.Count > 0 && now - queue.Peek().At >= 1f) queue.Dequeue();
                if (queue.Count >= 8 || queue.Any(item => item.Ticket == request.Ticket)) return;
                queue.Enqueue((request.Ticket, now));
                var reply = new ManagerMenu();
                try { reply = ManagerService.Serve(request, player.Position); }
                catch (Exception error)
                {
                    UI.ClinicUI.ReportFailure("Manager request", error);
                    reply.Error = "Check the roster and orders before retrying.";
                }
                string json = JsonConvert.SerializeObject(reply, Formatting.None);
                foreach (var part in GroupTransfer.Split(request.Ticket, json))
                    if (!CoopLink.Send(sender, Channel, part)) break;
                return;
            }
            if (Waiting.Count == 0 || CoopLink.Read<GroupTransfer.Part>(body) is not { Ticket: { Length: 32 } } partReply ||
                !Waiting.TryGetValue(partReply.Ticket, out var entry) || entry.Transfer.Receive(partReply) is not { } text ||
                CoopLink.Read<ManagerMenu>(text) is not { } menu) return;
            Cancel(partReply.Ticket);
            entry.Apply(menu);
        }
    }
}
