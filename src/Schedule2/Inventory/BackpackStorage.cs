using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using S1API.Entities;
using S1API.Internal.Abstraction;
using S1API.Saveables;
using Schedule2.Core.Inventory;
using UnityEngine;

namespace Schedule2.Inventory
{
    public sealed class BackpackSaveData : Saveable
    {
        [SaveableField("Backpacks")]
        private Dictionary<string, string[]> _packs = new();
        private static readonly SaveBinding<BackpackSaveData> Binding = new(data => data._packs = new());
        internal static Dictionary<string, string[]>? Packs => Binding.Current?._packs;
        protected override void OnCreated() => Binding.Created(this);
        protected override void OnLoaded() => Binding.Loaded(this);

        internal static void Reset() => Binding.Leave();
    }

    // The host owns one row per player in this world. Only the authenticated
    // connection selects the player. No account information goes on the wire.
    internal static class BackpackStorage
    {
        internal const char Channel = 'I';
        private sealed class Remote
        {
            internal Guid Session;
            internal readonly PackTransfer Buffer = new();
            internal string Owner = "";
        }

        private static readonly Dictionary<int, Remote> Guests = new();
        private static PackTransfer _incoming = new();
        private static Guid _session;
        private static int _revision, _ack;
        private static float _retry;
        private static string[]? _current;
        private static string[] Empty() => Enumerable.Repeat("", CarryCapacity.ExtraSlots).ToArray();

        internal static void Reset()
        {
            Guests.Clear();
            _incoming = new PackTransfer();
            _session = Guid.NewGuid();
            _current = null;
            _revision = _ack = 0;
            _retry = 0;
            BackpackSaveData.Reset();
        }

        internal static string[]? Load()
        {
            if (_current != null) return _current;
            if (GameBridge.IsHost)
            {
                if (BackpackSaveData.Packs is not { } packs) return null;
                return _current = packs.TryGetValue("host", out var data) ? data : Empty();
            }
            if (_session == Guid.Empty) _session = Guid.NewGuid();
            if (Time.unscaledTime >= _retry)
            {
                _retry = Time.unscaledTime + 1.5f;
                CoopLink.Send(null, Channel, new PackTransfer.Part { Session = _session });
            }
            return null;
        }

        private static bool Valid(string[]? data) => data is { Length: CarryCapacity.ExtraSlots } &&
            data.All(x => x != null && x.Length <= 8192);

        private static void Store(Dictionary<string, string[]> packs, string key, string[] data)
        {
            if (data.All(string.IsNullOrEmpty)) packs.Remove(key);
            else packs[key] = data;
        }

        internal static void Update(string[] data)
        {
            if (_current == null || !Valid(data) || _current.SequenceEqual(data)) return;
            if (GameBridge.IsHost)
            {
                if (BackpackSaveData.Packs is not { } packs) return;
                Store(packs, "host", data);
            }
            else
            {
                _revision++;
                _retry = 0;
            }
            _current = data;
            Flush();
        }

        internal static void Flush()
        {
            if (_ack >= _revision || _current == null || Time.unscaledTime < _retry || GameBridge.IsHost) return;
            _retry = Time.unscaledTime + 1.5f;
            Send(null, _session, _revision, _current);
        }

        private static void Send(int? peer, Guid session, int revision, string[] data)
        {
            foreach (var part in PackTransfer.Split(session, revision, JsonConvert.SerializeObject(data)))
                if (!CoopLink.Send(peer, Channel, part)) break;
        }

        internal static void Receive(int? peer, string message)
        {
            if (CoopLink.Read<PackTransfer.Part>(message) is not { } part || part.Session == Guid.Empty) return;
            if (!peer.HasValue)
            {
                if (GameBridge.IsHost || _session != part.Session) return;
                if (part.Count == 0 && part.Revision == _revision) _ack = _revision;
                if (_current != null || part.Revision != 0) return;
                _incoming.Accept(_session, part, json =>
                {
                    var items = CoopLink.Read<string[]>(json);
                    if (!Valid(items)) return false;
                    _current = items;
                    return true;
                });
                return;
            }
            int id = peer.Value;
            if (!GameBridge.IsHost || BackpackSaveData.Packs is not { } packs ||
                CoopLink.PlayerFor(id) is not { IsLocal: false } player || OwnerKey(player) is not { } key) return;
            if (part.Count == 0 && part.Revision == 0)
            {
                if (!Guests.TryGetValue(id, out var old) || old.Session != part.Session || old.Owner != key)
                    Guests[id] = new Remote { Session = part.Session, Owner = key };
                Send(id, part.Session, 0, packs.TryGetValue(key, out var data) ? data : Empty());
                return;
            }
            if (part.Revision <= 0 || !Guests.TryGetValue(id, out var remote) ||
                remote.Session != part.Session || remote.Owner != key) return;
            if (part.Revision != remote.Buffer.Applied && !remote.Buffer.Accept(remote.Session, part, json =>
            {
                var data = CoopLink.Read<string[]>(json);
                if (!Valid(data) || !BackpackSlots.ValidItems(data!)) return false;
                Store(packs, key, data!);
                return true;
            })) return;
            if (part.Index == part.Count - 1)
                CoopLink.Send(id, Channel, new PackTransfer.Part { Session = part.Session, Revision = part.Revision });
        }

        private static string? OwnerKey(Player player)
        {
            if (GameBridge.GetMember(player, "S1Player") is not { } native ||
                GameBridge.GetMember(native, "PlayerCode") is not string id || id.Length == 0 || id == "0") return null;
            return Core.Market.BatchTransfer.Digest(id);
        }
    }
}
