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

        [SaveableField("ChemistOrders")]
        private List<LabOrder> _orders = new();

        [SaveableField("UnpressedPillBatches")]
        private Dictionary<string, BatchProducts.BatchDescriptor> _unpressed = new();

        private static readonly SaveBinding<LabSaveData> Binding = new(data =>
        {
            data._batches = new();
            data._orders = new();
            data._unpressed = new();
        });
        internal static Dictionary<string, LabBatch>? Batches => Binding.Current?._batches;
        internal static List<LabOrder>? Orders => Binding.Current?._orders;
        private static readonly Dictionary<string, BatchProducts.BatchDescriptor> Received = new();
        internal static Dictionary<string, BatchProducts.BatchDescriptor>? Unpressed =>
            GameBridge.IsHost ? Binding.Current?._unpressed : Received;

        public override SaveableLoadOrder LoadOrder => SaveableLoadOrder.BeforeBaseGame;

        protected override void OnCreated() => Binding.Created(this);

        protected override void OnLoaded()
        {
            _orders ??= new List<LabOrder>();
            _orders.RemoveAll(o => o == null || !o.Valid);
            Binding.Loaded(this);
            PillBatches.Restore(_unpressed);
        }

        internal static void Reset()
        {
            Binding.Leave();
            Received.Clear();
        }
    }
}
