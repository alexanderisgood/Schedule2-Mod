using System;
using System.Linq;

namespace Schedule2.Core.Market
{
    public sealed partial class MarketState
    {
        public void RecordFeedback(string customerId, CustomerDependence history, string productId, string displayName,
            BatchComposition batch, bool clean, bool reaction, int minute, string? customerName = null)
        {
            // A substitution is reviewed under the promised listing.
            string? special = clean ? BlendRecipe.SpecialName(batch) : null;
            string name = special ?? (string.IsNullOrWhiteSpace(displayName) ? "That batch" : displayName);
            Members.TryGetValue(customerId, out var buyer);
            bool lovesProduct = HippieVisitors.Loves(productId) && HippieVisitors.Includes(customerId, customerName ?? buyer?.Name);
            var opinion = history.Review(customerId, productId, name, batch, clean, reaction, lovesProduct);
            if (!Joined || buyer == null || !buyer.Unlocked) return;
            if (history.WeakStreak >= 2)
            {
                // Leave existing native contracts alone. Delay only the next group request.
                buyer.NextOrderMinute = Math.Max(buyer.NextOrderMinute, minute + history.WeakStreak * MinutesPerDay);
            }
            if (reaction)
            {
                // The delayed complaint owns the review and trust loss for this sale.
                // The game keeps the earliest pending reaction across intervening sales.
                if (buyer.PendingReactionProductId.Length == 0)
                {
                    buyer.PendingReactionProductId = productId;
                    buyer.PendingReactionProductName = name;
                }
                return;
            }

            if (opinion is PurchaseOpinion.Weak or PurchaseOpinion.Different or PurchaseOpinion.PoorBlend)
            {
                string report = opinion switch
                {
                    PurchaseOpinion.Weak when history.WeakStreak >= 2 => $"{name} felt weak again. I'll wait a while.",
                    PurchaseOpinion.Weak => $"{name} felt a bit weak this time.",
                    PurchaseOpinion.Different => $"I ordered {name}. This wasn't what I expected.",
                    _ => $"The flavours in {name} just don't go together for me."
                };
                Say(minute, buyer.Name, report, productId, -1);
                return;
            }

            RecordCleanSale(customerId, minute, genericReview: false);
            bool favourite = opinion == PurchaseOpinion.NewFavourite;
            // Most regulars check in occasionally. Always announce a new favourite or
            // a named blend or visitor favourite on its first mention in this thread.
            if (!favourite && buyer.CleanSales != 1 && buyer.CleanSales % 4 != 0 &&
                (special == null && !lovesProduct || Messages.Any(m => m.Sender == buyer.Name && m.ProductId == productId))) return;
            string review = favourite ? $"{name} is my new favourite. Save me some next time." :
                lovesProduct ? $"I love {name}. Glad you had some while we're in town!" :
                WordOfMouth(buyer.Name, productId, minute) > 0 ? $"Tried {name} after seeing it here. Worth it." :
                history.FavouriteProductId == productId ? $"Back for {name}. Still my favourite." :
                !CustomerTaste.Matches(customerId, batch) ? $"{name} was just as advertised." :
                batch.Substances.Count > 1 ? $"I love a good blend. Try {name}." :
                $"I like mine pure. {name} hit the spot.";
            Say(minute, buyer.Name, review, productId, 1);
        }

        // Only the latest public opinion per peer counts. Old praise fades, and a
        // single enthusiastic member can't drown out everyone else by posting often.
        internal double WordOfMouth(string buyer, string productId, int minute)
        {
            int votes = Messages.Where(m => m.Sender != buyer && m.ProductId == productId &&
                    m.Opinion != 0 && m.Minute >= 0 && m.Minute <= minute && minute - m.Minute < 3 * MinutesPerDay)
                .GroupBy(m => m.Sender).Sum(g => Math.Sign(g.First().Opinion));
            return .14 * Math.Clamp(votes, -2, 2);
        }
    }
}
