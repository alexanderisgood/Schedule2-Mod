namespace Schedule2.Core.Market
{
    public sealed class MarketMessage
    {
        public int Minute { get; set; } = -1;
        public string Sender { get; set; } = "";
        public string Text { get; set; } = "";
        public string ProductId { get; set; } = "";
        public int Opinion { get; set; }
    }

    public sealed class MarketListing
    {
        public string ProductId { get; set; } = "";
        public string Name { get; set; } = "";
        // Units on hand. Accepted orders are subtracted by MarketState.AvailableStock.
        public int Stock { get; set; }
        public float Price { get; set; }
    }

    public sealed class MarketMember
    {
        public string Name { get; set; } = "";
        public bool Unlocked { get; set; }
        public int Trust { get; set; } = 50;
        public int CleanSales { get; set; }
        public int Complaints { get; set; }
        public bool Warned { get; set; }
        public bool Lost { get; set; }
        public int NextOrderMinute { get; set; }
        public int LastReservationDay { get; set; } = -1;
        public string PendingReactionProductId { get; set; } = "";
        public string PendingReactionProductName { get; set; } = "";
    }

    internal enum PurchaseOpinion { Satisfied, NewFavourite, Weak, Different, PoorBlend }

    public enum MarketOrderStatus { Pending, Accepted, Declined, Expired, Fulfilled, Missed }

    public sealed class MarketOrder
    {
        public string Id { get; set; } = "";
        public string CustomerId { get; set; } = "";
        public string ProductId { get; set; } = "";
        public int Quantity { get; set; }
        public float Price { get; set; }
        public int CreatedMinute { get; set; }
        public int NativeOfferMinute { get; set; } = -1;
        public int DueDay { get; set; }
        public bool Reservation { get; set; }
        public MarketOrderStatus Status { get; set; }
        public BatchComposition? PromisedBatch { get; set; }
    }
}
