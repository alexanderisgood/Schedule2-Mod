using System;

namespace Schedule2.Core.Lab
{
    public enum LabActionKind { View, Recipes, Assign, Stop }

    // A menu selection carries IDs only. The host resolves the worker, station
    // type and slot budget again at commit and creates the durable order ID.
    public sealed class LabJobRequest
    {
        public LabActionKind Kind;
        public string Ticket = "", Worker = "", Site = "", Station = "", Source = "",
            Destination = "", Input = "", StopId = "";

        private static bool Key(string id) => Guid.TryParseExact(id, "D", out var key) && key != Guid.Empty;

        public bool Valid()
        {
            if (!Guid.TryParseExact(Ticket, "N", out var ticket) || ticket == Guid.Empty ||
                Worker is not { Length: > 0 and <= 128 }) return false;
            if (Kind == LabActionKind.View) return true;
            if (Site is not { Length: > 0 and <= 128 }) return false;
            if (Kind == LabActionKind.Stop) return Key(StopId);
            return Key(Station) && Key(Source) && Station != Source &&
                (Kind == LabActionKind.Recipes || Kind == LabActionKind.Assign &&
                    Key(Destination) && Destination != Station && Input is { Length: > 0 and <= 192 });
        }

        public LabOrder? Resolve(string worker, string site, string equipment)
        {
            if (Kind is not (LabActionKind.Assign or LabActionKind.Recipes) || !Valid() ||
                Worker != worker || Site != site ||
                equipment != LabRecipe.BlotterStation && equipment != LabRecipe.PillPress) return null;
            var order = new LabOrder
            {
                Id = Guid.NewGuid().ToString(), Chemist = worker, Site = site,
                Equipment = equipment, Station = Station, Source = Source
            };
            if (Kind == LabActionKind.Recipes) return order;
            order.Input = Input;
            order.Destination = Destination;
            return order.Valid ? order : null;
        }
    }
}
