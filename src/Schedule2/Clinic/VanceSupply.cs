using System;
using System.Linq;
using S1API.DeadDrops;
using S1API.Entities;
using S1API.Map;
using S1API.Money;
using S1API.Quests;
using Schedule2.Core.Clinic;
using Schedule2.Core.Opioids;
using Schedule2.Products;

namespace Schedule2.Clinic
{
    internal static class VanceSupply
    {
        private static ClinicMemory State => ClinicModule.State;
        private static int Now => ClinicModule.Now;
        private static int Rank => ClinicModule.Rank;
        private const string QuestId = "a130a5e4-5da8-4f09-b20e-0cec234cce56";
        private static NPCSupplier? _restoredSupplier;

        internal static SecondOpinionQuest? Quest { get; private set; }

        internal static void Reset()
        {
            _restoredSupplier = null;
            Quest = null;
        }

        internal static void Refresh(DrVanceNPC? doctor = null)
        {
            if (!GameBridge.IsHost) return;
            // Unlock sends a network request. Native deliveries have their own
            // relationship gate and can stay disabled after the supplier unlock.
            // Restore once per spawned Vance, retrying if his component isn't ready.
            if (State.SecondOpinion && doctor?.Supplier is { } supplier &&
                !ReferenceEquals(_restoredSupplier, supplier) && supplier.IsSupplier)
            {
                if (!supplier.DeliveriesEnabled) supplier.Unlock();
                _restoredSupplier = supplier;
            }

            if (!State.SecondOpinion && !State.QuestOffered && !SecondOpinionQuest.Eligible(State, Rank)) return;
            if (Quest == null)
            {
                Quest = QuestManager.GetQuestByName("Second Opinion") as SecondOpinionQuest
                    ?? (SecondOpinionQuest)QuestManager.CreateQuest<SecondOpinionQuest>(QuestId);
            }
            if (!State.SecondOpinion && !Quest.Active && ClinicLocation.IsPlaced)
            {
                Quest.Offer(ClinicLocation.BackPosition);
                State.QuestOffered = true;
            }
        }

        internal static string ReadLedger()
        {
            string? blocked = ClinicModule.CheckAccess();
            if (blocked != null) return blocked;
            State.FoundClue = true;
            Refresh();
            return "An off-book ledger lists appointments under false names. Bring it up with Vance once you reach Hustler II.";
        }

        internal static string Confront()
        {
            string? blocked = ClinicModule.CheckAccess();
            if (blocked != null) return blocked;
            if (State.SecondOpinion) return DrVanceDialogue.Backroom;
            if (!SecondOpinionQuest.Eligible(State, Rank))
                return "Reach Hustler II and finish three appointments or read the ledger in the exam room.";
            if (NPC.Get(DrVanceNPC.Id)?.Supplier is not { } supplier || !supplier.IsSupplier)
                return "Vance hasn't arrived at the clinic yet.";

            Refresh();
            supplier.Unlock();
            _restoredSupplier = supplier;
            State.SecondOpinion = true;
            State.VanceTrust = Math.Min(100, State.VanceTrust + 10);
            Quest?.Conclude();
            ClinicModule.UpdateProgression();
            ClinicLocation.OpenBackRoom();
            return "Second Opinion complete. Vance will take orders at the back window.";
        }

        internal static int OrderPrice(OpioidTier tier) => tier switch
        {
            OpioidTier.Morphine => 110,
            OpioidTier.Heroin => 120,
            OpioidTier.Fentanyl => 255,
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        internal static string? CheckOrder(OpioidTier tier)
        {
            string? blocked = ClinicModule.CheckAccess();
            if (blocked != null) return blocked;
            if (!State.SecondOpinion) return "Complete Second Opinion first.";
            if (!State.CanAccess(tier, Rank))
            {
                var spec = OpioidCatalog.GetSpec(tier);
                return $"Requires {spec.RankName}, Vance trust {spec.RequiredVanceTrust}, and dealer trust {spec.RequiredDealerTrust}.";
            }
            if (State.PendingDrop.HasValue) return "Pick up the existing order first.";
            if (Now < State.NextOrder) return $"Next order in {ClinicMemory.FormatRemaining(State.NextOrder - Now)}.";
            float limit = OpioidEconomyRules.ComputeSupplierOrderLimit(State.VanceTrust, Rank);
            int orderCost = OrderPrice(tier) * OrderQuantity(tier);
            if (orderCost > limit) return "This order exceeds your wholesale limit.";
            if (Money.GetCashBalance() < orderCost) return "You need more cash.";
            return null;
        }

        internal static int OrderQuantity(OpioidTier tier)
        {
            float limit = OpioidEconomyRules.ComputeSupplierOrderLimit(State.VanceTrust, Rank);
            int capacity = Math.Max(1, (int)(limit / OrderPrice(tier)));
            int allocation = 1 + (State.VanceTrust - OpioidCatalog.GetSpec(tier).RequiredVanceTrust) / 15;
            return Math.Clamp(allocation, 1, Math.Min(4, capacity));
        }

        internal static string PlaceOrder(OpioidTier tier)
        {
            string? blocked = CheckOrder(tier);
            if (blocked != null) return blocked;

            bool meetup = tier == OpioidTier.Morphine;
            DeadDropInstance? drop = meetup ? null : FindDrop(tier);
            if (!meetup && drop == null) return "Vance can't use that stash today.";

            int quantity = OrderQuantity(tier);
            Money.ChangeCashBalance(-OrderPrice(tier) * quantity);
            State.PendingDrop = tier;
            State.PendingUnits = quantity;
            State.IsMeetup = meetup;
            State.DropId = drop?.GUID;
            State.DropReady = Now + (meetup ? 20 : 60);
            State.NextOrder = Now + ClinicMemory.SupplierInterval;
            ClinicLocation.RefreshDrop();
            return meetup ? "Meet Vance at the back window in 20 minutes." : $"Pickup in 1 hour at {DropLabel(drop!)}.";
        }

        internal static string OrderStatus()
        {
            if (State.PendingDrop is not { } tier)
                return "No pickup scheduled.";
            string location = State.IsMeetup ? "back window" : DropLabel(CurrentDrop());
            string time = State.DropReady > Now ? $"ready in {ClinicMemory.FormatRemaining(State.DropReady - Now)}" : "ready now";
            return $"{Math.Max(1, State.PendingUnits)} × {OrderLabel(tier)} · {location} · {time}.";
        }

        internal static DeadDropInstance? CurrentDrop() =>
            State.DropId == null ? null : DeadDropManager.GetByGUID(State.DropId);

        internal static string Claim()
        {
            if (!GameBridge.IsHost || Player.Local == null || !ClinicModule.Ready || State.PendingDrop is not { } tier)
                return "There is no order to collect.";
            if (State.IsMeetup && ClinicModule.CheckAccess() != null)
                return "Use the back window at the clinic.";
            if (!State.IsMeetup && (CurrentDrop() is not { } drop || (drop.Position - Player.Local.Position).sqrMagnitude > 25))
                return "Go to the scheduled pickup point.";
            if (Now < State.DropReady) return OrderStatus();

            int amount = Math.Max(1, State.PendingUnits);
            bool received = tier switch
            {
                OpioidTier.Morphine => ClinicModule.GiveProduct(tier, amount),
                OpioidTier.Heroin => GivePrecursor(OpioidCatalog.AceticPrecursorId, amount),
                OpioidTier.Fentanyl => GivePrecursor(OpioidCatalog.SyntheticPrecursorId, amount),
                _ => false
            };
            if (!received) return "Make room in your inventory and try again.";

            State.PendingDrop = null;
            State.PendingUnits = 0;
            State.DropId = null;
            State.VanceTrust = Math.Min(100, State.VanceTrust + 4);
            ClinicModule.UpdateProgression();
            ClinicLocation.RefreshDrop();
            return $"Collected {amount} × {OrderLabel(tier)}.";
        }

        internal static string OrderLabel(OpioidTier tier) => tier switch
        {
            OpioidTier.Morphine => "Morphine ampoules",
            OpioidTier.Heroin => "Docks supply",
            OpioidTier.Fentanyl => "Elite supply",
            _ => ""
        };

        private static string DropLabel(DeadDropInstance? drop) =>
            drop == null ? "scheduled dead drop" : $"{drop.Name}, {drop.Region}";

        private static bool GivePrecursor(string id, int amount) =>
            OpioidRegistry.GetPrecursorDefinition(id) is { } definition && GameBridge.TryGive(definition, amount);

        private static DeadDropInstance? FindDrop(OpioidTier tier) =>
            DeadDropManager.All.FirstOrDefault(drop => tier == OpioidTier.Heroin
                ? drop.Region == Region.Docks
                : drop.Region == Region.Suburbia || drop.Region == Region.Uptown);
    }
}
