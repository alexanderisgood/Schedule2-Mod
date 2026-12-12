using System.Collections.Generic;
using S1API.Internal.Abstraction;
using S1API.Saveables;

namespace Schedule2.Products
{
    public sealed class LabSaveData : Saveable
    {
        [SaveableField("Batches")]
        private Dictionary<string, Batch> _batches = new();

        [SaveableField("UnpressedPillBatches")]
        private Dictionary<string, BatchProducts.BatchDescriptor> _unpressed = new();

        internal static Dictionary<string, Batch>? Batches { get; private set; }
        internal static Dictionary<string, BatchProducts.BatchDescriptor>? Unpressed { get; private set; }

        public override SaveableLoadOrder LoadOrder => SaveableLoadOrder.BeforeBaseGame;

        protected override void OnCreated()
        {
            Batches = _batches;
            Unpressed = _unpressed;
        }

        protected override void OnLoaded()
        {
            OnCreated();
            PillBatches.Restore(_unpressed);
        }

        internal static void Reset()
        {
            Batches = null;
            Unpressed = null;
        }

        public sealed class Batch
        {
            public string StationId { get; set; } = "";
            public int ReadyAt { get; set; }
            public string? UnpressedId { get; set; }
            public int Quantity { get; set; }
        }
    }
}
