using System;
using System.Collections.Generic;
using System.Linq;

namespace Schedule2.Core.Logistics
{
    public enum BayState { Free, Parked, Inbound, Blocked, Load, Unload }
    public enum RunStage { Idle, Pickup, Load, Deliver, Unload, Handoff, Wages, MissingVehicle }

    // Display data only. Never replicate save objects, vehicle keys or inventory slots.
    public sealed class DispatchBoard
    {
        public string Lift = "";
        public Bay[] Bays = Array.Empty<Bay>();
        public Run[] Drivers = Array.Empty<Run>();
        public Staff[] Crew = Array.Empty<Staff>();

        public sealed class Staff
        {
            public string? ChemistId;
            public string Name = "", Site = "", Role = "", Note = "";
            public bool Bunker, Unpaid, Issue;
            public bool NeedsHelp() => Unpaid || Issue;
        }

        public sealed class Bay
        {
            public int Number;
            public string Name = "", Vehicle = "", Driver = "";
            public BayState State;
            public string Caption() => State switch
            {
                BayState.Free => "Free",
                BayState.Parked => "Parked",
                BayState.Inbound => "Inbound",
                BayState.Blocked => "Blocked",
                BayState.Load => "Load",
                _ => "Unload"
            };
        }

        public sealed class Run
        {
            public string Key = "", Driver = "", Vehicle = "", Pickup = "", Drop = "", Cargo = "", Status = "";
            public RunStage Stage;
            public int Quantity, Aboard, Delivered;
            public string Caption() => Stage switch
            {
                RunStage.Idle => "Idle",
                RunStage.Pickup => "To pickup",
                RunStage.Load => "Loading",
                RunStage.Deliver => "In transit",
                RunStage.Unload => "Unload",
                RunStage.Handoff => "Handoff",
                RunStage.Wages => "Wages",
                _ => "No vehicle"
            };
            public bool AtDrop => Stage is RunStage.Handoff or RunStage.Unload || Delivered > 0;
            public int Progress() => AtDrop ? Delivered : Aboard;
        }

        public static int Number(string key)
        {
            const string prefix = "garage-bay-";
            if (!key.StartsWith(prefix, StringComparison.Ordinal) || key.Length != prefix.Length + 2) return 0;
            int tens = key[prefix.Length] - '0', units = key[prefix.Length + 1] - '0';
            if ((uint)tens > 9 || (uint)units > 9) return 0;
            int n = tens * 10 + units;
            return n is >= 1 and <= GarageLayout.BayCount ? n : 0;
        }

        public static string Clean(string? value, int limit)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            string text = value!.Trim().Replace('\n', ' ').Replace('\r', ' ').Replace('<', '‹').Replace('>', '›');
            if (text.Length <= limit) return text;
            int end = limit - 1;
            if (end > 0 && char.IsHighSurrogate(text[end - 1])) end--;
            return text.Substring(0, end) + "…";
        }

        public bool Valid()
        {
            if (Lift == null || Lift.Length > 32 || Bays == null || Bays.Length > GarageLayout.BayCount ||
                Drivers == null || Drivers.Length > 128 || Crew == null || Crew.Length > 128) return false;
            foreach (var member in Crew)
                if (member == null || member.Name is not { Length: > 0 and <= 60 } ||
                    member.Site is not { Length: <= 60 } || member.Role is not { Length: <= 32 } ||
                    member.ChemistId != null && (member.Role != "Chemist" || member.ChemistId.Length is 0 or > 128) ||
                    member.Note is not { Length: <= 120 }) return false;
            var seen = new HashSet<int>();
            foreach (var bay in Bays)
                if (bay == null || bay.Number is < 1 or > GarageLayout.BayCount || !seen.Add(bay.Number) ||
                    (uint)bay.State > (uint)BayState.Unload || bay.Name is not { Length: <= 30 } ||
                    bay.Driver is not { Length: <= 60 } || bay.Vehicle is not { Length: <= 60 }) return false;
            return Drivers.All(r => r != null && r.Key is { Length: > 0 and <= 96 } && (uint)r.Stage <= (uint)RunStage.MissingVehicle &&
                r.Driver is { Length: > 0 and <= 60 } && r.Vehicle is { Length: <= 60 } &&
                r.Pickup is { Length: <= 100 } && r.Drop is { Length: <= 100 } &&
                r.Cargo is { Length: <= 120 } && r.Status is { Length: <= 200 } &&
                r.Quantity >= 0 && r.Delivered >= 0 && r.Delivered <= r.Quantity &&
                r.Aboard >= 0 && r.Aboard <= r.Quantity - r.Delivered);
        }
    }

    public static class LoadPlan
    {
        // Stock already in the van is part of the order. Only the remainder
        // needs free slots. An unknown native capacity must not lock the UI.
        public static int Limit(int available, int aboard, int? free)
        {
            if (available <= 0) return 0;
            if (!free.HasValue) return available;
            return (int)Math.Min(available, (long)Math.Max(0, aboard) + Math.Max(0, free.Value));
        }

        public static BayState State(bool occupied, bool assigned, bool blocked, bool arrived, bool unloading)
        {
            if (!assigned) return occupied ? BayState.Parked : BayState.Free;
            if (blocked) return BayState.Blocked;
            if (!arrived) return BayState.Inbound;
            return unloading ? BayState.Unload : BayState.Load;
        }
    }

    // Give a Handler time to work. Restart the wait after progress, walking
    // away from a dock or pausing a run. The save stores only sent notices.
    public sealed class DockWait
    {
        private int _remaining = -1;
        private float _last, _since;

        public bool Due(float now, int remaining)
        {
            if (remaining < 1 || remaining != _remaining || now < _last || now - _last > 2f)
                _since = now;
            _last = now;
            _remaining = remaining;
            return remaining > 0 && now - _since >= 15f;
        }
    }
}
