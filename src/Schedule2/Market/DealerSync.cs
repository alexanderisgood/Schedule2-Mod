using System;
using System.Collections.Generic;
using S1API.Entities;
using S1API.Logging;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Market
{
    // A joining client can observe the dealer before his saved relationship and
    // recruitment have loaded. Ask for just the missing native initial state.
    internal static class DealerSync
    {
        private const string Benji = "benji_coleman";
        private const int Known = 1, Recruited = 2;
        private static readonly Log Logger = new("Schedule2.Dealers");
        private static readonly Dictionary<int, float> LastSent = new();
        private static float _next;
        private static bool _warned;

        private static object? Dealer()
        {
            if (NPC.Get(Benji) is not { } npc || GameBridge.GetMember(npc, "S1NPC") is not Component native ||
                native == null) return null;
            return GameBridge.GetNativeComponent(native.gameObject, "ScheduleOne.Economy.Dealer");
        }

        internal static void Check()
        {
            if (GameBridge.IsHost || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 5;
            try
            {
                if (Dealer() is not { } dealer || GameBridge.GetMember(dealer, "RelationData") is not { } relation ||
                    GameBridge.GetMember(relation, "Unlocked") is not bool known ||
                    GameBridge.GetMember(dealer, "IsRecruited") is not bool hired) return;
                _next = Time.unscaledTime + 15;
                if (!known || !hired) CoopLink.Send(null, 'L', (known ? Known : 0) | (hired ? Recruited : 0));
            }
            catch (Exception error)
            {
                if (!_warned) Logger.Warning("Checking Benji's state: " + error.GetBaseException().Message);
                _warned = true;
            }
        }

        internal static void Receive(int? peer, string body)
        {
            if (peer is not int id || body is not ("0" or "1" or "2") ||
                LastSent.TryGetValue(id, out float last) && Time.unscaledTime - last < 8 ||
                CoopLink.PlayerFor(id) is not { } guest || CoopLink.Connection(guest) is not { } connection ||
                Dealer() is not { } dealer || GameBridge.GetMember(dealer, "NetworkObject") is not { } network ||
                GameBridge.GetMember(network, "IsSpawned") is not true ||
                GameBridge.GetMember(network, "Observers") is not { } observers ||
                DispatchNative.Method(observers, "Contains", 1)?.Invoke(observers, new[] { connection }) is not true)
                return;

            LastSent[id] = Time.unscaledTime;
            int flags = body[0] - '0';
            bool hired = GameBridge.GetMember(dealer, "IsRecruited") is true;
            if ((flags & Known) == 0 && GameBridge.GetMember(dealer, "RelationData") is { } relation &&
                (hired || GameBridge.GetMember(relation, "Unlocked") is true) &&
                GameBridge.GetMember(relation, "RelationDelta") is float delta &&
                DispatchNative.Method(dealer, "ReceiveRelationshipData", 3) is { } send)
            {
                send.Invoke(dealer, new[] { connection, (object)delta, true });
                Logger.Msg("Resent Benji's contact to the joining player.");
            }
            // SetIsRecruited(connection) is the targeted spawn update. Never
            // run InitialRecruitment or send a null (all observers) target.
            if (hired && (flags & Recruited) == 0 &&
                DispatchNative.Method(dealer, "SetIsRecruited", 1) is { } recruit &&
                recruit.GetParameters()[0].ParameterType.IsInstanceOfType(connection))
            {
                recruit.Invoke(dealer, new[] { connection });
                Logger.Msg("Resent Benji's existing recruitment to the joining player.");
            }
        }

        internal static void Reset()
        {
            LastSent.Clear();
            _next = 0;
            _warned = false;
        }
    }
}
