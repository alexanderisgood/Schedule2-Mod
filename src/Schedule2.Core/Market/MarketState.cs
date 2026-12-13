using System;
using System.Collections.Generic;
using System.Linq;

namespace Schedule2.Core.Market
{
    // All timestamps use the 07:00-based clock returned by ClinicMemory.ToGameMinute.
    public sealed partial class MarketState
    {
        public const int RequiredRank = 7; // Hoodlum III
        public const int PostMinute = 60;
        private const int MinutesPerDay = 1440;

        public bool Joined { get; set; }
        public string GroupName { get; set; } = "Hyland Exchange";
        public int LastReferralDay { get; set; } = -3;
        public bool ShowPrices { get; set; } = true;
        public int Reputation { get; set; } = 50;
        public int PostDay { get; set; } = -1;
        public List<MarketListing> Listings { get; set; } = new List<MarketListing>();
        public Dictionary<string, MarketMember> Members { get; set; } = new Dictionary<string, MarketMember>();
        public List<string> News { get; set; } = new List<string>();
        public List<MarketMessage> Messages { get; set; } = new List<MarketMessage>();
        public int PostCreatedMinute { get; set; } = -1;
        public string LastCleanCustomer { get; set; } = "";

        public bool Join(int rank)
        {
            if (Joined || rank < RequiredRank) return false;
            Joined = true;
            return true;
        }

        public void SyncMembers(IEnumerable<KeyValuePair<string, string>> unlocked)
        {
            if (!Joined) return;
            foreach (var member in Members.Values) member.Unlocked = false;
            foreach (var entry in unlocked)
            {
                if (string.IsNullOrWhiteSpace(entry.Key)) continue;
                if (!Members.TryGetValue(entry.Key, out var member))
                    Members.Add(entry.Key, member = new MarketMember());
                member.Name = string.IsNullOrWhiteSpace(entry.Value) ? entry.Key : entry.Value;
                member.Unlocked = true;
            }
        }

        // Lost regulars still use the group's scheduler, which can withhold their orders.
        public bool IsMember(string customerId) =>
            Joined && Members.TryGetValue(customerId, out var member) && member.Unlocked;

        public int ActiveMemberCount() => Joined ? Members.Values.Count(m => m.Unlocked && !m.Lost) : 0;

        /// <summary>
        /// Returns true for the first post of the day or an explicit edit. Between edits
        /// keep quantities live, but never advertise a new item or price without a refresh.
        /// </summary>
        public bool RefreshPost(int minute, IEnumerable<MarketListing> markedForSale, bool manual = false,
            bool allowEarlyPost = false)
        {
            if (!Joined || minute < 0 || (!allowEarlyPost && minute % MinutesPerDay < PostMinute)) return false;
            int day = minute / MinutesPerDay;
            if (day < PostDay) return false;
            var stock = new Dictionary<string, MarketListing>();
            foreach (var item in markedForSale)
            {
                if (string.IsNullOrWhiteSpace(item.ProductId) || !(item.Price > 0) || float.IsInfinity(item.Price))
                    continue;
                stock[item.ProductId] = item;
            }
            if (day == PostDay && !manual)
            {
                foreach (var item in Listings)
                    item.Stock = stock.TryGetValue(item.ProductId, out var live) ? Math.Max(0, live.Stock) : 0;
                return false;
            }

            var post = new List<MarketListing>();
            foreach (var item in stock.Values)
            {
                post.Add(new MarketListing
                {
                    ProductId = item.ProductId,
                    Name = item.Name,
                    Stock = Math.Max(0, item.Stock),
                    Price = item.Price
                });
            }
            if (PostDay != day) PostCreatedMinute = minute;
            Listings = post;
            PostDay = day;
            return true;
        }

        // Keep a trickle of work even at zero reputation. Neutral starts at native scale.
        private float Scale(float minimum) => Reputation < 50
            ? minimum + (1 - minimum) * Reputation / 50f
            : Reputation / 50f;

        public float FrequencyMultiplier() => Joined ? Scale(.25f) : 1;
        public float SizeMultiplier() => Joined ? Scale(.5f) : 1;
        public float ReferralMultiplier() => Joined ? Scale(.1f) : 1;

        public void RecordCleanSale(string customerId, int minute = -1) =>
            RecordCleanSale(customerId, minute, genericReview: true);

        private void RecordCleanSale(string customerId, int minute, bool genericReview)
        {
            if (!IsMember(customerId)) return;
            var buyer = Members[customerId];
            buyer.CleanSales++;
            if (genericReview && (buyer.CleanSales == 1 || buyer.CleanSales % 4 == 0))
                Say(minute, buyer.Name, buyer.CleanSales == 1
                    ? "Mine was clean. Got exactly what I expected."
                    : "Been back a few times. Still good every time.");
            buyer.Trust = Math.Min(100, buyer.Trust + 9);
            buyer.Complaints = Math.Max(0, buyer.Complaints - 1);
            bool newVoice = LastCleanCustomer != customerId;
            LastCleanCustomer = customerId;
            // Repeating one friendly sale can restore basic confidence, but a strong
            // reputation needs independent recommendations across the group.
            ChangeReputation(newVoice ? 3 : Reputation < 50 ? 1 : 0);
            foreach (var peer in Members.Values.Where(member => member.Unlocked))
            {
                if (peer != buyer && newVoice && peer.Trust < 50)
                    peer.Trust = Math.Min(50, peer.Trust + 4);
                if (peer.Lost && peer.Trust >= 35 && Reputation >= 30)
                {
                    peer.Lost = false;
                    peer.Complaints = 0;
                    Announce($"{peer.Name} is ordering again after hearing good reports.", minute);
                }
                if (peer.Trust >= 45 && !peer.Lost) peer.Warned = false;
            }
        }

        public void RecordCaught(string customerId, int minute = -1) => Complaint(customerId, false, minute);
        public void RecordReaction(string customerId, int minute = -1) => Complaint(customerId, true, minute);

        private void Complaint(string customerId, bool reaction, int minute)
        {
            if (!IsMember(customerId)) return;
            var buyer = Members[customerId];
            buyer.Complaints++;
            int repeat = Math.Min(3, buyer.Complaints - 1);
            ChangeReputation(-(reaction ? 12 : 8) - repeat * 3);
            if (reaction)
            {
                string product = buyer.PendingReactionProductName;
                Say(minute, buyer.Name, product.Length > 0
                    ? $"{product} made me sick. I'm sitting this one out."
                    : "That last batch made me sick. I'm sitting this one out.", buyer.PendingReactionProductId, -1);
                buyer.PendingReactionProductId = buyer.PendingReactionProductName = "";
            }
            else Say(minute, buyer.Name, "Mine was cut. Anyone else have trouble with that batch?");
            foreach (var peer in Members.Values.Where(member => member.Unlocked))
            {
                bool direct = peer == buyer;
                int loss = direct ? (reaction ? 30 : 22) + repeat * 4 : reaction ? 5 : 3;
                peer.Trust = Math.Max(0, peer.Trust - loss);
                if (peer.Lost) continue;
                if (peer.Warned && peer.Trust <= 15 && direct)
                {
                    peer.Lost = true;
                    Announce($"{peer.Name} stopped ordering. Clean sales to different buyers can win them back.", minute);
                }
                else if (!peer.Warned && (direct || peer.Trust <= 30))
                {
                    peer.Warned = true;
                    if (direct) Announce($"{peer.Name} may stop ordering. Deliver clean batches to rebuild trust.", minute);
                }
            }
        }

        private void ChangeReputation(int amount) => Reputation = Math.Clamp(Reputation + amount, 0, 100);

        // Preserve old activity on disk. Only customer comments belong in the public thread.
        public IEnumerable<MarketMessage> Reviews() =>
            Messages.Where(message => message.Sender.Length > 0 && message.Sender != "You");

        public void Announce(string message, int minute = -1) => Say(minute, "", message);

        public void Say(int minute, string sender, string text, string productId = "", int opinion = 0)
        {
            // News remains readable by earlier saves. Its oldest entries may predate timestamps.
            News.Insert(0, sender.Length == 0 ? text : $"{sender}: {text}");
            Messages.Insert(0, new MarketMessage
                { Minute = minute, Sender = sender, Text = text, ProductId = productId, Opinion = opinion });
            if (News.Count > 12) News.RemoveRange(12, News.Count - 12);
            if (Messages.Count > 12) Messages.RemoveRange(12, Messages.Count - 12);
        }
    }
}
