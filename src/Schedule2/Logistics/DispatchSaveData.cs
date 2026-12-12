using System.Collections.Generic;
using S1API.Internal.Abstraction;
using S1API.Saveables;

namespace Schedule2.Logistics
{
    public sealed class DispatchSaveData : Saveable
    {
        [SaveableField("Drivers")]
        private List<DeliveryDriver> _drivers = new();

        internal static List<DeliveryDriver>? Drivers { get; private set; }

        protected override void OnCreated() => Drivers = _drivers;
        protected override void OnLoaded() => Drivers = _drivers;

        internal static void Reset() => Drivers = null;

        public sealed class DeliveryDriver
        {
            public string Id { get; set; } = "";
            public string VehicleId { get; set; } = "";
            public Delivery? Job { get; set; }
            public string LastUpdate { get; set; } = "";
        }

        public sealed class Delivery
        {
            public string PickupId { get; set; } = "";
            public string DestinationId { get; set; } = "";
            public bool DealerDelivery { get; set; }
            public bool DockRun { get; set; }
            public string ItemId { get; set; } = "";
            public string ItemName { get; set; } = "";
            public string Variant { get; set; } = "";
            public bool HasProductVariant { get; set; }
            public int Quantity { get; set; }
            public int? RemainingQuantity { get; set; }
            public int Loaded { get; set; }
            public bool PickedUp { get; set; }
            public int CargoAtArrival { get; set; } = -1;

            internal int Remaining => RemainingQuantity ?? Quantity;

            internal void RestoreProgress()
            {
                if (RemainingQuantity.HasValue) return;
                // Older in-flight jobs only recorded what was still in the trunk.
                if (PickedUp) Quantity = Loaded;
                RemainingQuantity = Quantity;
            }

            internal void Unload(int quantity)
            {
                RemainingQuantity = Remaining - quantity;
                Loaded -= quantity;
                PickedUp = Loaded > 0;
            }
        }
    }
}
