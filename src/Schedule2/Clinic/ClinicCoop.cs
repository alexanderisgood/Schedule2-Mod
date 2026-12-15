using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Entities;
using S1API.Logging;
using S1API.Money;
using Schedule2.Config;
using Schedule2.Core.Clinic;
using Schedule2.Core.Minigame;
using Schedule2.Core.Opioids;
using Schedule2.Minigame;
using Schedule2.Products;
using UnityEngine;

namespace Schedule2.Clinic
{
    // One clinic per save. Cash and inventory live on the owning client. The host
    // owns the appointment, its result, all progression and the uncollected scripts.
    internal static class ClinicCoop
    {
        private const char Channel = 'C';
        private static readonly Log Logger = new("Schedule2.Clinic");
        private static readonly System.Random Rolls = new();
        private static readonly List<VisitInput> Moves = new();
        private static readonly Dictionary<string, (Guid Id, OpioidTier Tier, int Count)> Deliveries = new();
        private static (int Peer, Player Guest, string PatientId, Guid Ticket, ScamSession Session, float Until)? _visit;
        private static Request? _pending;
        private static Guid _ticket, _lastPickup;
        private static float _nextSync, _deadline;
        private static bool _dismissed, _missingPatient;

        internal static bool Reserved => _visit.HasValue;
        internal static bool HasSnapshot { get; private set; }
        internal static int HostRank { get; private set; }
        internal static ClinicMemory Snapshot { get; private set; } = new();

        private sealed class Request
        {
            public string Action = "";
            public Guid Id;
            public Guid Ticket;
            public OpioidTier Tier;
            public string Selection = "";
            public VisitInput[]? Inputs;
        }

        // Explicitly exclude other patients, outfits, contacts and saved orders.
        private sealed class Reply
        {
            public Guid Id;
            public string Message = "";
            public int Rank;
            public int Trust, Dealer, Scams, Heat, BanUntil, ScriptDay, Filled;
            public int CodeineDay, CodeineIssued;
            public bool SecondOpinion, DocksUnlocked, EliteUnlocked;
            public Dictionary<OpioidTier, int> Cooldowns = new();
            public Dictionary<OpioidTier, int>? Pickups;
            public Guid Ticket;
            public int Roll, Suspicion, Corruptibility;
            public double Difficulty;
            public OpioidTier Issued;
            public int Count;
            public Guid Outstanding;
        }

        private static string? Patient(Player guest)
        {
            if (GameBridge.GetMember(guest, "S1Player") is not { } native) return null;
            string? id = GameBridge.GetMember(native, "PlayerCode") as string;
            if (string.IsNullOrEmpty(id)) id = GameBridge.GetMember(native, "SteamID")?.ToString();
            if (string.IsNullOrEmpty(id) || id == "0") return null;
            // Never put network IDs in the display data or log.
            using var hash = System.Security.Cryptography.SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(id)));
        }

        private static bool IsScript(OpioidTier tier) =>
            tier is OpioidTier.Codeine or OpioidTier.Percs or OpioidTier.Morphine;

        private static bool Respond(int peer, string patient, Reply result)
        {
            var state = ClinicModule.State;
            result.Rank = ClinicModule.Rank;
            result.Trust = state.VanceTrust;
            result.Dealer = state.DealerTrust;
            result.Scams = state.ScamCount;
            result.Heat = state.AuditHeat;
            result.BanUntil = state.BanUntil;
            result.ScriptDay = state.ScriptDay;
            result.Filled = state.ScriptsOnDay;
            result.CodeineDay = state.CodeineDay;
            state.GuestCodeineIssued.TryGetValue(patient, out result.CodeineIssued);
            result.SecondOpinion = state.SecondOpinion;
            result.DocksUnlocked = state.UnlockedTiers?.Contains(OpioidTier.Heroin) == true;
            result.EliteUnlocked = state.UnlockedTiers?.Contains(OpioidTier.Fentanyl) == true;
            result.Cooldowns = state.NextScript;
            state.GuestScripts.TryGetValue(patient, out result.Pickups);
            return CoopLink.Send(peer, Channel, result);
        }

        internal static void Receive(int? peer, string body)
        {
            if (peer is int sender)
            {
                if (CoopLink.Read<Request>(body) is not { } request) return;
                if (CoopLink.PlayerFor(sender) is not { } guest || Patient(guest) is not { } id)
                {
                    if (!_missingPatient) Logger.Warning("Waiting for the authenticated clinic player's character ID.");
                    _missingPatient = true;
                    return;
                }
                _missingPatient = false;
                Process(sender, guest, id, request);
            }
            else if (CoopLink.Read<Reply>(body) is { } reply) Apply(reply);
        }

        private static void Process(int peer, Player guest, string id, Request request)
        {
            var result = new Reply { Id = request.Id };
            void ReplyWith(string message)
            {
                result.Message = message;
                Respond(peer, id, result);
            }

            if (request.Action == "status")
            {
                // If the acknowledgment was lost, query the recipient before offering another stack.
                if (Deliveries.TryGetValue(id, out var outstanding)) result.Outstanding = outstanding.Id;
                Respond(peer, id, result);
                return;
            }
            if (request.Action == "cancel")
            {
                if (_visit is { } old && old.Peer == peer && old.Guest == guest && old.Ticket == request.Ticket)
                    _visit = null;
                return;
            }
            if (request.Id == Guid.Empty) return;
            if (request.Action is "accepted" or "full")
            {
                if (!Deliveries.TryGetValue(id, out var grant) || grant.Id != request.Id) return;
                Deliveries.Remove(id);
                if (request.Action == "accepted" && ClinicModule.State.ConfirmPickup(grant.Tier, grant.Count, id))
                    OpioidRegistry.DiscoverPrescription(grant.Tier);
                Respond(peer, id, new Reply());
                return;
            }
            var visit = _visit;
            if (request.Action == "finish")
            {
                if (visit is not { } current || current.Peer != peer || current.Guest != guest || current.PatientId != id ||
                    current.Ticket != request.Ticket || Time.unscaledTime > current.Until)
                { ReplyWith("This appointment has expired."); return; }
                // End the reservation even if the patient walked away or became incapacitated.
                _visit = null;
            }
            if (guest.IsDead || guest.IsUnconscious) { ReplyWith("Come back when you're feeling better."); return; }
            if (request.Action == "seed")
            {
                if (!PoppyGarden.SeedVarieties.Any(v => PoppyGarden.SeedInfo(v).Id == request.Selection)) return;
                ReplyWith(SeedDealer.CheckAccess(guest.Position) ?? "");
                return;
            }
            if (!ClinicLocation.NearClinic(guest.Position)) { ReplyWith("Go to Vance Walk-In first."); return; }
            var state = ClinicModule.State;
            OpioidTier tier = request.Tier;
            if (request.Action == "begin" && IsScript(tier))
            {
                if (Reserved || ScamMinigameUI.AppointmentInProgress)
                {
                    ReplyWith("Vance is seeing another patient. Try again in a moment.");
                    return;
                }
                if (state.ClinicBlock(tier, ClinicModule.Now, ClinicModule.Rank, ClinicModule.Open, id) is { } reason)
                { ReplyWith(reason); return; }
                var story = AilmentDatabase.All.FirstOrDefault(s => s.Id == request.Selection);
                if (story == null) return;
                string outfit = ClinicModule.GetOutfit(guest);
                result.Suspicion = state.BeginVisit(tier, ClinicModule.Now, story.Id, outfit);
                result.Corruptibility = state.Corruptibility;
                result.Roll = Rolls.Next();
                result.Difficulty = ModConfig.DifficultyMultiplier;
                result.Ticket = Guid.NewGuid();
                var session = new ScamSession(tier, story, outfit, result.Suspicion, result.Corruptibility,
                    result.Difficulty, new System.Random(result.Roll));
                if (Respond(peer, id, result))
                    _visit = (peer, guest, id, result.Ticket, session, Time.unscaledTime + 300);
                return;
            }

            int requested = ClinicMemory.ReceptionPickup;
            if (request.Action == "finish" && visit is { } completed)
            {
                if (request.Inputs == null || !completed.Session.Replay(request.Inputs))
                { ReplyWith("Vance couldn't verify your appointment."); return; }
                tier = completed.Session.Tier;
                result.Message = ClinicModule.Complete(completed.Session, guest, id, out requested);
                if (requested == 0)
                { Respond(peer, id, result); return; }
            }
            else if (request.Action != "claim" || !IsScript(tier)) return;

            if (Deliveries.ContainsKey(id)) { ReplyWith("Your last pickup is still being confirmed."); return; }
            result.Count = state.PickupQuantity(tier, requested, id);
            if (result.Count == 0)
            { ReplyWith("Nothing left to collect."); return; }
            result.Issued = tier;
            // Keep the prescription in the save until the patient's inventory accepts it.
            // A second pickup is blocked while the reservation is outstanding.
            if (Respond(peer, id, result)) Deliveries[id] = (request.Id, tier, result.Count);
        }

        private static string Ask(Request request)
        {
            if (_pending != null) return "Waiting for confirmation…";
            request.Id = Guid.NewGuid();
            if (!CoopLink.Send(null, Channel, request)) return "The clinic connection is unavailable. Please try again.";
            _pending = request;
            _dismissed = false;
            _deadline = Time.unscaledTime + 12;
            return "Waiting for confirmation…";
        }

        internal static string RequestVisit(OpioidTier tier, AilmentCoverStory story) =>
            ClinicModule.CheckTier(tier) ?? Ask(new Request { Action = "begin", Tier = tier, Selection = story.Id });

        internal static string PurchaseSeed(string id) => SeedDealer.CheckAccess() ??
            Ask(new Request { Action = "seed", Selection = id });

        internal static string Claim(OpioidTier tier) => ClinicModule.CheckVisit() ??
            Ask(new Request { Action = "claim", Tier = tier });

        internal static string Finish(ScamSession session)
        {
            if (_ticket == Guid.Empty) return "The appointment ended.";
            var request = new Request { Action = "finish", Ticket = _ticket, Tier = session.Tier, Inputs = Moves.ToArray() };
            _ticket = Guid.Empty;
            session.Input -= Moves.Add;
            Moves.Clear();
            return Ask(request);
        }

        internal static void Dismiss() => _dismissed = true;

        private static void ConfirmPickup(Guid id) =>
            CoopLink.Send(null, Channel, new Request { Id = id, Action = id == _lastPickup ? "accepted" : "full" });

        private static void Apply(Reply result)
        {
            if (result.Cooldowns == null) return;
            HostRank = result.Rank;
            Snapshot = new ClinicMemory {
                VanceTrust = result.Trust, DealerTrust = result.Dealer, ScamCount = result.Scams,
                AuditHeat = result.Heat, BanUntil = result.BanUntil, SecondOpinion = result.SecondOpinion,
                ScriptDay = result.ScriptDay, ScriptsOnDay = result.Filled, NextScript = result.Cooldowns,
                CodeineDay = result.CodeineDay, CodeineIssued = result.CodeineIssued,
                ScriptsToClaim = result.Pickups ?? new()
            };
            if (result.DocksUnlocked) Snapshot.UnlockedTiers.Add(OpioidTier.Heroin);
            if (result.EliteUnlocked) Snapshot.UnlockedTiers.Add(OpioidTier.Fentanyl);
            HasSnapshot = true;
            if (result.Outstanding != Guid.Empty && result.Outstanding != _pending?.Id)
                ConfirmPickup(result.Outstanding);
            if (_pending is not { } request || request.Id != result.Id)
            {
                if (result.Count > 0 && result.Id != Guid.Empty) ConfirmPickup(result.Id);
                if (result.Ticket != Guid.Empty && result.Ticket != _ticket)
                    CoopLink.Send(null, Channel, new Request { Action = "cancel", Ticket = result.Ticket });
                return;
            }
            _pending = null;
            bool show = !_dismissed && ScamMinigameUI.IsOpen;
            if (request.Action == "begin" && result.Ticket != Guid.Empty)
            {
                string? blocked = ClinicModule.CheckTier(request.Tier);
                if (!show || blocked != null)
                {
                    CoopLink.Send(null, Channel, new Request { Action = "cancel", Ticket = result.Ticket });
                    if (show) ScamMinigameUI.ShowNotice(blocked!);
                    return;
                }
                var story = AilmentDatabase.All.Single(s => s.Id == request.Selection);
                var session = new ScamSession(request.Tier, story, "", result.Suspicion, result.Corruptibility,
                    result.Difficulty, new System.Random(result.Roll));
                _ticket = result.Ticket;
                Moves.Clear();
                session.Input += Moves.Add;
                Money.ChangeCashBalance(-OpioidEconomyRules.ClinicFee(request.Tier));
                ScamMinigameUI.StartVisit(session);
                return;
            }
            if (request.Action == "seed")
            {
                if (show) ScamMinigameUI.OpenSeedDealer(result.Message.Length == 0
                    ? SeedDealer.BuyLocal(request.Selection) : result.Message);
                return;
            }
            int requested = request.Action == "finish" ? result.Count : ClinicMemory.ReceptionPickup;
            if (request.Action is "claim" or "finish" && result.Count > 0 &&
                result.Issued == request.Tier && IsScript(result.Issued) &&
                Snapshot.PickupQuantity(result.Issued, requested) == result.Count)
            {
                bool given = false;
                try
                {
                    given = ClinicModule.CheckVisit() == null && OpioidRegistry.TryGivePrescription(result.Issued, result.Count);
                }
                finally
                {
                    if (given) _lastPickup = request.Id;
                    ConfirmPickup(request.Id);
                }
                result.Message = given ? ClinicModule.Receipt(result.Issued, result.Count,
                    Snapshot.ScriptsToClaim[result.Issued] - result.Count) :
                    "Your prescription is still at reception. Make room and try again.";
            }
            if (show) ScamMinigameUI.ShowNotice(result.Message);
        }

        internal static void Tick()
        {
            if (GameBridge.IsHost)
            {
                if (_visit is { } visit && (Time.unscaledTime > visit.Until || !Player.All.Contains(visit.Guest)))
                    _visit = null;
                return;
            }
            if (_pending != null && Time.unscaledTime >= _deadline)
            {
                _pending = null;
                if (!_dismissed && ScamMinigameUI.IsOpen) ScamMinigameUI.ShowNotice("Reception didn't answer. Try again.");
            }
            if (Time.unscaledTime < _nextSync) return;
            _nextSync = Time.unscaledTime + 1;
            if (Player.Local == null) return;
            if (HasSnapshot) _nextSync = Time.unscaledTime + 5;
            CoopLink.Send(null, Channel, new Request { Action = "status" });
        }

        internal static void Reset()
        {
            _visit = null;
            _pending = null;
            _ticket = _lastPickup = Guid.Empty;
            _nextSync = 0;
            _missingPatient = _dismissed = HasSnapshot = false;
            HostRank = 0;
            Snapshot = new ClinicMemory();
            Deliveries.Clear();
            Moves.Clear();
        }
    }
}
