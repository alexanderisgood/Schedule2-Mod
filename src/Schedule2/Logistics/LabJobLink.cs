using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Schedule2.Core.Lab;
using Schedule2.Core.Market;
using Schedule2.Products;
using UnityEngine;
using Choice = Schedule2.Products.LabStations.Choice;
using LabDesk = Schedule2.Products.LabStations.LabDesk;

namespace Schedule2.Logistics
{
    // Only the host has station objects and saved orders. A guest gets menu rows
    // for one worker and requests recipes only for the selected supply shelf.
    internal sealed class LabMenu
    {
        public string Name = "", Site = "", Message = "", Error = "";
        public int Free;
        public Choice[] Stations = Array.Empty<Choice>(), Shelves = Array.Empty<Choice>(), Recipes = Array.Empty<Choice>();
        public string Equipment = "";
        public Card[] Jobs = Array.Empty<Card>();

        internal sealed class Card
        {
            public string Id = "", Station = "", Recipe = "", From = "", To = "", Note = "";
        }

        internal static LabMenu Serve(LabJobRequest request, Vector3? viewer)
        {
            var desk = LabDesk.Open(request.Worker, out string reason, viewer);
            if (desk == null) return new LabMenu { Error = reason };
            var menu = new LabMenu { Name = desk.Name, Site = desk.Site };
            if (request.Kind != LabActionKind.View && request.Site != desk.Site)
                return new LabMenu { Error = "The Chemist changed properties. Reopen Lab jobs." };
            if (request.Kind == LabActionKind.Stop)
            {
                var job = desk.Jobs.FirstOrDefault(o => o.Id == request.StopId);
                if (job == null) return new LabMenu { Error = "This assignment has already ended." };
                desk.Unassign(job);
                menu.Message = "Job stopped";
            }
            else if (request.Kind != LabActionKind.View)
            {
                var job = request.Resolve(desk.Worker, desk.Site, desk.Equipment(request.Station));
                if (job == null || desk.Free == 0)
                    return new LabMenu { Error = desk.Free == 0 ? "All station slots assigned." : "Station has changed." };
                if (request.Kind == LabActionKind.Recipes)
                {
                    if (!desk.Machines().Any(c => c.Id == job.Station))
                        return new LabMenu { Error = "Another Chemist has this station." };
                    menu.Equipment = job.Equipment;
                    menu.Recipes = desk.Recipes(job).ToArray();
                    return menu;
                }
                if (!desk.Assign(job))
                    return new LabMenu { Error = "Station, shelves or stock changed. Choose again." };
                menu.Message = "Station assigned";
            }

            if (request.Kind != LabActionKind.View)
            {
                desk = LabDesk.Open(request.Worker, out reason, viewer);
                if (desk == null) return new LabMenu { Error = reason };
            }
            menu.Free = desk.Free;
            menu.Jobs = desk.Jobs.Select(o => new Card
            {
                Id = o.Id, Station = desk.MachineName(o.Station), Recipe = desk.RecipeName(o),
                From = desk.RackName(o.Source), To = desk.RackName(o.Destination), Note = LabStations.JobNote(o)
            }).ToArray();
            if (desk.Free > 0)
            {
                menu.Stations = desk.Machines();
                if (menu.Stations.Length > 0) menu.Shelves = desk.Shelves();
            }
            return menu;
        }
    }

    internal static class LabJobLink
    {
        internal const char Channel = 'J';
        private static readonly Dictionary<int, (string Ticket, float At)> Last = new();
        private static readonly Dictionary<string, (GroupTransfer Transfer, Action<LabMenu> Apply)> Waiting = new();

        internal static void Reset() { Last.Clear(); Waiting.Clear(); }
        internal static void Cancel(string ticket) => Waiting.Remove(ticket);

        internal static void Send(LabJobRequest request, GroupTransfer transfer, Action<LabMenu> apply)
        {
            if (GameBridge.IsHost) { apply(LabMenu.Serve(request, null)); return; }
            Waiting[transfer.Ticket] = (transfer, apply);
            if (CoopLink.Send(null, Channel, request)) return;
            Waiting.Remove(transfer.Ticket);
            apply(new LabMenu { Error = "Unable to reach the host. Reopen Lab jobs." });
        }

        internal static void Receive(int? peer, string body)
        {
            if (!DispatchModule.Ready || GameBridge.IsHost != peer.HasValue) return;
            if (peer is int sender)
            {
                if (body.Length > 1500 || CoopLink.Read<LabJobRequest>(body) is not { } request ||
                    !request.Valid() || Last.TryGetValue(sender, out var prior) &&
                    (prior.Ticket == request.Ticket || Time.unscaledTime - prior.At < .08f) ||
                    CoopLink.PlayerFor(sender) is not { } player) return;
                Last[sender] = (request.Ticket, Time.unscaledTime);
                var reply = LabMenu.Serve(request, player.Position);
                var json = JsonConvert.SerializeObject(reply, Formatting.None);
                foreach (var part in GroupTransfer.Split(request.Ticket, json))
                    if (!CoopLink.Send(sender, Channel, part)) break;
                return;
            }
            if (Waiting.Count == 0 || CoopLink.Read<GroupTransfer.Part>(body) is not { Ticket: { Length: 32 } } response ||
                !Waiting.TryGetValue(response.Ticket, out var entry) || entry.Transfer.Receive(response) is not { } text ||
                CoopLink.Read<LabMenu>(text) is not { } menu) return;
            Waiting.Remove(response.Ticket);
            entry.Apply(menu);
        }
    }
}
