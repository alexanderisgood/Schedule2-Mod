using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using S1API.Entities;
using S1API.Logging;
using Schedule2.Clinic;
using Schedule2.Market;
using Schedule2.Products;
using Schedule2.Properties;

namespace Schedule2
{
    // Saved recipes run before player spawn. Clinic and customer requests wait
    // for load completion. Bunker acknowledgements stay on their own immediate path.
    internal static class CoopLink
    {
        internal const int MaxLength = Core.Market.BatchTransfer.MaxLength;
        private static readonly Log Logger = new("Schedule2.Coop");
        private static readonly Queue<(int? Peer, string Text)> Inbox = new();
        private static readonly JsonSerializerSettings Options = new()
        {
            TypeNameHandling = TypeNameHandling.None, MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            MaxDepth = 8, DefaultValueHandling = DefaultValueHandling.Ignore, CheckAdditionalContent = true
        };

        internal static T? Read<T>(string body) where T : class => JsonConvert.DeserializeObject<T>(body, Options);

        internal static bool Send(int? peer, char channel, object message)
        {
            if (peer.HasValue != GameBridge.IsHost || BunkerJoin.Channel is not { } transport) return false;
            try
            {
                string data = channel + JsonConvert.SerializeObject(message, Formatting.None, Options);
                if (data.Length > MaxLength) throw new InvalidOperationException("Co-op payload too long.");
                if (peer is int target) transport.ToClient(target, data);
                else transport.ToHost(data);
                return true;
            }
            catch (Exception error)
            {
                Logger.Warning($"Sending {channel} failed: {error.GetBaseException().Message}");
                return false;
            }
        }

        internal static void Enqueue(int? peer, string text)
        {
            if (text.Length is > 1 and <= MaxLength && text[0] == 'R')
            {
                BatchJoin.Enqueue(peer, text);
                return;
            }
            if (!ClinicModule.Ready || text.Length < 2 || text[0] is not ('C' or 'D') || Inbox.Count >= 64) return;
            Inbox.Enqueue((peer, text));
        }

        internal static Player? PlayerFor(int peer)
        {
            foreach (var player in Player.All)
            {
                if (player == null || player.IsLocal || GameBridge.GetMember(player, "S1Player") is not { } native) continue;
                var owner = GameBridge.GetMember(native, "Connection") ?? GameBridge.GetMember(native, "Owner");
                if (owner != null && GameBridge.GetMember(owner, "ClientId") is int id && id == peer) return player;
            }
            return null;
        }

        internal static void Tick()
        {
            BatchJoin.Tick();
            if (!ClinicModule.Ready) return;
            for (int i = 0; i < 8 && Inbox.Count > 0; i++)
            {
                var (peer, text) = Inbox.Dequeue();
                try
                {
                    if (GameBridge.IsHost != peer.HasValue) continue;
                    string body = text.Substring(1);
                    if (text[0] == 'C') ClinicCoop.Receive(peer, body);
                    else DependenceSync.Receive(peer, body);
                }
                catch (Exception error)
                {
                    Logger.Warning($"Receiving {text[0]} failed: {error.GetBaseException().Message}");
                }
            }
            ClinicCoop.Tick();
        }

        internal static void Reset()
        {
            Inbox.Clear();
            BatchJoin.Reset();
            ClinicCoop.Reset();
            DependenceSync.Reset();
        }
    }
}
