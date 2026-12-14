using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using S1API.Entities;
using S1API.Property;
using Schedule2.Clinic;
using Schedule2.Core.Market;
using Schedule2.Logistics;
using Schedule2.Market;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class MixingStations
    {
        private sealed class Request
        {
            public string Station = "";
            public Guid Click;
            public string Inputs = "";
            [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool Brick;
        }

        private sealed class Reply
        {
            public string Station = "";
            public Guid Click;
            public Job? Active;
            public string Error = "";
        }

        private static readonly Dictionary<string, Job> GuestJobs = new();
        private static readonly Dictionary<int, float> LastRequest = new();
        private static readonly Queue<(int Peer, Guid Click)> Recent = new();
        private static Request? _pending;
        private static string? _watching, _errorKey;
        private static string _error = "";
        private static float _deadline, _nextQuery, _errorUntil;

        // A click names the station and the inputs seen by its user. Never take a
        // recipe, output quantity, completion time or inventory item from a client.
        private static string Inputs(Plan plan) => BatchTransfer.DescriptorId("", JsonConvert.SerializeObject(
            new object?[] { plan.Source.ID, Quantity(plan.ProductSlot), GameBridge.GetMember(plan.Ingredient, "ID"),
                Quantity(plan.MixerSlot), plan.InputUnits, GameBridge.GetMember(plan.Product, "Quality")?.ToString(),
                GameBridge.GetMember(plan.Ingredient, "Quality")?.ToString() }));

        private static bool Pending(object station) => _pending != null && StationId(station) == _pending.Station;
        private static string StationError(object station) =>
            _errorUntil > Time.unscaledTime && StationId(station) == _errorKey ? _error : "";

        private static void Error(string key, string message)
        {
            _errorKey = key;
            _error = message;
            _errorUntil = Time.unscaledTime + 4;
        }

        private static void RequestStart(string key, string inputs, bool brick = false)
        {
            if (_pending != null) { Error(key, "Waiting for the previous station."); return; }
            var request = new Request { Station = key, Click = Guid.NewGuid(), Inputs = inputs, Brick = brick };
            if (!CoopLink.Send(null, 'M', request)) { Error(key, "Could not reach the host."); return; }
            _pending = request;
            _errorUntil = 0;
            _deadline = Time.unscaledTime + 6;
        }

        private static void WatchStation(object station)
        {
            if (GameBridge.IsHost || !ClinicModule.Ready || StationId(station) is not { } key ||
                _watching == key && Time.unscaledTime < _nextQuery) return;
            _watching = key;
            _nextQuery = Time.unscaledTime + 4;
            CoopLink.Send(null, 'M', new Request { Station = key });
        }

        private static void NotifyGuests(string key, Job? job) =>
            CoopLink.Broadcast('M', new Reply { Station = key, Active = job });

        private static object? FindStation(string key, Player player, bool brick)
        {
            if (GameBridge.GetGameType(brick ? BrickStation : Station) is not { } type || player.IsDead || player.IsUnconscious ||
                player.IsSleeping || player.IsReadyToSleep) return null;
            var position = player.Position;
            foreach (var property in PropertyManager.GetOwnedProperties())
            {
                var native = GameBridge.GetMember(property, "InnerProperty");
                foreach (var item in DispatchNative.Members(native, "BuildableItems").OfType<Component>())
                {
                    if (item == null || (item.transform.position - position).sqrMagnitude > 25f ||
                        !item.gameObject.activeInHierarchy ||
                        StationId(item) != key || DispatchNative.Cast(item, type) is not { } station) continue;
                    return station;
                }
            }
            return null;
        }

        private static bool OccupiedByOther(object station, Player player)
        {
            if (GameBridge.GetMember(station, "NPCUserObject") is UnityEngine.Object npc && npc != null) return true;
            var user = GameBridge.GetMember(station, "PlayerUserObject") switch
            {
                Component c when c != null => c.transform,
                GameObject go when go != null => go.transform,
                _ => null
            };
            return user != null && user != player.Transform &&
                !user.IsChildOf(player.Transform) && !player.Transform.IsChildOf(user);
        }

        private static void Respond(int sender, Request request)
        {
            bool query = request.Click == Guid.Empty;
            if (request.Brick && (query || !_brickReady) ||
                !Guid.TryParse(request.Station, out var guid) || guid == Guid.Empty ||
                request.Inputs?.Length != (query ? 0 : 24)) return;
            // A preview query can arrive immediately before Begin.
            if (LastRequest.TryGetValue(sender, out var last) && Time.unscaledTime - last < .25f && query) return;
            LastRequest[sender] = Time.unscaledTime;
            var reply = new Reply { Station = request.Station, Click = request.Click };
            try
            {
                if (CoopLink.PlayerFor(sender) is not { } guest || FindStation(request.Station, guest, request.Brick) is not { } station)
                    reply.Error = "Move closer to the station and try again.";
                else
                {
                    if (!query && !Recent.Contains((sender, request.Click)))
                    {
                        Recent.Enqueue((sender, request.Click));
                        if (Recent.Count > 128) Recent.Dequeue();
                        if (OccupiedByOther(station, guest) || CurrentJob(station) != null)
                            reply.Error = "The station is busy.";
                        else if (request.Brick) reply.Error = SealBrick(station, request.Inputs);
                        else if (!SpecialInput(station) || ReadPlan(station) is not { } plan || Inputs(plan) != request.Inputs)
                            reply.Error = "The slots changed. Check both inputs and try again.";
                        else reply.Error = StartJob(station, request.Station, plan);
                    }
                    reply.Active = CurrentJob(station);
                }
            }
            catch (Exception e)
            {
                Logger.Warning($"Guest station request: {e.GetBaseException().Message}");
                reply.Error = "Could not start the batch. Check the station.";
            }
            CoopLink.Send(sender, 'M', reply);
        }

        internal static void Receive(int? peer, string body)
        {
            if (peer is int sender)
            {
                if (body.Length <= 256 && CoopLink.Read<Request>(body) is { } request) Respond(sender, request);
                return;
            }
            if (CoopLink.Read<Reply>(body) is not { } reply || !Guid.TryParse(reply.Station, out _)) return;
            string key = reply.Station;
            if (reply.Click != Guid.Empty)
            {
                if (_pending?.Click != reply.Click || _pending.Station != key) return;
                _pending = null;
                if (!string.IsNullOrEmpty(reply.Error)) Error(key, reply.Error);
            }
            else if (!string.IsNullOrEmpty(reply.Error)) return;

            if (reply.Active is { } job)
            {
                if (job.Quantity <= 0 || job.ReadyAt < 0 || string.IsNullOrEmpty(job.ProductId)) return;
                if (!GuestJobs.TryGetValue(key, out var existing) || existing.ProductId != job.ProductId)
                {
                    if (job.Descriptor != null && !BatchProducts.RestoreFromHost(job.ProductId, job.Descriptor))
                    {
                        Logger.Warning("Rejected an invalid host mixing recipe.");
                        return;
                    }
                }
                GuestJobs[key] = job;
            }
            else GuestJobs.Remove(key);
            RefreshGuest(key);
        }

        private static void RefreshGuest(string key)
        {
            if (GameBridge.NativeSingleton(Interface) is not { } ui ||
                GameBridge.GetMember(ui, "Station") is not { } station || StationId(station) != key) return;
            _nextQuery = Time.unscaledTime + 4;
            AccessTools.Method(ui.GetType(), "StationContentsChanged", Type.EmptyTypes)?.Invoke(ui, null);
        }

        internal static void TickGuest()
        {
            if (!Ready || _pending == null && _watching == null) return;
            try
            {
                float now = Time.unscaledTime;
                if ((_pending == null || now < _deadline) && (_watching == null || now < _nextQuery)) return;
                if (GameBridge.IsHost) return;
                if (_pending != null && now >= _deadline)
                {
                    var key = _pending.Station;
                    bool brick = _pending.Brick;
                    _pending = null;
                    if (brick) { Error(key, "Check the Brick Press output."); return; }
                    Error(key, "No reply. Checking the station…");
                    _nextQuery = 0;
                    CoopLink.Send(null, 'M', new Request { Station = key });
                    RefreshGuest(key);
                }
                if (now < _nextQuery || _watching == null) return;
                _nextQuery = now + 4;
                if (GameBridge.NativeSingleton(Interface) is not { } ui ||
                    GameBridge.GetMember(ui, "Station") is not { } station || StationId(station) != _watching)
                {
                    _watching = null;
                    return;
                }
                if (GuestJobs.ContainsKey(_watching))
                    CoopLink.Send(null, 'M', new Request { Station = _watching });
            }
            catch (Exception e) { Logger.Warning($"Refreshing guest station: {e.GetBaseException().Message}"); }
        }

        internal static void ResetCoop()
        {
            GuestJobs.Clear();
            Recent.Clear();
            LastRequest.Clear();
            _pending = null;
            _brickStroke = null;
            BrickVisuals.Clear();
            HandlerStrokes.Clear();
            _nextPressCheck = 0;
            _pressReported = _finishReported = false;
            _watching = _errorKey = null;
            _deadline = _errorUntil = _nextQuery = 0;
        }
    }
}
