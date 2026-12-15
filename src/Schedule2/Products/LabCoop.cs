using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using S1API.Items;
using S1API.Products;
using Schedule2.Clinic;
using Schedule2.Core.Clinic;
using Schedule2.Core.Lab;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        // PlayerInventory exists only on its owning client. The host chooses
        // the recipe, reserves the station, and commits once on acknowledgement.
        private const char Channel = 'P';
        private enum Action { Inspect, Load, Collect, Accept, Cancel, Identify, Roster }
        private sealed class Request
        {
            public string Station = "";
            public Guid Ticket;
            public Action Operation;
            public string Input = "";
            public int Count;
            [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool Precise;
        }

        private sealed class Response
        {
            public string Station = "";
            public Guid Ticket;
            public string Message = "";
            public string Product = "";
            public string? Descriptor;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public string? Equipment;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public int? NetId;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public StationIdentityRecord[]? Roster;
            [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool Stroke;
            public int Count, ReadyAt;
            public bool Approved;
        }

        private sealed class Reservation
        {
            internal int Peer;
            internal Request Request = null!;
            internal Response Offer = null!;
            internal LabBatch Batch = null!;
            internal string Key = "";
            internal float Until;
        }

        private static readonly Dictionary<string, Reservation> Reservations = new();
        private static readonly Dictionary<int, float> InspectedAt = new();
        private static readonly Queue<(int Peer, Guid Ticket)> Completed = new();
        private static Response? _view;
        private static Request? _waiting;
        private static object? _selectedSlot;
        private static bool? _accepted;
        private static float _refresh, _deadline, _retry, _rescanAt;

        private static void Discover(ItemDefinition definition)
        {
            try
            {
                if (definition is CustomProductDefinition product &&
                    !ProductManager.DiscoveredProducts.Any(item => item.ID == product.ID)) product.Discover();
            }
            catch (Exception error) { Logger.Warning($"Discovering a lab product: {error.GetBaseException().Message}"); }
        }

        internal static void Announce(string id, BatchProducts.BatchDescriptor data) =>
            CoopLink.Broadcast(Channel, new Response
            {
                Product = id, Descriptor = JsonConvert.SerializeObject(data, Formatting.None)
            });

        private static void GuestInteract(InstalledStation station, string key, bool execute)
        {
            if (_waiting != null) { station.Show("Waiting for the host…", status: true); return; }
            float now = Time.unscaledTime;
            if (_view?.Station != key && _view != null) { _view = null; _refresh = 0; }
            if (now >= _refresh)
            {
                CoopLink.Send(null, Channel, new Request { Station = key });
                _refresh = now + 2;
            }
            if (_view == null) { station.Show("Checking the station…", status: true); return; }
            if (_view.Message.Length > 0) { station.Show(_view.Message, blocked: true); return; }
            var request = new Request { Station = key, Ticket = Guid.NewGuid() };
            if (_view.Count > 0)
            {
                int left = _view.ReadyAt - ClinicModule.Now;
                string output = $"{_view.Count} × {_view.Product}";
                if (left > 0) { station.Show($"{output} · {ClinicMemory.FormatRemaining(left)} left", status: true); return; }
                if (!execute) { station.Show($"Collect {output}"); return; }
                request.Operation = Action.Collect;
                _selectedSlot = null;
            }
            else
            {
                if (FindInput(station.Station, ClinicModule.Now) is not { } load)
                {
                    station.Show(station.Station.Id == PillPress ? "Select loose MDMA, an MDMA mix, Pulse Base or a pill mix" :
                        "Bring a Blotter Cartridge.", blocked: true);
                    return;
                }
                var recipe = load.Batch.Recipe();
                var mix = MixFor(load.Batch);
                var required = mix == null ? recipe : LabRecipe.Restriction(mix.Composition);
                if (required != null && ClinicCoop.HasSnapshot && Locked(station, required, ClinicModule.Rank)) return;
                string label = $"{load.Batch.OutputCount()} × {mix?.Name ?? recipe?.Name ?? "pill mix"}";
                if (!execute)
                {
                    station.Show(LoadLabel(load.Batch, label));
                    return;
                }
                request.Operation = Action.Load;
                request.Input = load.Id;
                request.Count = load.Batch.InputCount;
                Operate(station, key, label, load.Slot, load.Id, request.Count, precise =>
                {
                    if (_waiting != null) return;
                    request.Precise = precise;
                    _selectedSlot = load.Slot;
                    SendRequest(station, request);
                });
                return;
            }
            SendRequest(station, request);
        }

        private static void SendRequest(InstalledStation station, Request request)
        {
            float now = Time.unscaledTime;
            if (!CoopLink.Send(null, Channel, request))
            {
                station.Show("Could not reach the host.", temporary: true);
                return;
            }
            _waiting = request;
            _accepted = null;
            _deadline = now + 8;
            _retry = now + 2;
            station.Show("Waiting for the host…", status: true);
        }

        private static bool Reserved(string key)
        {
            if (Reservations.Count == 0) return false;
            if (Reservations.ContainsKey(key)) return true;
            foreach (var reservation in Reservations.Values)
                if (reservation.Key == key) return true;
            return false;
        }

        // A GUID can arrive late or change after pickup. Only reuse a hit
        // while the target still owns that GUID. Never cache a missing item.
        private static InstalledStation? Locate(string key, bool includeInactive = false)
        {
            bool Matches(InstalledStation s) =>
                s.Target != null && (includeInactive || s.Target.activeInHierarchy) && s.Id == key;

            if (string.IsNullOrEmpty(key)) return null;
            if (StationsById.TryGetValue(key, out var cached))
            {
                if (Matches(cached)) return cached;
                StationsById.Remove(key);
            }
            foreach (var station in Stations.Values)
            {
                if (!Matches(station)) continue;
                StationsById[key] = station;
                return station;
            }
            return null;
        }

        internal static void Receive(int? peer, string body)
        {
            if (peer is int sender)
            {
                if (body.Length <= 512 && CoopLink.Read<Request>(body) is { } request &&
                    request.Input is { Length: <= 256 })
                {
                    if (request.Operation == Action.Roster)
                    {
                        if (request.Ticket != Guid.Empty) Respond(sender, request);
                        return;
                    }
                    if (Guid.TryParseExact(request.Station, "D", out var guid) && guid != Guid.Empty)
                        Respond(sender, request);
                }
                return;
            }
            if (CoopLink.Read<Response>(body) is not { } reply) return;
            if (reply.Stroke)
            {
                StrikePress(reply.Station);
                return;
            }
            if (reply.Roster != null)
            {
                ReceiveRoster(reply.Roster);
                return;
            }
            if (reply.Equipment != null)
            {
                RestoreClock(reply.Station, reply.Ticket, reply.Equipment, reply.NetId ?? -1);
                return;
            }
            if (reply.Descriptor != null)
            {
                BatchProducts.RestoreFromHost(reply.Product, reply.Descriptor);
                return;
            }
            if (reply.Ticket == Guid.Empty)
            {
                if (_waiting == null) _view = reply;
                return;
            }
            if (_waiting is not { } pending || reply.Station != pending.Station || reply.Ticket != pending.Ticket) return;
            if (reply.Approved)
            {
                if (!_accepted.HasValue)
                {
                    _accepted = false;
                    try
                    {
                        if (pending.Operation == Action.Load && reply.Product == pending.Input && reply.Count == pending.Count &&
                            _selectedSlot != null && GameBridge.GetMember(_selectedSlot, "ItemInstance") is { } item &&
                            !MixingStations.Packaged(item))
                            _accepted = GameBridge.TryTakeLocal(_selectedSlot, pending.Input, pending.Count);
                        else if (pending.Operation == Action.Collect && reply.Count is > 0 and <= PillBatches.StackLimit &&
                                 ItemManager.GetDefinition(reply.Product) is CustomProductDefinition product)
                            _accepted = GameBridge.TryGiveLocal(product, reply.Count);
                    }
                    finally { Acknowledge(pending); }
                }
                else Acknowledge(pending);
                return;
            }
            ClearWaiting();
            if (reply.Message.Length != 0) Locate(reply.Station)?.Show(reply.Message, temporary: true);
        }

        private static void Acknowledge(Request pending)
        {
            CoopLink.Send(null, Channel, new Request { Station = pending.Station, Ticket = pending.Ticket,
                Operation = _accepted == true ? Action.Accept : Action.Cancel });
            _retry = Time.unscaledTime + 1;
        }

        private static void Respond(int peer, Request request)
        {
            string id = request.Station;
            if (request.Operation == Action.Roster)
            {
                if (request.Ticket != Guid.Empty) SendRoster(peer, request.Ticket);
                return;
            }
            if (request.Operation == Action.Identify)
            {
                if (request.Ticket != Guid.Empty) Identify(peer, id, request.Ticket);
                return;
            }
            if (LabSaveData.Batches is not { } batches) return;
            var reply = new Response { Station = id, Ticket = request.Ticket };
            void Send(string message)
            {
                reply.Message = message;
                CoopLink.Send(peer, Channel, reply);
            }
            bool inspect = request.Operation == Action.Inspect;
            if (inspect != (request.Ticket == Guid.Empty)) return;
            if (Reservations.TryGetValue(id, out var held) && held.Peer == peer && held.Request.Ticket == request.Ticket)
            {
                if (request.Operation is not (Action.Accept or Action.Cancel))
                {
                    CoopLink.Send(peer, Channel, held.Offer);
                    return;
                }
                Reservations.Remove(id);
                Completed.Enqueue((peer, request.Ticket));
                if (Completed.Count > 128) Completed.Dequeue();
                bool load = held.Request.Operation == Action.Load;
                if (request.Operation == Action.Cancel)
                {
                    Send(load ? "Check the selected stack." : "Check inventory space and try again.");
                    return;
                }
                if (load) batches[id] = held.Batch;
                else
                {
                    batches.Remove(held.Key);
                    RecordPress(held.Batch, held.Offer.Product);
                    if (ItemManager.GetDefinition(held.Offer.Product) is { } product) Discover(product);
                }
                Send(!load ? "Batch collected." : held.Batch.StationId == PillPress && held.Request.Precise
                    ? "Perfect press · 45 min" : "Batch started.");
                return;
            }
            if (!inspect && Completed.Contains((peer, request.Ticket))) { Send(""); return; }
            if (request.Operation is not (Action.Inspect or Action.Load or Action.Collect)) return;
            if (inspect && InspectedAt.TryGetValue(peer, out float last) && Time.unscaledTime - last < .4f) return;
            InspectedAt[peer] = Time.unscaledTime;
            if (CoopLink.PlayerFor(peer) is not { } player || player.IsDead || player.IsUnconscious ||
                player.IsReadyToSleep || player.IsSleeping || Locate(id) is not { } station ||
                (station.Target.transform.position - player.Position).sqrMagnitude > 25)
            { Send("Move closer to the station."); return; }
            if (Reserved(id) || Reservations.Values.Any(r => r.Peer == peer))
            { Send("Station in use."); return; }

            string? key = FindBatchKey(station, batches);
            LabBatch? batch = key == null ? null : batches[key];
            if (inspect && batch == null) { Send(""); return; }
            if (request.Operation == Action.Load)
            {
                if (batch != null) { Send("A batch is already in the station."); return; }
                batch = ResolveInput(station.Station.Id, request.Input, request.Count, ClinicModule.Now);
                if (batch == null || batch.InputCount != request.Count)
                { Send("Check the station and its input."); return; }
                batch.BeginPress(ClinicModule.Now, request.Precise);
            }
            if (batch == null || batch.StationId != station.Station.Id || batch.OutputCount() is < 1 or > PillBatches.StackLimit)
            { Send("Check the station and its input."); return; }
            var standard = batch.Recipe();
            var mix = MixFor(batch);
            if (standard == null && mix == null) { Send("This recipe is unavailable."); return; }
            var gate = mix == null ? standard : LabRecipe.Restriction(mix.Composition);
            if (gate != null && !gate.Available(ClinicModule.Rank))
            { Send($"{gate.Name} requires {LabProducts.RequiredRank(gate)}"); return; }
            if (inspect)
            {
                reply.ReadyAt = batch.ReadyAt;
                reply.Count = batch.OutputCount();
                reply.Product = mix?.Name ?? standard!.Name;
                Send("");
                return;
            }
            if (standard != null && ItemManager.GetDefinition(standard.Output) is not CustomProductDefinition)
            { Send("This product is unavailable."); return; }
            if (request.Operation == Action.Load)
            {
                reply.Product = request.Input;
                reply.Count = request.Count;
            }
            else
            {
                if (key == null || batch.ReadyAt > ClinicModule.Now) { Send("The batch isn't ready."); return; }
                reply.Count = batch.OutputCount();
                if (mix == null) reply.Product = standard!.Output;
                else
                {
                    if (BatchProducts.Create(mix) is not { } product) { Send("This batch is unavailable."); return; }
                    reply.Product = product.ID;
                    Announce(product.ID, mix);
                }
            }
            reply.Approved = true;
            Reservations[id] = new Reservation { Peer = peer, Request = request, Batch = batch,
                Key = key ?? id, Offer = reply, Until = Time.unscaledTime + 30 };
            if (!CoopLink.Send(peer, Channel, reply)) Reservations.Remove(id);
        }

        internal static void Tick()
        {
            float now = Time.unscaledTime;
            if (_rescanAt > 0 && now >= _rescanAt) RecoverStations(now);
            CheckClocks(now);
            try { TickWorkers(now); }
            catch (Exception error)
            {
                ResetWorkers();
                _nextWorkerTick = now + 5;
                UI.ClinicUI.ReportFailure("Updating lab workers", error);
            }
            if (Reservations.Count != 0)
            {
                foreach (var entry in Reservations)
                    if (now >= entry.Value.Until) { Reservations.Remove(entry.Key); break; }
            }
            if (_waiting == null) return;
            if (now >= _deadline)
            {
                Locate(_waiting.Station)?.Show("Check the station again.", temporary: true);
                ClearWaiting();
            }
            else if (now >= _retry && _accepted.HasValue) Acknowledge(_waiting);
        }

        private static void ClearWaiting()
        {
            _waiting = null;
            _accepted = null;
            _selectedSlot = null;
            _view = null;
            _refresh = 0;
        }

        internal static void ResetCoop()
        {
            PressLever.Reset();
            ClearWaiting();
            Reservations.Clear();
            InspectedAt.Clear();
            Completed.Clear();
            ClearRecovery();
            ResetClocks();
            ResetWorkers();
            _rescanAt = 0;
        }
    }
}
