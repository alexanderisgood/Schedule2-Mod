using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Schedule2.Clinic;
using Schedule2.Core.Market;
using UnityEngine;

namespace Schedule2.Market
{
    internal static class GroupSync
    {
        private const char Channel = 'G';
        private static readonly Dictionary<int, float> LastReply = new();
        private static GroupTransfer? _pending;
        private static GroupFeed? _guest;
        private static string? _guestPayload;
        private static float _next, _retry;

        internal static GroupFeed? View => !GameBridge.IsHost ? _guest :
            CustomerMarket.Group is { } group ? GroupFeed.Capture(group, ClinicModule.Now / 1440) : null;

        internal static int? Reputation => GameBridge.IsHost
            ? CustomerMarket.Group is { Joined: true } group ? group.Reputation : null
            : _guest is { Joined: true } feed ? feed.Reputation : null;

        // The caller polls only after loading. A new request supersedes an
        // incomplete reply, without blanking out the last complete conversation.
        internal static void Request(bool opening = false)
        {
            if (!ClinicModule.Ready || GameBridge.IsHost) return;
            float now = Time.unscaledTime;
            if (now < _retry || !opening && now < _next) return;
            _pending = new GroupTransfer();
            _retry = now + 2f;
            _next = _retry;
            if (!CoopLink.Send(null, Channel, _pending.Ticket)) _pending = null;
        }

        internal static void Receive(int? peer, string body)
        {
            if (peer is int sender)
            {
                // BunkerBroadcast authenticates the sender. A guest may request
                // a view by ticket, never upload a post or change stock.
                if (body.Length != 34 || CoopLink.Read<string>(body) is not { } ticket ||
                    !Guid.TryParseExact(ticket, "N", out _) ||
                    LastReply.TryGetValue(sender, out float last) && Time.unscaledTime - last < .75f ||
                    View is not { } snapshot) return;
                LastReply[sender] = Time.unscaledTime;
                string json = JsonConvert.SerializeObject(snapshot, Formatting.None);
                foreach (var part in GroupTransfer.Split(ticket, json))
                    if (!CoopLink.Send(sender, Channel, part)) break;
                return;
            }

            if (_pending == null || CoopLink.Read<GroupTransfer.Part>(body) is not { } block ||
                _pending.Receive(block) is not { } payload) return;
            // Still verify each ticket and complete every transfer. Unchanged polls
            // can reuse the last validated view without rebuilding every row.
            if (payload != _guestPayload)
            {
                if (CoopLink.Read<GroupFeed>(payload) is not { } feed ||
                    feed.Reputation is < 0 or > 100 || feed.MemberCount < 0 || feed.Day < 0 ||
                    feed.GroupName == null || feed.Joined && string.IsNullOrWhiteSpace(feed.GroupName) ||
                    feed.Reviews is not { Length: <= 12 } || feed.Listings == null ||
                    feed.Reviews.Any(r => r?.Text == null || string.IsNullOrEmpty(r.Sender)) ||
                    feed.Listings.Any(i => i?.Name == null || i.Available < 0 || !float.IsFinite(i.Price))) return;
                _guest = feed;
                _guestPayload = payload;
            }
            _pending = null;
            _next = Time.unscaledTime + (MarketMessages.ViewingMessages ? 2f : 12f);
            MarketMessages.Refresh();
        }

        internal static void Reset()
        {
            _pending = null;
            _guest = null;
            _guestPayload = null;
            _next = _retry = 0;
            LastReply.Clear();
        }
    }
}
