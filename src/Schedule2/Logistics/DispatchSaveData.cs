using System.Collections.Generic;
using S1API.Internal.Abstraction;
using S1API.Saveables;
using Schedule2.Core.Logistics;

namespace Schedule2.Logistics
{
    public sealed class DispatchSaveData : Saveable
    {
        [SaveableField("Drivers")]
        private List<DeliveryDriver> _drivers = new();

        private static readonly SaveBinding<DispatchSaveData> Binding = new(data => data._drivers = new());
        internal static List<DeliveryDriver>? Drivers => Binding.Current?._drivers;
        protected override void OnCreated() => Binding.Created(this);
        protected override void OnLoaded() => Binding.Loaded(this);

        internal static void Reset() => Binding.Leave();

        internal static bool DriverReserves(string dock) =>
            Drivers?.Exists(driver => driver.Job is { } job && BayReservation.ForDriver(
                dock, job.PickupId, job.DestinationId, job.PickedUp, job.DealerDelivery)) == true;

        public sealed class DeliveryDriver
        {
            public string Id { get; set; } = "";
            public string VehicleId { get; set; } = "";
            public Delivery? Job { get; set; }
            public Delivery? LastDelivery { get; set; }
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
            public bool PickupNotified { get; set; }
            public bool DropNotified { get; set; }

            // Observations of this tick only. No stale arrival or trunk
            // reading when a save loads or a finished order is repeated.
            internal bool AtBay, HandingOver;
            internal int Aboard;
            internal readonly DockWait PickupWait = new(), DropWait = new();
            internal int Remaining => RemainingQuantity ?? Quantity;

            internal Delivery Order() => new()
            {
                PickupId = PickupId, DestinationId = DestinationId,
                DealerDelivery = DealerDelivery, DockRun = DockRun,
                ItemId = ItemId, ItemName = ItemName, Variant = Variant,
                HasProductVariant = HasProductVariant, Quantity = Quantity
            };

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
