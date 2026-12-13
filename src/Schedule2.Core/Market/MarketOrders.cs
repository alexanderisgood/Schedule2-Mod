using System;
using System.Collections.Generic;
using System.Linq;

namespace Schedule2.Core.Market
{
    public sealed partial class MarketState
    {
        public const int ReservationStart = 11 * 60; // 18:00
        public const int ReservationEnd = 17 * 60;   // midnight
        public List<MarketOrder> Orders { get; set; } = new List<MarketOrder>();
        public int NextOfferMinute { get; set; }
        public int OrderSequence { get; set; }

        public int Reserved(string productId) => Orders
            .Where(order => order.ProductId == productId && order.Status == MarketOrderStatus.Accepted)
            .Sum(order => order.Quantity);

        public int AvailableStock(string productId)
        {
            var item = Listings.FirstOrDefault(listing => listing.ProductId == productId);
            return item == null ? 0 : Math.Max(0, item.Stock - Reserved(productId));
        }

        // Only our products change the native-sized baseline. Use the posted
        // unit price, even when prices are hidden from the public conversation.
        private static (int Extra, int Limit, int Minutes, double Appeal) Demand(MarketListing item)
        {
            if (!item.ProductId.StartsWith("schedule2:", StringComparison.OrdinalIgnoreCase))
                return (0, int.MaxValue, 120, 0);
            return item.Price switch
            {
                <= 60 => (2, 14, 90, .08),
                <= 100 => (1, 12, 105, .04),
                <= 150 => (0, 8, 120, 0),
                <= 220 => (-1, 4, 155, -.06),
                <= 320 => (-2, 2, 185, -.12),
                _ => (-3, 1, 220, -.18)
            };
        }

        public void Advance(int minute)
        {
            if (!Joined || minute < 0) return;
            int day = minute / MinutesPerDay;
            foreach (var order in Orders)
            {
                if (order.Status == MarketOrderStatus.Pending && day > order.CreatedMinute / MinutesPerDay)
                    order.Status = MarketOrderStatus.Expired;
                if (order.Status != MarketOrderStatus.Accepted || day < order.DueDay ||
                    day == order.DueDay && (!order.Reservation || minute % MinutesPerDay < ReservationEnd)) continue;
                if (!order.Reservation)
                {
                    order.Status = MarketOrderStatus.Expired;
                    continue;
                }
                order.Status = MarketOrderStatus.Missed;
                ChangeReputation(-8);
                if (Members.TryGetValue(order.CustomerId, out var buyer))
                {
                    buyer.Trust = Math.Max(0, buyer.Trust - 15);
                    Announce($"{buyer.Name} didn't get their reservation. Street rep fell.", minute);
                }
            }
            Orders.RemoveAll(order => day - order.DueDay > 2);
        }

        /// <summary>
        /// Emit at most one new request per call, with all cooldowns persisted before
        /// returning. Availability and product preferences come from the live customer.
        /// </summary>
        public MarketOrder? NextOrder(int minute, Func<string, bool> available, Func<string, string, bool>? likes = null,
            Func<MarketOrder, bool>? offerImmediately = null, Func<string, string, double>? preference = null,
            Func<string, BatchComposition?>? composition = null)
        {
            Advance(minute);
            int day = minute / MinutesPerDay;
            bool scheduled = offerImmediately == null;
            if (!Joined || minute < 0 || PostDay != day) return null;
            if (scheduled && (minute < NextOfferMinute ||
                minute % MinutesPerDay < PostMinute || minute % MinutesPerDay >= 16 * 60)) return null;

            var stock = Listings.Where(item => AvailableStock(item.ProductId) > 0).ToList();
            if (stock.Count == 0) return null;
            // When the last regular leaves, allow occasional small "second chance"
            // requests. A lost buyer otherwise waits for good reports from peers.
            bool lastChance = !Members.Values.Any(member => member.Unlocked && !member.Lost);
            var buyers = Members.Where(entry => entry.Value.Unlocked && (!entry.Value.Lost || lastChance)
                && (!scheduled || minute >= entry.Value.NextOrderMinute))
                .OrderBy(entry => entry.Value.NextOrderMinute);
            foreach (var entry in buyers)
            {
                string id = entry.Key;
                var buyer = entry.Value;
                if (Orders.Any(order => order.CustomerId == id && (order.Status == MarketOrderStatus.Pending ||
                    order.Status == MarketOrderStatus.Accepted)) || !available(id)) continue;
                var choices = stock.Where(item => likes == null || likes(id, item.ProductId)).ToList();
                if (choices.Count == 0) continue;
                // Leave room for occasional discoveries alongside familiar products.
                bool explore = OrderSequence % 4 == 3;
                if (choices.Count > 1 && !explore)
                {
                    var scores = choices.Select(item => (preference?.Invoke(id, item.ProductId) ?? 0) +
                        Demand(item).Appeal + WordOfMouth(buyer.Name, item.ProductId, minute)).ToArray();
                    double best = scores.Max();
                    choices = choices.Where((item, index) => best - scores[index] <= .10).ToList();
                }

                var item = choices[(explore ? OrderSequence / 4 : OrderSequence) % choices.Count];
                var demand = Demand(item);
                int units = AvailableStock(item.ProductId);
                int usual = Math.Clamp((int)Math.Round((2 + OrderSequence % 3 + demand.Extra) * SizeMultiplier()),
                    1, demand.Limit);
                bool reserve = scheduled && buyer.Trust >= 75 && buyer.CleanSales >= 3 && Reputation >= 50 &&
                    (buyer.LastReservationDay < 0 || day - buyer.LastReservationDay >= 3) &&
                    Math.Min(units, demand.Limit) >= usual + 2 && !HippieVisitors.Includes(id, buyer.Name);
                if (reserve) buyer.LastReservationDay = day;
                var order = new MarketOrder
                {
                    Id = $"group-{++OrderSequence}",
                    CustomerId = id,
                    ProductId = item.ProductId,
                    PromisedBatch = composition?.Invoke(item.ProductId),
                    Price = item.Price,
                    Quantity = lastChance ? 1 : Math.Min(units, Math.Min(demand.Limit, reserve ? usual * 2 : usual)),
                    Reservation = reserve,
                    CreatedMinute = minute,
                    DueDay = day + (reserve ? 1 : 0)
                };
                // A forced offer still needs a real, available buyer. A failed native
                // offer must leave no phantom order or changes to existing cooldowns.
                if (offerImmediately != null && !offerImmediately(order)) continue;
                Orders.Add(order);
                NextOfferMinute = minute + (int)Math.Ceiling(demand.Minutes / FrequencyMultiplier());
                int cooldown = buyer.Warned ? 2 * MinutesPerDay : MinutesPerDay;
                buyer.NextOrderMinute = minute + (lastChance ? MinutesPerDay :
                    (int)Math.Ceiling(cooldown * (demand.Minutes / 120d) / FrequencyMultiplier()));
                return order;
            }
            return null;
        }

        // A transport failure is not a rejection. Keep the ID unique on retry.
        public bool DropPending(string orderId)
        {
            var order = Orders.FirstOrDefault(candidate => candidate.Id == orderId);
            if (order == null || order.Status != MarketOrderStatus.Pending) return false;
            if (Members.TryGetValue(order.CustomerId, out var buyer))
            {
                buyer.NextOrderMinute = order.CreatedMinute;
                if (order.Reservation) buyer.LastReservationDay = -1;
            }
            if (order == Orders.Last()) NextOfferMinute = order.CreatedMinute;
            return Orders.Remove(order);
        }

        public bool Respond(string orderId, bool accept, int minute)
        {
            Advance(minute);
            var order = Orders.FirstOrDefault(candidate => candidate.Id == orderId);
            if (!Joined || order == null || order.Status != MarketOrderStatus.Pending ||
                minute < order.CreatedMinute) return false;
            if (accept && AvailableStock(order.ProductId) < order.Quantity) return false;
            order.Status = accept ? MarketOrderStatus.Accepted : MarketOrderStatus.Declined;
            return true;
        }

        public bool RecordDelivery(string customerId, string productId, int quantity, int minute)
        {
            Advance(minute);
            if (!Joined || quantity <= 0) return false;
            var order = Orders.FirstOrDefault(candidate => candidate.CustomerId == customerId &&
                candidate.Status == MarketOrderStatus.Accepted && candidate.ProductId == productId &&
                (!candidate.Reservation || minute % MinutesPerDay >= ReservationStart) &&
                candidate.DueDay == minute / MinutesPerDay && quantity >= candidate.Quantity);
            if (order == null) return false;
            order.Status = MarketOrderStatus.Fulfilled;
            if (order.Reservation)
            {
                ChangeReputation(5);
                if (Members.TryGetValue(customerId, out var buyer))
                {
                    buyer.Trust = Math.Min(100, buyer.Trust + 10);
                    Announce($"{buyer.Name} got their reservation on time. Street rep rose.", minute);
                }
            }
            return true;
        }

        public void RecordSale(string customerId, string productId, int quantity, int minute, bool cut, bool caught, bool reaction)
        {
            if (!Joined || quantity <= 0) return;
            if (caught)
            {
                RecordCaught(customerId, minute);
                return;
            }
            RecordDelivery(customerId, productId, quantity, minute);
            if (reaction) RecordReaction(customerId, minute);
            else if (!cut) RecordCleanSale(customerId, minute);
        }
    }
}
