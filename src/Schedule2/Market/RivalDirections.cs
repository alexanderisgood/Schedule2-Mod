using System;
using S1API.Entities;
using S1API.Map;
using S1API.Messaging;
using Schedule2.Core.Market;
using UnityEngine;

namespace Schedule2.Market
{
    internal static partial class RivalMarket
    {
        private static MapPOI? DealerPin(NPC npc) => npc is EllisWard ? _westMarker : _cartelMarker;

        private static MapPOI PinDealer(NPC npc)
        {
            var marker = new MapPOIBuilder(npc.ID + "_rival")
                .WithLabel($"{npc.FullName} · Rival").WithTarget(npc.Transform)
                .WithTextVisibility(MapPOITextVisibility.Always).Build();
            Logger.Msg($"Registered {marker.Label} in {npc.Region} at {npc.Position}.");
            return marker;
        }

        private static string Nearby(NPC target)
        {
            if (Player.Local is not { } player) return target.Region.ToString();
            Vector3 delta = target.Position - player.Position;
            delta.y = 0;
            if (delta.sqrMagnitude < 25) return "right beside you";
            Vector3 facing = player.Transform.forward;
            facing.y = 0;
            float forward = Vector3.Dot(facing.normalized, delta.normalized);
            string side = Vector3.Dot(player.Transform.right, delta) > 0 ? "right" : "left";
            string direction = forward > .9f ? "ahead" : forward < -.9f ? "behind you" :
                forward > .35f ? $"ahead on your {side}" : forward < -.35f ? $"behind you on the {side}" :
                $"to your {side}";
            return $"about {Mathf.RoundToInt(delta.magnitude)} m {direction}";
        }

        private static bool OpenPin(MapPOI? marker)
        {
            if (marker is not { IsRemoved: false, IsVisible: true, IsUIReady: true }) return false;
            try
            {
                // Close Messages first so it doesn't obscure the map. Return to the
                // conversation if S1API couldn't focus the live POI.
                var app = GameBridge.NativeSingleton("ScheduleOne.UI.Phone.Messages.MessagesApp");
                var setOpen = app?.GetType().GetMethod("SetOpen", new[] { typeof(bool) });
                setOpen?.Invoke(app, new object[] { false });
                bool focused = false;
                try
                {
                    focused = marker.Focus();
                    Logger.Msg($"Map focus for {marker.Label} at {marker.Position}: {focused}.");
                    return focused;
                }
                finally
                {
                    if (!focused) setOpen?.Invoke(app, new object[] { true });
                }
            }
            catch (Exception ex)
            {
                Logger.Warning($"Could not focus {marker.Label}: {ex.GetBaseException().Message}");
                return false;
            }
        }

        private static void SendMeetupPin(RivalDealer dealer, RivalContest contest, NPC rival, NPC buyer, string location)
        {
            string text = $"I'm heading to meet {rival.FullName}. Spot is {location}. " +
                $"Look for {rival.FirstName} + {buyer.FirstName} on the map.";
            if (!CheckReplies(buyer, contest.OrderId, true))
            {
                buyer.SendTextMessage(text);
                return;
            }
            buyer.SendTextMessage(text, new[]
            {
                new Response
                {
                    Label = "s2_map_" + contest.OrderId, Text = "Show meetup on map",
                    OnTriggered = () =>
                    {
                        if (!CustomerMarket.Ready || dealer.Contest != contest) return;
                        if (Meetings.TryGetValue(contest.OrderId, out var meetup) && OpenPin(meetup.Pin)) return;
                        if (!OpenPin(DealerPin(rival)))
                            buyer.SendTextMessage($"The meetup is {location}. Look for {rival.FullName} on the map.");
                    }
                }
            });
        }
    }
}
