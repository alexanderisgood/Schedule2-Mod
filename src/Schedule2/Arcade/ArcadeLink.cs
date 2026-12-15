using System;
using System.Collections.Generic;
using System.Globalization;
using S1API.Entities;
using S1API.Logging;
using Schedule2.Core.Arcade;
using Schedule2.Logistics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Arcade
{
    // The game replicates each hotbar and selection to the server. Other
    // clients need a separate, cosmetic snapshot of the selected arcade prop.
    internal static class ArcadeLink
    {
        internal const char Channel = 'E';
        private static readonly Log Logger = new("Schedule2.Arcade");
        private static readonly List<Peer> Peers = new();
        private static readonly Dictionary<ArcadeItem, ArcadeArt> Art = new();
        private static float _refresh;
        private static int _sequence;
        private static bool _warned;

        private sealed class Peer
        {
            internal readonly Player Player;
            internal readonly int Actor;
            internal readonly ArcadeInput Input = new();
            internal bool Seen;
            internal ArcadeItem Held;
            internal float Due;
            private GameObject? _prop;
            private Transform? _hand;
            private Component? _avatar;

            internal Peer(Player player, int actor) { Player = player; Actor = actor; }

            internal void Set(ArcadeItem item)
            {
                if (Held == item) return;
                if (_prop != null) { _prop.SetActive(false); Object.Destroy(_prop); }
                _prop = null;
                _avatar = null;
                _hand = null;
                Held = item;
            }

            internal void Bind(object native)
            {
                if (Held == ArcadeItem.None || Player.IsLocal) return;
                var avatar = GameBridge.GetMember(native, "Avatar") as Component;
                if (avatar != _avatar || _hand == null)
                {
                    _avatar = avatar;
                    _hand = null;
                    if (avatar == null) return;
                    var rig = GameBridge.GetMember(avatar, "Animation") ?? avatar;
                    _hand = GameBridge.GetMember(avatar, "RightHandAlignmentPoint") as Transform ??
                        GameBridge.GetMember(avatar, "RightHandContainer") as Transform ??
                        GameBridge.GetMember(rig, "RightHandAlignmentPoint") as Transform ??
                        GameBridge.GetMember(rig, "RightHandContainer") as Transform;
                    if (_hand == null && avatar.GetComponentInChildren<Animator>() is { isHuman: true } animator)
                        _hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                }
                if (_hand == null || _prop != null) return;
                if (!Art.TryGetValue(Held, out var art))
                {
                    var asset = Held == ArcadeItem.Uzi ? "arcade_uzi" : "arcade_rpg";
                    Art[Held] = art = ArcadeArt.Load("Schedule2.Resources.Arcade." + asset, Held.ToString());
                }
                _prop = art.ForAvatar(Held);
            }

            internal void Follow()
            {
                if (_prop == null) return;
                bool show = _avatar != null && _hand != null && _hand.gameObject.activeInHierarchy &&
                    _avatar.gameObject.activeInHierarchy;
                if (_prop.activeSelf != show) _prop.SetActive(show);
                if (!show) return;
                // A world-space copy avoids inheriting the skeleton's import scale.
                var rotation = _hand!.rotation;
                var pivot = Held == ArcadeItem.Uzi ? new Vector3(0, -.112f, .045f) : new Vector3(0, -.09f, .11f);
                _prop.transform.SetPositionAndRotation(_hand.position + rotation * pivot, rotation);
            }
        }

        private static ArcadeItem Selected(object native)
        {
            var item = DispatchNative.Method(native, "GetEquippedItem", 0)?.Invoke(native, null);
            return item == null ? ArcadeItem.None : ArcadeCatalog.Resolve(GameBridge.GetMember(item, "ID") as string);
        }

        internal static void Tick(ArcadeItem local)
        {
            float now = Time.unscaledTime;
            if (now < _refresh) return;
            _refresh = now + .10f;
            foreach (var entry in Peers) entry.Seen = false;
            bool host = GameBridge.IsHost;
            if (Player.All.Count > 1)
            foreach (var player in Player.All)
            {
                try
                {
                    if (player == null || !host && player.IsLocal ||
                        GameBridge.GetMember(player, "S1Player") is not { } native) continue;
                    int actor = CoopLink.NetworkId(native);
                    if (actor < 0) continue;
                    var peer = Find(player, actor);
                    peer.Seen = true;
                    if (host)
                    {
                        var item = !ArcadeModule.CanAct(player) ? ArcadeItem.None :
                            player.IsLocal ? local : Selected(native);
                        if (item != peer.Held || item != ArcadeItem.None && now >= peer.Due)
                        {
                            peer.Set(item);
                            CoopLink.Broadcast(Channel, new ArcadePose { Actor = actor, Item = item });
                            peer.Due = now + ArcadePose.RefreshSeconds;
                        }
                    }
                    else if (now >= peer.Due) peer.Set(ArcadeItem.None);
                    peer.Bind(native);
                }
                catch (Exception error)
                {
                    if (!_warned) Logger.Warning($"Arcade avatar unavailable. {error.GetBaseException().Message}");
                    _warned = true;
                }
            }
            for (int i = Peers.Count - 1; i >= 0; i--)
            {
                if (Peers[i].Seen) continue;
                Peers[i].Set(ArcadeItem.None);
                Peers.RemoveAt(i);
            }
        }

        private static Peer Find(Player player, int actor)
        {
            foreach (var peer in Peers)
                if (peer.Actor == actor && peer.Player == player) return peer;
            var created = new Peer(player, actor);
            Peers.Add(created);
            return created;
        }

        internal static void LateUpdate()
        {
            foreach (var peer in Peers) peer.Follow();
        }

        internal static void Request() => CoopLink.Send(null, Channel, ++_sequence);

        internal static void Receive(int? sender, string body)
        {
            if (body.Length > 64 || GameBridge.IsHost != sender.HasValue) return;
            if (sender is int client)
            {
                // Resolve everything except the input number on the server.
                if (!int.TryParse(body, NumberStyles.None, CultureInfo.InvariantCulture, out int sequence) ||
                    sequence <= 0 || CoopLink.PlayerFor(client) is not { IsLocal: false } player ||
                    GameBridge.GetMember(player, "S1Player") is not { } native) return;
                int actor = CoopLink.NetworkId(native);
                if (actor < 0 || !Find(player, actor).Input.Accept(sequence, Selected(native),
                    Time.deltaTime > 0 && ArcadeModule.CanAct(player), Time.time)) return;
                if (GameBridge.GetMember(native, "CameraRotation") is not Quaternion look) return;
                var origin = GameBridge.GetMember(native, "CameraPosition");
                if (origin is not Vector3 eye || !((eye - player.Position).sqrMagnitude <= 9f))
                {
                    if (GameBridge.GetMember(native, "EyePosition") is not Vector3 eyes ||
                        !((eyes - player.Position).sqrMagnitude <= 9f)) return;
                    eye = eyes;
                }
                var direction = look * Vector3.forward;
                if (direction.sqrMagnitude is >= .98f and <= 1.02f)
                    ArcadeModule.GuestTap(player, eye, direction.normalized);
                return;
            }

            if (CoopLink.Read<ArcadePose>(body) is not { } pose) return;
            foreach (var player in Player.All)
            {
                if (player == null || player.IsLocal || GameBridge.GetMember(player, "S1Player") is not { } native ||
                    !pose.Matches(CoopLink.NetworkId(native), player.IsLocal)) continue;
                var peer = Find(player, pose.Actor);
                peer.Set(pose.Item);
                peer.Due = Time.unscaledTime + ArcadePose.ExpireSeconds;
                _refresh = 0;
                break;
            }
        }

        internal static void Clear()
        {
            foreach (var peer in Peers) peer.Set(ArcadeItem.None);
            Peers.Clear();
            foreach (var art in Art.Values) art.Dispose();
            Art.Clear();
            _refresh = _sequence = 0;
            _warned = false;
        }
    }
}
