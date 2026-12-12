using System;
using System.Collections.Generic;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Market
{
    public readonly struct RivalProduct
    {
        public string Id { get; }
        public string Name { get; }
        public float Value { get; }
        public float Purity { get; }

        // For opaque mixer IDs only pass generated titles from our registered kind.
        public RivalProduct(MarketListing listing, float marketValue, string? generatedTitle = null)
        {
            if (OpioidCatalog.TryGetProduct(listing.ProductId, generatedTitle, out var tier, out int cuts) && cuts > 0)
            {
                Id = tier.ProductId;
                Name = "clean " + tier.DisplayName;
                Value = tier.BasePrice;
                Purity = (float)OpioidEconomyRules.Purity(cuts);
            }
            else
            {
                Id = listing.ProductId;
                Name = listing.Name;
                Value = marketValue;
                Purity = 1;
            }
        }
    }

    public sealed class PriceObservation
    {
        public int Day { get; set; }
        public float Price { get; set; }
        public string BuyerId { get; set; } = "";
    }

    public sealed class RivalDealer
    {
        public string District { get; set; } = "";
        public bool Introduced { get; set; }
        public RivalContest? Contest { get; set; }
        public int LastReportDay { get; set; } = -3;
        public int LastLossDay { get; set; } = -1;
        public int LastImpactMinute { get; set; } = -60;
        // Keep what each side actually learned separate from today's simulated quote.
        public Dictionary<string, PriceObservation> Leaks { get; set; } = new Dictionary<string, PriceObservation>();
        public Dictionary<string, PriceObservation> Reports { get; set; } = new Dictionary<string, PriceObservation>();

        public void HearPrice(string productId, float price, string sharedBuyer, int day)
        {
            if (price <= 0 || string.IsNullOrEmpty(sharedBuyer)) return;
            Leaks[productId] = new PriceObservation { Price = price, Day = day, BuyerId = sharedBuyer };
        }

        public float Quote(string productId, float baseValue, int day)
        {
            // A rival's own prices move every three days, independently of the
            // player's private asking price. Old tips stop influencing their offer.
            float value = Math.Max(1, baseValue);
            float quote = value * (.9f + Bucket(District, productId, day / 3) / 500f);
            if (Leaks.TryGetValue(productId, out var tip) && day >= tip.Day && day - tip.Day < 3)
                quote = Math.Min(quote, Math.Max(value * .75f, tip.Price * .95f));
            return Math.Max(1, (float)Math.Round(quote));
        }

        public void Observe(string productId, float price, string sharedBuyer, int day)
        {
            Reports[productId] = new PriceObservation { BuyerId = sharedBuyer, Day = day, Price = price };
            LastReportDay = day;
        }

        public bool Wins(string customerId, string productId, int day, float quote,
            float askingPrice, int reputation, MarketMember buyer, float purity = 1, float preference = 0)
        {
            if (buyer.Lost || !buyer.Unlocked || askingPrice <= 0 || quote <= 0) return false;
            float loyalty = (buyer.Trust - 50) * .004f + (reputation - 50) * .003f;
            float premium = (askingPrice - quote) / quote;
            float chance = Math.Clamp(.2f + .9f * premium - loyalty + .8f * (1 - purity) + preference, 0, .75f);
            // A customer makes one comparison per listing per day. Menu opens, ticks
            // and reloading a save cannot reroll a lost order.
            return Bucket(customerId, productId, day) < chance * 100;
        }

        private static int Bucket(string first, string second, int day)
        {
            // String.GetHashCode isn't stable between processes.
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in first) hash = (hash ^ c) * 16777619;
                foreach (char c in second) hash = (hash ^ c) * 16777619;
                hash = (hash ^ (uint)day) * 16777619;
                hash ^= hash >> 16;
                return (int)(hash % 100);
            }
        }
    }

    public sealed class RivalMarketState
    {
        public RivalDealer Westville { get; set; } = new RivalDealer { District = "Westville" };
        public RivalDealer Cartel { get; set; } = new RivalDealer();
        public string FirstDistrict { get; set; } = "";
        public int RetaliationMinute { get; set; } = -1;
        public string RetaliationTarget { get; set; } = "";

        public bool RecordSale(string district)
        {
            if (string.IsNullOrEmpty(district) || Cartel.District.Length > 0) return false;
            if (FirstDistrict.Length == 0) FirstDistrict = district;
            if (FirstDistrict == district) return false;
            Cartel.District = district == Westville.District ? FirstDistrict : district;
            return true;
        }

        public RivalDealer? InDistrict(string district) =>
            district == Westville.District ? Westville :
            district.Length > 0 && district == Cartel.District ? Cartel : null;

        public bool Attacked(RivalDealer dealer, int minute, string playerId)
        {
            if (string.IsNullOrEmpty(playerId) || dealer.District.Length == 0 ||
                minute - dealer.LastImpactMinute < 60) return false;
            if (dealer == Cartel)
            {
                if (RetaliationMinute >= 0) return false;
                RetaliationMinute = minute + 90;
                RetaliationTarget = playerId;
            }
            dealer.LastImpactMinute = minute;
            return true;
        }
    }
}
