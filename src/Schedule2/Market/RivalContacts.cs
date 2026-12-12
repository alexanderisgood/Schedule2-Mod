using System;
using System.Linq;
using S1API.Entities;
using S1API.Messaging;
using Schedule2.Clinic;

namespace Schedule2.Market
{
    internal static partial class RivalMarket
    {
        internal static void Introduce(NPC npc)
        {
            try
            {
                if (!CustomerMarket.Ready || CustomerMarket.Group is not { Joined: true } ||
                    CustomerMarket.Rivals?.InDistrict(npc.Region.ToString()) is not { } dealer) return;
                if (!npc.Relationship.IsUnlocked)
                    npc.Relationship.Unlock(NPCRelationship.UnlockType.DirectApproach, notify: true);
                if (!npc.Relationship.IsUnlocked || GameBridge.GetMember(npc, "S1NPC") is not { } native ||
                    GameBridge.GetMember(native, "MSGConversation") == null || dealer.Introduced) return;
                SendReplies(npc, npc is EllisWard
                    ? "Ellis here. If you want to talk prices, leave the group out of it."
                    : "Nico. You've got my number now. Let's keep our business between us.");
                dealer.Introduced = true;
            }
            catch (Exception ex) { Logger.Warning($"Rival contact unavailable: {ex.GetBaseException().Message}"); }
        }

        private static void SendReplies(NPC npc, string text)
        {
            var replies = new[]
            {
                new Response { Label = "s2_rival_where", Text = "Show me on the map" },
                new Response { Label = "s2_rival_price", Text = "What's your price?" },
                new Response { Label = "s2_rival_news", Text = "Heard anything about me?" }
            };
            foreach (var reply in replies) RestoreReply(npc, reply);
            npc.SendTextMessage(text, replies);
        }

        internal static void RestoreReply(NPC npc, Response reply)
        {
            string label = reply.Label;
            if (label is "s2_rival_where" or "s2_rival_price" or "s2_rival_news")
                reply.OnTriggered = () => Answer(npc, label);
        }

        private static void Answer(NPC npc, string label)
        {
            if (!CustomerMarket.Ready || CustomerMarket.Group is not { Joined: true } market ||
                CustomerMarket.Rivals?.InDistrict(npc.Region.ToString()) is not { Introduced: true } dealer) return;
            string text;
            int day = ClinicModule.Now / 1440;
            if (label == "s2_rival_where")
            {
                if (!npc.IsVisible || !npc.IsConscious) text = "Can't meet right now.";
                else
                {
                    var marker = DealerPin(npc);
                    if (marker is { IsVisible: false } && dealer.Contest is { } active &&
                        Meetings.TryGetValue(active.OrderId, out var meeting)) marker = meeting.Pin;
                    string status = npc.Movement.IsMoving ? $"I'm on the move in {npc.Region}." : $"I'm {Nearby(npc)}.";
                    text = $"{status} Look for {marker?.Label ?? npc.FullName} on the map.";
                    OpenPin(marker);
                }
            }
            else if (label == "s2_rival_news")
                text = dealer.Leaks.Values.Any(tip => day >= tip.Day && day - tip.Day < 3)
                    ? "One of our regulars showed me your prices. You might want to keep those private."
                    : market.Reputation < 40 ? "Your regulars are asking around. Might want to check on them."
                    : "Nobody's shown me your prices lately.";
            else if (dealer.Contest is { } contest)
                text = $"For {contest.ProductName}? ${contest.Quote:0} each. That's my offer today.";
            else if (market.Listings.FirstOrDefault(item => market.AvailableStock(item.ProductId) > 0) is { } listing &&
                Comparable(listing) is { Value: > 0 } product)
            {
                float quote = dealer.Quote(listing.ProductId, product.Value, day);
                text = $"I'm asking ${quote:0} for {product.Name} today. Ask again in a few days.";
            }
            else text = "Name something you've got in stock first. Then we can talk prices.";
            SendReplies(npc, text);
        }
    }
}
