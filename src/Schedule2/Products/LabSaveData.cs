using System.Collections.Generic;
using S1API.Internal.Abstraction;
using S1API.Saveables;
using Schedule2.Core.Lab;

namespace Schedule2.Products
{
    public sealed class LabSaveData : Saveable
    {
        [SaveableField("Batches")]
        private Dictionary<string, LabBatch> _batches = new();

        [SaveableField("UnpressedPillBatches")]
        private Dictionary<string, BatchProducts.BatchDescriptor> _unpressed = new();

        internal static Dictionary<string, LabBatch>? Batches { get; private set; }
        private static readonly Dictionary<string, BatchProducts.BatchDescriptor> Received = new();
        private static Dictionary<string, BatchProducts.BatchDescriptor>? _hostPackets;
        internal static Dictionary<string, BatchProducts.BatchDescriptor>? Unpressed =>
            GameBridge.IsHost ? _hostPackets : Received;

        public override SaveableLoadOrder LoadOrder => SaveableLoadOrder.BeforeBaseGame;

        protected override void OnCreated()
        {
            Batches = _batches;
            _hostPackets = _unpressed;
        }

        protected override void OnLoaded()
        {
            OnCreated();
            PillBatches.Restore(_unpressed);
        }

        internal static void Reset()
        {
            Batches = null;
            _hostPackets = null;
            Received.Clear();
        }
    }
}
