using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Entities;
using S1API.Map;
using S1API.Messaging;
using Schedule2.Clinic;
using Schedule2.Core.Market;
using Schedule2.Products;
using UnityEngine;
using UnityEngine.AI;

namespace Schedule2.Market
{
    internal static partial class RivalMarket
    {
        private sealed class Meeting
        {
            internal readonly Stop Stop;
            internal readonly Vector3 RivalPosition;
            internal MapPOI? Pin;
            internal Vector3? PreviousBuyerDestination;

            internal Meeting(Stop stop, Vector3 rivalPosition)
            {
                Stop = stop;
                RivalPosition = rivalPosition;
            }
        }

        private static readonly Dictionary<string, Meeting> Meetings = new Dictionary<string, Meeting>();
        private static readonly HashSet<string> Prompted = new HashSet<string>();

        private static void ResetMeetups()
        {
            foreach (var meeting in Meetings.Values) meeting.Pin?.Remove();
            Meetings.Clear();
            Prompted.Clear();
        }

        internal static bool IsContested(string id) => CustomerMarket.Rivals is { } rivals &&
            (rivals.Westville.Contest?.OrderId == id || rivals.Cartel.Contest?.OrderId == id);

        private static bool Outside(NPC npc) => npc.IsVisible && npc.IsConscious && !npc.IsInVehicle &&
            !npc.IsInBuilding && !npc.IsPanicking && !npc.Dialogue.IsDialogueInProgress;

        private static Meeting? FindMeeting(NPC rival, NPC buyer)
        {
            if (!Routes.TryGetValue(rival.ID, out var route)) return null;
            foreach (var stop in route.Stops.OrderBy(candidate =>
                (buyer.Position - candidate.Position).sqrMagnitude + (rival.Position - candidate.Position).sqrMagnitude * .25f))
            {
                if ((buyer.Position - stop.Position).sqrMagnitude > 80f * 80f ||
                    !buyer.Movement.CanGetTo(stop.Position)) continue;
                var approach = stop.Position + stop.Facing * 1.4f;
                if (!NavMesh.SamplePosition(approach, out var hit, .8f, NavMesh.AllAreas) ||
                    (hit.position - stop.Position).sqrMagnitude < .8f * .8f ||
                    !rival.Movement.CanGetTo(hit.position)) continue;
                return new Meeting(stop, hit.position);
            }
            return null;
        }

        internal static bool Competes(MarketState market, RivalMarketState rivals, NPC buyer, MarketListing listing,
            MarketOrder order, int now, bool playtest = false)
        {
            if (order.Reservation || !market.IsMember(buyer.ID) ||
                rivals.InDistrict(buyer.Region.ToString()) is not { Contest: null } dealer ||
                now - dealer.LastImpactMinute < 60) return false;
            var rival = dealer == rivals.Cartel ? Spawned<NicoCruz>() : Spawned<EllisWard>();
            if (rival == null || !Routes.ContainsKey(rival.ID)) return false;
            var product = Comparable(listing);
            if (product.Value <= 0) return false;
            int day = now / 1440;
            var offered = order.PromisedBatch ?? BatchProducts.Composition(order.ProductId);
            var rivalBatch = offered == null ? null : BatchComposition.Single(offered.Primary);
            var history = CustomerMarket.Dependence(buyer.ID);
            if (!playtest && history != null && history.LastRivalDay >= 0 && day - history.LastRivalDay < 2) return false;
            double preference = history != null && rivalBatch != null && offered != null
                ? history.Suitability(rivalBatch) - history.Suitability(offered) : 0;
            if (history?.Seller == rival.ID) preference += .04 * Math.Min(3, history.SellerStreak);
            float price = dealer.Quote(listing.ProductId, product.Value, day);
            if (!playtest && !dealer.Wins(buyer.ID, product.Id, day, price, listing.Price,
                market.Reputation, market.Members[buyer.ID], offered == null ? product.Purity : (float)offered.Share(offered.Primary),
                (float)preference)) return false;
            try
            {
                if (!Outside(rival) || !Outside(buyer) || !CheckReplies(buyer, order.Id, false) ||
                    FindMeeting(rival, buyer) == null) return false;
                var contest = new RivalContest
                {
                    OrderId = order.Id, ProductName = rivalBatch != null && offered != null && !rivalBatch.Matches(offered)
                        ? $"full-strength {BatchProducts.Name(rivalBatch.Primary)}" : product.Name,
                    Composition = rivalBatch,
                    BuyerNote = preference >= .09 ? "That's closer to what I usually buy. " : "",
                    Quote = price,
                    ReplyBy = now + 20, LeaveBy = now + 110
                };
                dealer.Contest = contest;
                Prompt(dealer, contest, order, rival, buyer);
                return true;
            }
            catch (Exception ex)
            {
                dealer.Contest = null;
                Prompted.Remove(order.Id);
                Logger.Warning($"Rival unavailable, keeping the normal order: {ex.GetBaseException().Message}");
                return false;
            }
        }

        internal static string PlaytestMeetup(MarketState group)
        {
            if (!CustomerMarket.Ready || !group.Joined || CustomerMarket.Rivals is not { } rivals)
                return "Join the group on the host first.";
            int now = ClinicModule.Now;
            var order = group.NextOrder(now, CustomerMarket.IsAvailable, offerImmediately: request =>
                NPC.Get(request.CustomerId) is { } buyer && Competes(group, rivals, buyer,
                    group.Listings.First(item => item.ProductId == request.ProductId), request, now, true),
                preference: CustomerMarket.ProductPreference, composition: BatchProducts.Composition);
            if (order == null)
                return "Need stock and a free outdoor buyer who can reach a rival meetup spot.";
            MarketMessages.Refresh();
            return $"Open {group.Members[order.CustomerId].Name}'s text. Pass to follow the meetup on the map.";
        }

        // S1API replaces the whole native response list when sending choices. Never
        // overwrite a live contract or another mod's responses, including after load.
        private static bool CheckReplies(NPC buyer, string id, bool clear)
        {
            if (GameBridge.GetMember(buyer, "S1NPC") is not { } native ||
                GameBridge.GetMember(native, "MSGConversation") is not { } thread) return false;
            if (GameBridge.GetMember(thread, "currentResponses") is not { } responses ||
                GameBridge.GetMember(responses, "Count") is not int count || count == 0) return true;
            var indexer = responses.GetType().GetProperty("Item", new[] { typeof(int) });
            for (int i = 0; i < count; i++)
            {
                if (indexer?.GetValue(responses, new object[] { i }) is not { } item ||
                    GameBridge.GetMember(item, "label") is not string label ||
                    (label != "s2_match_" + id && label != "s2_pass_" + id && label != "s2_map_" + id)) return false;
            }
            if (clear) thread.GetType().GetMethod("ClearResponses", new[] { typeof(bool) })
                ?.Invoke(thread, new object[] { false });
            return true;
        }

        private static void Prompt(RivalDealer dealer, RivalContest contest, MarketOrder order, NPC rival, NPC buyer)
        {
            float amount = Math.Min(order.Price, contest.Quote);
            int deadline = (contest.ReplyBy + 420) % 1440;
            string match = amount < order.Price ? $"Match ${amount:0.##} each" : $"Keep it at ${amount:0.##} each";
            buyer.SendTextMessage($"{rival.FirstName} offered {contest.ProductName} for ${contest.Quote:0} each. " +
                contest.BuyerNote +
                $"Can you do {order.Quantity} × ${amount:0.##} before {deadline / 60:00}:{deadline % 60:00}? " +
                $"Otherwise I'll meet {rival.FirstName}.", new[]
            {
                new Response { Label = "s2_match_" + order.Id, Text = match,
                    OnTriggered = () => Decide(dealer, contest, order, buyer, true) },
                new Response { Label = "s2_pass_" + order.Id, Text = "Pass",
                    OnTriggered = () => Decide(dealer, contest, order, buyer, false) }
            });
            Prompted.Add(order.Id);
        }

        private static void Decide(RivalDealer dealer, RivalContest contest, MarketOrder order, NPC buyer, bool match)
        {
            if (!CustomerMarket.Ready || CustomerMarket.Group is not { } market ||
                dealer.Contest != contest || !market.Orders.Contains(order)) return;
            int now = ClinicModule.Now;
            if (!contest.CanReply(now)) return;
            if (match && CustomerMarket.IsAvailable(buyer.ID) &&
                contest.TryMatch(order, now, market.AvailableStock(order.ProductId)))
            {
                Finish(dealer, contest, null);
                SendNormal(market, order, buyer, now);
            }
            else
            {
                contest.Passed = true;
                if (match) buyer.SendTextMessage("That order isn't available anymore. I'll check with the other seller.");
            }
            MarketMessages.Refresh();
        }

        private static void SendNormal(MarketState market, MarketOrder order, NPC? buyer, int now)
        {
            if (order.Status != MarketOrderStatus.Pending) return;
            try
            {
                if (buyer != null && CheckReplies(buyer, order.Id, true) && CustomerMarket.IsAvailable(order.CustomerId) &&
                    market.AvailableStock(order.ProductId) >= order.Quantity &&
                    CustomerMarket.OfferNativeOrder(buyer, order, now)) return;
            }
            catch (Exception ex) { Logger.Warning($"Could not restore order: {ex.GetBaseException().Message}"); }
            market.DropPending(order.Id);
        }

        private static void UpdateMeetup(int now, MarketState market, RivalDealer dealer, NPC? rival)
        {
            if (dealer.Contest is not { } contest) return;
            var order = market.Orders.FirstOrDefault(candidate => candidate.Id == contest.OrderId);
            NPC? buyer = null;
            try
            {
                if (order != null) buyer = NPC.Get(order.CustomerId);
                if (order == null || now >= contest.LeaveBy || buyer == null ||
                    rival == null || !Routes.ContainsKey(rival.ID) || !Outside(rival) || !Outside(buyer) ||
                    !CustomerMarket.IsAvailable(buyer.ID) || !market.IsMember(buyer.ID) ||
                    market.Members[buyer.ID].Lost)
                {
                    Finish(dealer, contest, rival);
                    if (order != null) SendNormal(market, order, buyer, now);
                    return;
                }
                if (contest.CanReply(now))
                {
                    // Built-in buyers do not have a custom OnResponseLoaded override.
                    if (!Prompted.Contains(order.Id))
                    {
                        if (CheckReplies(buyer, order.Id, false)) Prompt(dealer, contest, order, rival, buyer);
                        else
                        {
                            Finish(dealer, contest, rival);
                            market.DropPending(order.Id);
                        }
                    }
                    return;
                }
                if (contest.MeetingMinute >= 0 && now >= contest.MeetingMinute + 8)
                {
                    Finish(dealer, contest, rival);
                    return;
                }
                if (!Meetings.TryGetValue(order.Id, out var meeting))
                {
                    if (contest.MeetingMinute >= 0) { Finish(dealer, contest, rival); return; }
                    meeting = FindMeeting(rival, buyer);
                    if (meeting == null)
                    {
                        Finish(dealer, contest, rival);
                        SendNormal(market, order, buyer, now);
                        return;
                    }
                    if (buyer.Movement.IsMoving) meeting.PreviousBuyerDestination = buyer.Movement.CurrentDestination;
                    Meetings[order.Id] = meeting;
                }
                if (meeting.Pin == null || meeting.Pin.IsRemoved)
                {
                    meeting.Pin = new MapPOIBuilder("schedule2_meeting_" + order.Id)
                        .WithLabel($"{rival.FirstName} + {buyer.FirstName} · Meetup").WithPosition(meeting.Stop.Position)
                        .WithTextVisibility(MapPOITextVisibility.Always).Build();
                    if (contest.MeetingMinute < 0) SendMeetupPin(dealer, contest, rival, buyer, meeting.Stop.Name);
                    Logger.Msg($"Meetup for {rival.FullName} and {buyer.FullName} at {meeting.Stop.Name} ({meeting.Stop.Position}).");
                }
                bool close = At(buyer, meeting.Stop.Position) && At(rival, meeting.RivalPosition);
                // Avoid drawing two labels over the same pair of NPCs.
                if (DealerPin(rival) is { IsRemoved: false } dealerPin && dealerPin.IsVisible == close)
                    dealerPin.SetVisible(!close);
                if (contest.MeetingMinute < 0)
                {
                    if (!close)
                    {
                        WalkToMeeting(buyer, meeting.Stop.Position);
                        WalkToMeeting(rival, meeting.RivalPosition);
                        return;
                    }
                    rival.Movement.Stop();
                    buyer.Movement.Stop();
                    rival.Movement.FacePoint(buyer.Position);
                    buyer.Movement.FacePoint(rival.Position);
                    if (!contest.TryMeet(order, now)) { Finish(dealer, contest, rival); return; }
                    dealer.LastLossDay = now / 1440;
                    if (contest.Composition is { } batch && CustomerMarket.Dependence(buyer.ID, true) is { } history)
                    {
                        history.RecordPurchase(batch, batch, dealer.LastLossDay, rival.ID, BatchProducts.HabitStrength);
                        history.LastRivalDay = dealer.LastLossDay;
                        if (history.SellerStreak >= 3 && market.Members.TryGetValue(buyer.ID, out var member))
                        {
                            member.Trust = Math.Max(0, member.Trust - 12);
                            if (member.Trust < 35 && !member.Lost)
                            {
                                member.Lost = true;
                                buyer.SendTextMessage($"I'm getting my supply from {rival.FirstName} for now.");
                                market.Announce($"{buyer.FirstName} is buying from {rival.FirstName} now.", now);
                            }
                        }
                    }
                    Logger.Msg($"{rival.FullName} met {buyer.FullName} at {meeting.Stop.Name}.");
                    rival.Dialogue.ShowWorldText($"{order.Quantity} × {contest.ProductName}. ${contest.Quote:0} each.", 6);
                    buyer.Dialogue.ShowWorldText("Deal.", 3);
                }
                if (!close) { Finish(dealer, contest, rival); return; }
                if (!contest.Witnessed && Witnessed(rival))
                {
                    contest.Witnessed = true;
                    dealer.Observe(order.ProductId, contest.Quote, buyer.ID, now / 1440);
                    market.Announce($"You saw {buyer.FirstName} pay {rival.FullName} ${contest.Quote:0} each for {contest.ProductName}.", now);
                }
            }
            catch (Exception ex)
            {
                Logger.Warning($"Ending rival meetup: {ex.GetBaseException().Message}");
                Finish(dealer, contest, rival);
                if (order != null) SendNormal(market, order, buyer, now);
            }
        }

        private static bool At(NPC npc, Vector3 position) => (npc.Position - position).sqrMagnitude <= 1.3f * 1.3f;

        private static void WalkToMeeting(NPC npc, Vector3 destination)
        {
            if (!At(npc, destination) && (!npc.Movement.IsMoving ||
                (npc.Movement.CurrentDestination - destination).sqrMagnitude > .8f * .8f))
                npc.Movement.SetDestination(destination);
        }

        private static bool Witnessed(NPC rival)
        {
            var camera = Camera.main;
            if (camera == null || Player.Local is not { } player ||
                (player.Position - rival.Position).sqrMagnitude > 15 * 15) return false;
            Vector3 target = rival.Position + Vector3.up * 1.35f;
            Vector3 screen = camera.WorldToViewportPoint(target);
            if (screen.z <= 0 || screen.x < 0 || screen.x > 1 || screen.y < 0 || screen.y > 1) return false;
            return !Physics.Linecast(camera.transform.position, target, out var hit, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(rival.Transform);
        }

        private static void Finish(RivalDealer dealer, RivalContest contest, NPC? rival)
        {
            dealer.Contest = null;
            Prompted.Remove(contest.OrderId);
            try
            {
                if (rival != null && DealerPin(rival) is { IsRemoved: false, IsVisible: false } dealerPin)
                    dealerPin.SetVisible(true);
                if (Meetings.TryGetValue(contest.OrderId, out var meeting))
                {
                    Meetings.Remove(contest.OrderId);
                    meeting.Pin?.Remove();
                    var order = CustomerMarket.Group?.Orders.FirstOrDefault(candidate => candidate.Id == contest.OrderId);
                    if (order != null && NPC.Get(order.CustomerId) is { } buyer)
                    {
                        CheckReplies(buyer, order.Id, true);
                        if (Outside(buyer) && (buyer.Movement.CurrentDestination - meeting.Stop.Position).sqrMagnitude <= .8f * .8f)
                        {
                            if (meeting.PreviousBuyerDestination is { } previous && buyer.Movement.CanGetTo(previous))
                                buyer.Movement.SetDestination(previous);
                            else if (buyer.Movement.IsMoving) buyer.Movement.Stop();
                        }
                    }
                }
                if (rival != null && Routes.TryGetValue(rival.ID, out var route)) route.Leg = -1;
            }
            catch (Exception ex) { Logger.Warning($"Could not finish rival meetup: {ex.GetBaseException().Message}"); }
        }
    }
}
