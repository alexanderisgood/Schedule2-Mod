using System;

namespace Schedule2.Core.Market
{
    // Persist the specific offer, never a Unity object or a player reply delegate.
    public sealed class RivalContest
    {
        public string OrderId { get; set; } = "";
        public string ProductName { get; set; } = "";
        public string BuyerNote { get; set; } = "";
        public BatchComposition? Composition { get; set; }
        public float Quote { get; set; }
        public int ReplyBy { get; set; }
        public int LeaveBy { get; set; }
        public int MeetingMinute { get; set; } = -1;
        public bool Passed { get; set; }
        public bool Witnessed { get; set; }

        public bool CanReply(int now) => !Passed && now < ReplyBy && MeetingMinute < 0;

        public bool TryMatch(MarketOrder order, int now, int available)
        {
            if (order.Id != OrderId || order.Status != MarketOrderStatus.Pending || order.Reservation ||
                now < order.CreatedMinute || !CanReply(now) || available < order.Quantity || !(Quote > 0)) return false;
            order.Price = Math.Min(order.Price, Quote);
            return true;
        }

        public bool TryMeet(MarketOrder order, int now)
        {
            if (order.Id != OrderId || order.Status != MarketOrderStatus.Pending || order.Reservation ||
                now < order.CreatedMinute || CanReply(now) || now >= LeaveBy || MeetingMinute >= 0) return false;
            MeetingMinute = now;
            order.Status = MarketOrderStatus.Declined;
            return true;
        }
    }
}
