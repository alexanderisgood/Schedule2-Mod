using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Schedule2.Core.Lab
{
    // Only durable intent is saved. A walk never owns any stock. On reload the
    // actual station contents and shelf counts decide which trip comes next.
    public sealed class LabOrder
    {
        public string Id { get; set; } = "";
        public string Chemist { get; set; } = "";
        public string Site { get; set; } = "";
        public string Station { get; set; } = "";
        public string Equipment { get; set; } = "";
        public string Source { get; set; } = "";
        public string Destination { get; set; } = "";
        public string Input { get; set; } = "";

        public bool Valid => !string.IsNullOrEmpty(Chemist) && !string.IsNullOrEmpty(Site) &&
            !string.IsNullOrEmpty(Input) && Key(Id) && Key(Station) && Key(Source) && Key(Destination) &&
            Station != Source && Station != Destination &&
            (Equipment == LabRecipe.PillPress && Input != LabRecipe.Cartridge ||
             Equipment == LabRecipe.BlotterStation && Input == LabRecipe.Cartridge);

        private static bool Key(string id) => Guid.TryParseExact(id, "D", out var guid) && guid != Guid.Empty;

        public bool CanAssign(IEnumerable<LabOrder> orders, int native, int limit) =>
            Valid && native >= 0 && native < limit && !orders.Any(o => o.Station == Station || o.Id == Id) &&
            orders.Count(o => o.Chemist == Chemist) < limit - native;

        public bool Matches(LabBatch batch) => Equipment == batch.StationId &&
            (batch.UnpressedId ?? batch.MixedInputId ?? batch.Recipe()?.Input) == Input;

        public LabStep Next(LabBatch? batch, int now, bool reserved)
        {
            if (!Valid || reserved) return LabStep.Busy;
            if (batch == null) return LabStep.Load;
            if (batch.OperatorOrder != Id || !Matches(batch)) return LabStep.Manual;
            return batch.ReadyAt > now ? LabStep.Running : LabStep.Store;
        }

        // Native slot callbacks can throw after changing a stack. Measure the
        // actual change before committing, even in that case.
        public bool Load(IDictionary<string, LabBatch> batches, LabBatch batch,
            int now, Func<int> available, Action<int> take)
        {
            if (!Valid || batches.ContainsKey(Station) || !Matches(batch) || batch.OperatorOrder != null ||
                batch.InputCount < 1 || batch.OutputCount() < 1) return false;
            int before = available();
            if (before < batch.InputCount) return false;
            try { take(batch.InputCount); }
            catch (TargetInvocationException) when (before - available() == batch.InputCount) { }
            if (before - available() != batch.InputCount) return false;
            if (Equipment == LabRecipe.BlotterStation) batch.ReadyAt = now + LabRecipe.Lsd.Minutes;
            else batch.BeginPress(now, false);
            batch.OperatorOrder = Id;
            batches.Add(Station, batch);
            return true;
        }

        // A stack may fit across several filtered slots. Keep only the amount
        // that hasn't actually landed on the shelf in the saved batch.
        public int Store(IDictionary<string, LabBatch> batches, LabBatch batch, int now,
            int capacity, Func<int> count, Action<int> put)
        {
            if (!batches.TryGetValue(Station, out var current) || !ReferenceEquals(batch, current) ||
                Next(batch, now, false) != LabStep.Store) return 0;
            int remaining = batch.OutputCount();
            int amount = Math.Min(capacity, remaining);
            if (amount <= 0) return 0;
            int before = count();
            try { put(amount); }
            catch (TargetInvocationException) when (count() > before) { }
            int accepted = Math.Clamp(count() - before, 0, amount);
            if (accepted == remaining) batches.Remove(Station);
            else if (accepted > 0) batch.Quantity = remaining - accepted;
            return accepted;
        }
    }

    public enum LabStep { Busy, Manual, Load, Running, Store }
}
