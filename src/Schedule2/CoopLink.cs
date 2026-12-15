using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using S1API.Entities;
using S1API.Logging;
using Schedule2.Clinic;
using Schedule2.Core.Coop;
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
        private static readonly Queue<CoopMessage> Inbox = new();
        private static readonly JsonSerializerSettings Options = new()
        {
            TypeNameHandling = TypeNameHandling.None, MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            MaxDepth = 8, CheckAdditionalContent = true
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
                else return transport.TryToHost(data);
                return true;
            }
            catch (Exception error)
            {
                Logger.Warning($"Sending {channel} failed: {error.GetBaseException().Message}");
                return false;
            }
        }

        internal static void Enqueue(CoopMessage message)
        {
            string text = message.Text;
            if (text.Length is > 1 and <= MaxLength && text[0] == 'R')
            {
                BatchJoin.Enqueue(message);
                return;
            }
            if (!ClinicModule.Ready || text.Length is < 2 or > MaxLength ||
                text[0] is not ('C' or 'D' or Arcade.ArcadeLink.Channel or DependenceSync.DirectoryChannel or 'G' or 'M' or 'L' or 'P' or 'B' or 'K' or 'W' or 'T' or Logistics.LabJobLink.Channel or Logistics.ManagerLink.Channel or Logistics.ManagerVan.Channel or Inventory.BackpackStorage.Channel or BunkerVehicleLift.LiftChannel or FreightLift.Channel) ||
                Inbox.Count >= 96) return;
            Inbox.Enqueue(message);
        }

        private static object? LiveConnection(int? peer) => BunkerJoin.Channel?.ConnectionFor(peer);
        internal static bool IsCurrent(CoopMessage message) => message.IsCurrent(GameBridge.IsHost, LiveConnection);

        internal static int NetworkId(object native)
        {
            var network = GameBridge.GetMember(native, "NetworkObject") ?? native;
            if (GameBridge.GetMember(network, "IsSpawned") is false) return -1;
            return GameBridge.GetMember(network, "ObjectId") switch
            {
                int id => id,
                ushort id when id != ushort.MaxValue => id,
                short id => id,
                uint id when id <= int.MaxValue => (int)id,
                _ => -1
            };
        }

        internal static object? Connection(Player player)
        {
            if (player.IsLocal || GameBridge.GetMember(player, "S1Player") is not { } native) return null;
            var owner = GameBridge.GetMember(native, "Owner");
            if (owner != null && GameBridge.GetMember(owner, "ClientId") is int id && id >= 0) return owner;
            return GameBridge.GetMember(native, "Connection");
        }

        internal static Player? PlayerFor(int peer)
        {
            if (LiveConnection(peer) is not { } live) return null;
            foreach (var player in Player.All)
            {
                if (player != null && Connection(player) is { } owner &&
                    GameBridge.GetMember(owner, "ClientId") is int id && id == peer &&
                    GuestSessions.SameConnection(owner, live)) return player;
            }
            return null;
        }

        internal static void Broadcast(char channel, object message)
        {
            if (!GameBridge.IsHost || BunkerJoin.Channel == null) return;
            foreach (var player in Player.All)
            {
                try
                {
                    if (player != null && Connection(player) is { } owner &&
                        GameBridge.GetMember(owner, "ClientId") is int id && id >= 0) Send(id, channel, message);
                }
                catch (Exception error) { Logger.Warning($"Skipping disconnected player: {error.GetBaseException().Message}"); }
            }
        }

        internal static void Tick()
        {
            BatchJoin.Tick();
            if (!ClinicModule.Ready) return;
            for (int i = 0; i < 8 && Inbox.Count > 0; i++)
            {
                var message = Inbox.Dequeue();
                var text = message.Text;
                try
                {
                    if (!IsCurrent(message)) continue;
                    var peer = message.Peer;
                    string body = text.Substring(1);
                    if (text[0] == 'C') ClinicCoop.Receive(peer, body);
                    else if (text[0] == FreightLift.Channel) BunkerProperty.Freight?.Receive(peer, body);
                    else if (text[0] == BunkerVehicleLift.LiftChannel) BunkerVehicleLift.ReceivePose(peer, body);
                    else if (text[0] == Inventory.BackpackStorage.Channel) Inventory.BackpackStorage.Receive(peer, body);
                    else if (text[0] == Logistics.LabJobLink.Channel) Logistics.LabJobLink.Receive(peer, body);
                    else if (text[0] == Logistics.ManagerLink.Channel) Logistics.ManagerLink.Receive(peer, body);
                    else if (text[0] == Logistics.ManagerVan.Channel) Logistics.ManagerVan.Receive(peer, body);
                    else if (text[0] == 'T') Logistics.DispatchFeed.Receive(peer, body);
                    else if (text[0] == Arcade.ArcadeLink.Channel) Arcade.ArcadeLink.Receive(peer, body);
                    else if (text[0] == 'K') Boards.BoostBoard.Receive(peer, body);
                    else if (text[0] == 'W') WalkUpSales.Receive(peer, body);
                    else if (text[0] == 'B') BatchCatalog.Receive(peer, body);
                    else if (text[0] == 'G') GroupSync.Receive(peer, body);
                    else if (text[0] == 'M') MixingStations.Receive(peer, body);
                    else if (text[0] == 'P') LabStations.Receive(peer, body);
                    else if (text[0] == 'L') DealerSync.Receive(peer, body);
                    else if (text[0] == DependenceSync.DirectoryChannel) DependenceSync.ReceiveDirectory(peer, body);
                    else DependenceSync.Receive(peer, body);
                }
                catch (Exception error)
                {
                    Logger.Warning($"Receiving {text[0]} failed: {error.GetBaseException().Message}");
                }
            }
            ClinicCoop.Tick();
            MixingStations.TickHandlerPresses();
            MixingStations.TickGuest();
            LabStations.Tick();
        }

        internal static void Reset()
        {
            Inbox.Clear();
            Logistics.DispatchFeed.Reset();
            Logistics.LabJobLink.Reset();
            Logistics.ManagerLink.Reset();
            BatchJoin.Reset();
            BatchCatalog.Reset();
            WalkUpSales.Reset();
            ClinicCoop.Reset();
            DependenceSync.Reset();
            GroupSync.Reset();
            DealerSync.Reset();
            MixingStations.ResetCoop();
            LabStations.ResetCoop();
        }
    }
}
