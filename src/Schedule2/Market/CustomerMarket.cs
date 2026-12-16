using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using S1API.Economy;
using S1API.Entities;
using S1API.GameTime;
using S1API.Items;
using S1API.Logging;
using S1API.Map;
using S1API.Messaging;
using S1API.Products;
using Schedule2.Clinic;
using Schedule2.Core.Market;
using Schedule2.Core.Performance;
using Schedule2.Playtest;
using Schedule2.Products;
using UnityEngine;

namespace Schedule2.Market
{
    public sealed partial class CustomerMarket : ISchedule2Module
    {
        private static readonly Log Logger = new Log("Schedule2.Market");
        private static readonly Dictionary<string, NPC> Buyers = new Dictionary<string, NPC>();
        private static readonly List<KeyValuePair<string, string>> BuyerNames = new();
        private static readonly Dictionary<string, (string Name, bool Visitor)> Identities = new();
        private static readonly HashSet<string> PromptedReservations = new HashSet<string>();
        private static readonly Dictionary<Type, MethodInfo?> TotalAmountMethods = new();
        private static PropertyInfo? _registryProperty;
        private static FieldInfo? _registryField;
        private static object? _update;
        private static int _lastMinute = -1;
        private static int _npcRegistryCount;
        private static int _buyerRevision;
        private static bool _nativeContractsReady;
        private static bool _reportedFailure;
        private static bool _reportedReady;
        private static int _lastReferralDay = -1;
        private static bool _sleepPending;

        public int Order => 30;

        internal static bool Ready => ClinicModule.Ready && GameBridge.IsHost && Player.Local != null;
        internal static MarketState? Group => MarketSaveData.Group;
        internal static RivalMarketState? Rivals => MarketSaveData.Rivals;
        internal static bool CanJoin => Ready && _nativeContractsReady && ClinicModule.Rank >= MarketState.RequiredRank;

        public void Initialize()
        {
            var harmony = new HarmonyLib.Harmony("schedule2.customer-market");
            var customer = GameBridge.GetGameType("ScheduleOne.Economy.Customer");
            try
            {
                if (customer != null && AccessTools.Method(customer, "ShouldTryGenerateDeal", Type.EmptyTypes) is { } scheduling)
                {
                    harmony.Patch(scheduling, prefix: Patch(nameof(NativeSchedule)));
                    _nativeContractsReady = true;
                }
            }
            catch (Exception exception)
            {
                Logger.Warning($"Customer group scheduling is unavailable: {exception.GetBaseException().Message}");
            }
            try { VisitorPreferences.Install(harmony, customer); }
            catch (Exception exception)
            {
                Logger.Warning($"Native visitor preferences unavailable: {exception.GetBaseException().Message}");
            }
            MarketMessages.Install(harmony);
            RivalMarket.Install(harmony);
            CustomerAddictionUI.Install(harmony);
        }

        public void OnPreLoad()
        {
            if (_update != null) MelonCoroutines.Stop(_update);
            _update = null;
            PlaytestActions.Reset();
            GroupSync.Reset();
            DependenceSync.Reset();
            MarketMessages.Reset();
            ResetBuyers();
            _lastMinute = -1;
            _sleepPending = false;
            _reportedReady = false;
            PromptedReservations.Clear();
        }

        public void OnLoadComplete()
        {
            if (_update != null) MelonCoroutines.Stop(_update);
            _update = MelonCoroutines.Start(Update());
        }

        public void OnPreSceneChange()
        {
            PlaytestActions.Reset();
            if (_update != null) MelonCoroutines.Stop(_update);
            _update = null;
            ResetBuyers();
            _lastMinute = -1;
            _lastReferralDay = -1;
            MarketMessages.Reset();
            CustomerAddictionUI.Reset();
            RivalMarket.Reset();
            MarketSaveData.Reset();
            WeedCuts.Reset();
        }

        private static void ResetBuyers()
        {
            _buyerRevision++;
            Buyers.Clear();
            BuyerNames.Clear();
            Identities.Clear();
            _npcRegistryCount = 0;
        }

        private static HarmonyMethod Patch(string name) => new HarmonyMethod(typeof(CustomerMarket), name);

        private static bool NativeSchedule(object __instance, ref bool __result)
        {
            if (Group is not { Joined: true } group || !Ready ||
                GameBridge.GetMember(__instance, "NPC") is not { } npc ||
                GameBridge.GetMember(npc, "ID") is not string id || !group.IsMember(id))
                return true;

            // Keep native in-progress contracts and in-person deals. Replace scheduled
            // inbound orders with the group's stock and demand calculation.
            if (GameBridge.GetMember(__instance, "AssignedDealer") is { } dealer && IsLive(dealer))
                return true;
            __result = false;
            return false;
        }

        internal static bool Join(string name)
        {
            if (!CanJoin || Group is not { } group || !group.Join(ClinicModule.Rank)) return false;
            var title = name.Trim();
            if (title.Length > 0) group.GroupName = title.Substring(0, Math.Min(title.Length, 28));
            SyncBuyers(group);
            RefreshStock(group, true);
            Logger.Msg($"Customer group opened with {Buyers.Count} unlocked customers.");
            MarketMessages.Refresh();
            return true;
        }

        internal static void EditPost()
        {
            if (Ready && Group is { Joined: true } group)
            {
                RefreshStock(group, true, allowEarlyPost: true);
                MarketMessages.Refresh();
            }
        }

        internal static string PlaytestPost(MarketState group, bool sendOrder)
        {
            SyncBuyers(group);
            int now = ClinicModule.Now;
            RefreshStock(group, true, allowEarlyPost: true);
            MarketMessages.Refresh();
            if (group.PostDay != now / 1440) return "Couldn't refresh today's post.";
            if (group.Listings.Count == 0) return "No products are selected for sale in Products.";
            int count = group.Listings.Count(item => group.AvailableStock(item.ProductId) > 0);
            if (!sendOrder) return $"Posted {group.Listings.Count} to {group.GroupName}. {count} in stock.";
            if (count == 0) return "Your listed products are out of stock. Carry stock to test orders.";
            if (Buyers.Count == 0) return "Unlock a customer to receive an order.";

            bool attempted = false;
            var order = group.NextOrder(now, IsAvailable, offerImmediately: request =>
            {
                attempted = true;
                return OfferNativeOrder(Buyers[request.CustomerId], request, now);
            }, preference: ProductPreference, composition: BatchProducts.Composition);
            MarketMessages.Refresh();
            if (order == null) return attempted ? "The game couldn't create a delivery offer." :
                "No free customer. Finish pending deals or try again later.";
            var listing = group.Listings.First(item => item.ProductId == order.ProductId);
            return $"Check Messages for {Buyers[order.CustomerId].FullName}'s order of {order.Quantity} × {listing.Name}.";
        }

        internal static string PlaytestReaction(MarketState group)
        {
            SyncBuyers(group);
            if (Buyers.Count == 0) return "Unlock a customer to test a reaction.";
            var buyer = Buyers.Values.FirstOrDefault(npc => IsAvailable(npc.ID) &&
                !group.Orders.Any(order => order.CustomerId == npc.ID &&
                    order.Status is MarketOrderStatus.Pending or MarketOrderStatus.Accepted));
            if (buyer == null) return "No free customer. Finish pending deals or try again later.";
            CustomerSales.ReportReaction(buyer);
            return $"{buyer.FullName} reported a reaction and won't buy again today.";
        }

        internal static void TogglePrices()
        {
            if (!Ready || Group is not { Joined: true } group) return;
            group.ShowPrices = !group.ShowPrices;
            if (group.ShowPrices && Rivals is { } rivals)
                RivalMarket.RefreshPublicPrices(group, rivals, ClinicModule.Now);
            MarketMessages.Refresh();
        }

        internal static void RecordCaught(string id, bool cancelledContract = false)
        {
            if (!Ready || Group is not { Joined: true } group) return;
            if (cancelledContract) ReleaseOrder(group, id);
            group.RecordCaught(id, ClinicModule.Now);
            MarketMessages.Refresh();
        }

        internal static CustomerDependence? Dependence(string id, bool create = false)
        {
            if (MarketSaveData.Customers is not { } customers) return null;
            if (customers.TryGetValue(id, out var data)) return data;
            if (!create) return null;
            data = new CustomerDependence();
            customers.Add(id, data);
            return data;
        }

        internal static BatchComposition? PromisedBatch(string buyer, string product) =>
            Group?.Orders.FirstOrDefault(order => order.CustomerId == buyer && order.ProductId == product &&
                order.Status == MarketOrderStatus.Accepted)?.PromisedBatch;

        internal static double ProductPreference(string buyer, string product) =>
            BatchProducts.Composition(product) is { } batch
                ? CustomerTaste.Preference(buyer, product, batch, Dependence(buyer),
                    Group?.Members.TryGetValue(buyer, out var member) == true ? member.Name : null) : 0;

        private static void ReleaseOrder(MarketState group, string id)
        {
            var order = group.Orders.FirstOrDefault(candidate => candidate.CustomerId == id &&
                candidate.Status == MarketOrderStatus.Accepted);
            if (order != null) order.Status = MarketOrderStatus.Declined;
        }

        internal static void RecordRefusal(string id)
        {
            if (!Ready || Group is not { Joined: true } group) return;
            ReleaseOrder(group, id);
            MarketMessages.Refresh();
        }

        internal static void RecordReaction(string id)
        {
            if (!Ready || Group is not { Joined: true } group) return;
            group.RecordReaction(id, ClinicModule.Now);
            MarketMessages.Refresh();
        }

        internal static void RecordFeedback(string id, IReadOnlyDictionary<string, int> units, bool clean, bool reaction,
            string? promisedId = null)
        {
            if (!Ready || Group is not { } group || units.Count == 0) return;
            // The server reports both direct and dealer payments here. Give the
            // whole handover one review, even with multiple products or packages.
            if (CustomerTaste.ReviewProduct(units, BatchProducts.Composition) is { } choice &&
                Dependence(id, true) is { } history)
            {
                string product = promisedId ?? WeedCuts.Labels.Listing(choice.ProductId);
                string name = ItemManager.GetDefinition(product)?.Name ?? BatchProducts.Name(choice.Batch.Primary);
                group.RecordFeedback(id, history, product, name, choice.Batch, clean, reaction, ClinicModule.Now,
                    HippieVisitors.Loves(product) ? NPC.Get(id)?.FullName : null);
            }
            else if (clean) group.RecordCleanSale(id, ClinicModule.Now);
            if (group.Joined) MarketMessages.Refresh();
        }

        internal static void RecordDelivery(string id, string productId, int quantity)
        {
            if (!Ready || Group is not { Joined: true } group) return;
            if (Rivals is { } rivals && NPC.Get(id) is { } buyer)
                RivalMarket.RecordSale(rivals, buyer);
            if (group.RecordDelivery(id, productId, quantity, ClinicModule.Now))
                MarketMessages.Refresh();
        }

        private static void AskForReservation(NPC buyer, MarketOrder order, bool retry = false)
        {
            string accept = "s2_hold_" + order.Id;
            string decline = "s2_decline_" + order.Id;
            void Bind(Response reply)
            {
                bool reserve = reply.Label == accept;
                reply.OnTriggered = () => RespondToReservation(buyer, order, reserve);
            }

            // S1API restores response labels on load, but base-game buyers have no
            // custom OnResponseLoaded override. Rebind the inbox when possible.
            if (!retry && GameBridge.GetMember(buyer, "Responses") is List<Response> saved &&
                saved.Any(r => r.Label == accept) && saved.Any(r => r.Label == decline))
            {
                foreach (var reply in saved.Where(r => r.Label == accept || r.Label == decline)) Bind(reply);
            }
            else
            {
                var replies = new[]
                {
                    new Response { Label = accept, Text = "Reserve" },
                    new Response { Label = decline, Text = "Decline" }
                };
                foreach (var reply in replies) Bind(reply);
                string product = ItemManager.GetDefinition(order.ProductId)?.Name ?? order.ProductId;
                buyer.SendTextMessage(retry
                    ? $"Still need {order.Quantity} × {product}. Text back when you've got enough to hold for me."
                    : $"Can you save {order.Quantity} × {product} for tomorrow evening? " +
                      $"I'll pay ${order.Price * order.Quantity:0}. Let me know today.", replies);
            }
            PromptedReservations.Add(order.Id);
        }

        private static void RespondToReservation(NPC buyer, MarketOrder order, bool accept)
        {
            if (!Ready || Group is not { Joined: true } group || !group.Orders.Contains(order) ||
                !order.Reservation || order.Status != MarketOrderStatus.Pending) return;
            RefreshStock(group, false);
            if (group.Respond(order.Id, accept, ClinicModule.Now))
                buyer.SendTextMessage(accept ? "Thanks. See you tomorrow between 6 p.m. and midnight." :
                    "Okay, I'll make other plans.");
            else if (order.Status == MarketOrderStatus.Pending)
                AskForReservation(buyer, order, retry: true);
            else buyer.SendTextMessage("Too late for that one. Maybe next time.");
            MarketMessages.Refresh();
        }

        private static IEnumerator Update()
        {
            const int perFrame = 32;
            var roster = new List<NPC>();
            var staged = new List<(NPC Buyer, string Id, string Name)>();
            while (true)
            {
                float due = Time.unscaledTime + 1f;
                MarketState? preparing = null;
                int day = -1, revision = _buyerRevision;
                try
                {
                    using var timing = FrameTiming.Measure(FrameArea.MarketScan);
                    if (ClinicModule.Ready && Player.Local != null)
                    {
                        GroupSync.Request();
                        MarketMessages.CheckApp();
                        DealerSync.Check();
                        BatchCatalog.Check();
                        if (GameBridge.IsHost && Group is { Joined: true } group &&
                            ClinicModule.Now != _lastMinute && !WaitingForSleep())
                        {
                            LoadBuiltInBuyers();
                            roster.AddRange(NPC.All);
                            day = ClinicModule.Now / 1440;
                            preparing = group;
                        }
                    }
                }
                catch (Exception error) { ReportUpdate(error); }

                // Each customer and relationship lookup crosses into the game.
                // Keep the current membership intact until a complete pass is ready.
                // Stop early on expensive native lookups. The lower bound keeps
                // an ordinary town roster moving even on a very slow machine.
                int minimum = Math.Clamp((roster.Count + 15) / 16, 4, perFrame);
                for (int next = 0; preparing != null && next < roster.Count;)
                {
                    yield return null;
                    try
                    {
                        using var timing = FrameTiming.Measure(FrameArea.MarketScan);
                        if (!Ready || !ReferenceEquals(preparing, Group) || revision != _buyerRevision)
                        {
                            preparing = null;
                            break;
                        }
                        int start = next, end = Math.Min(start + perFrame, roster.Count);
                        while (next < end)
                        {
                            int done = next - start;
                            if (done >= minimum && done % 4 == 0 && timing.OverBudget) break;
                            var npc = roster[next++];
                            if (!npc.Customer.IsCustomer) continue;
                            // Leave a place for contacts unlocked before commit.
                            staged.Add(npc.Relationship.IsUnlocked ? (npc, npc.ID, BuyerName(npc)) : (npc, "", ""));
                        }
                    }
                    catch (Exception error)
                    {
                        preparing = null;
                        ReportUpdate(error);
                    }
                }
                yield return null;
                // Avoid piling the complete membership check and order work on
                // a game tick. The usual validation below also covers this wait.
                if (preparing != null && FrameTiming.Busy) yield return null;
                try
                {
                    if (Ready && !WaitingForSleep())
                    {
                        if (!_reportedReady)
                        {
                            _reportedReady = true;
                            Logger.Msg($"Customer market loaded. Rank index {ClinicModule.Rank}, " +
                                $"save state {Group != null}, scheduling hook {_nativeContractsReady}.");
                        }
                        if (Group is { } group)
                        {
                            if (!group.Joined)
                            {
                                RivalMarket.HideInactive();
                                if (!MarketSaveData.Invited && CanJoin) Invite(group);
                            }
                            int now = ClinicModule.Now;
                            if (now != _lastMinute)
                            {
                                bool firstTick = _lastMinute < 0;
                                _lastMinute = now;
                                CustomerSales.FlushReactions();
                                if (group.Joined)
                                {
                                    using (FrameTiming.Measure(FrameArea.MarketCommit))
                                    {
                                        if (ReferenceEquals(preparing, group) && revision == _buyerRevision &&
                                            day == now / 1440 && SameRoster(roster))
                                            ApplyBuyers(group, CurrentBuyers(staged));
                                        else SyncBuyers(group);
                                    }
                                    using (FrameTiming.Measure(FrameArea.MarketOrders))
                                        Tick(group, _lastMinute, firstTick);
                                }
                            }
                        }
                    }
                }
                catch (Exception error) { ReportUpdate(error); }
                roster.Clear();
                staged.Clear();
                yield return null;
                try
                {
                    using var timing = FrameTiming.Measure(FrameArea.DealerStock);
                    if (ClinicModule.Ready && Player.Local != null) WeedCuts.CheckStock();
                }
                catch (Exception error) { ReportUpdate(error); }
                float left = due - Time.unscaledTime;
                yield return left > 0 ? new WaitForSecondsRealtime(left) : null;
            }
        }

        private static bool SameRoster(List<NPC> roster)
        {
            LoadBuiltInBuyers();
            if (roster.Count != NPC.All.Count) return false;
            for (int i = 0; i < roster.Count; i++)
                if (!ReferenceEquals(roster[i], NPC.All[i])) return false;
            return true;
        }

        private static void ReportUpdate(Exception exception)
        {
            if (_reportedFailure) return;
            _reportedFailure = true;
            Logger.Warning($"Customer market update failed: {exception.GetBaseException()}");
        }

        // Don't add a new invitation, order, or rival encounter between a
        // co-op player's bed confirmation and the native overnight transition.
        private static bool WaitingForSleep()
        {
            var players = Player.All;
            int waiting = players.Count(player => player != null && (player.IsReadyToSleep || player.IsSleeping));
            bool pending = waiting > 0 || TimeManager.SleepInProgress;
            if (pending != _sleepPending)
            {
                Logger.Msg(pending ? $"Pausing new orders for sleep ({waiting} ready or asleep)." :
                    "Sleep ended or cancelled. Resuming orders.");
                _sleepPending = pending;
            }
            return pending;
        }

        private static void Invite(MarketState group)
        {
            SyncBuyers(group);
            var buyer = Buyers.Values.OrderByDescending(npc => npc.Relationship.Normalized).FirstOrDefault();
            if (buyer == null || !CanText(buyer)) return;
            buyer.SendTextMessage("You should start a customer group. Open Messages and hit New group. " +
                "Then we can see what's in stock each morning.");
            MarketSaveData.MarkInvited();
        }

        private static void Tick(MarketState group, int now, bool firstTick)
        {
            group.Advance(now);
            // Earlier builds could save today's post with every selected product omitted.
            bool restoreEmptyPost = firstTick && group.PostDay == now / 1440 && group.Listings.Count == 0;
            RefreshStock(group, restoreEmptyPost, allowEarlyPost: restoreEmptyPost);
            SynchronizeNativeOrders(group, now);

            if (Rivals is { } rivals)
                RivalMarket.Tick(now, group, rivals, Buyers.Values);

            if (ProductManager.IsAcceptingOrders)
            {
                if (group.NextOrder(now, IsAvailable, preference: ProductPreference,
                    composition: BatchProducts.Composition) is { } order)
                {
                    if (!(Rivals is { } rivalState &&
                        group.Listings.FirstOrDefault(item => item.ProductId == order.ProductId) is { } listing &&
                        RivalMarket.Competes(group, rivalState, Buyers[order.CustomerId], listing, order, now)))
                        SendOrder(group, order, now);
                }
                TryReferral(group, now);
            }

            MarketMessages.Refresh();
        }

        private static void SyncBuyers(MarketState group) => ApplyBuyers(group, UnlockedBuyers());

        private static void ApplyBuyers(MarketState group, IEnumerable<(NPC Buyer, string Id, string Name)> rows)
        {
            _buyerRevision++;
            Buyers.Clear();
            BuyerNames.Clear();
            foreach (var (npc, id, name) in rows)
            {
                Buyers[id] = npc;
                BuyerNames.Add(new KeyValuePair<string, string>(id, name));
            }
            group.SyncMembers(BuyerNames);
        }

        // Opening the phone must not require joining the group chat or changing its members.
        internal static IEnumerable<(NPC Buyer, string Id, string Name)> UnlockedBuyers()
        {
            LoadBuiltInBuyers();
            foreach (var npc in NPC.All)
                if (npc.Relationship.IsUnlocked && npc.Customer.IsCustomer &&
                    ReadBuyer(npc, npc.ID, BuyerName(npc)) is { } row) yield return row;
        }

        private static IEnumerable<(NPC Buyer, string Id, string Name)> CurrentBuyers(
            List<(NPC Buyer, string Id, string Name)> staged)
        {
            // Check unlocks and visitor presence at publication, not at the
            // start of the scan. Read the identity of a newly unlocked buyer.
            foreach (var (npc, id, name) in staged)
            {
                if (!npc.Relationship.IsUnlocked) continue;
                var current = string.IsNullOrEmpty(id) ? ReadBuyer(npc, npc.ID, BuyerName(npc)) : ReadBuyer(npc, id, name);
                if (current.HasValue) yield return current.Value;
            }
        }

        // S1API 3.2.5 searches the entire native base chain for a field before
        // finding the fullName property on every read. Cache only its metadata.
        private static readonly System.Reflection.FieldInfo? NativeNpc = typeof(NPC).GetField("S1NPC",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.PropertyInfo? FullName = NativeNpc?.FieldType.GetProperty("fullName");

        private static string BuyerName(NPC npc)
        {
            if (FullName != null && NativeNpc?.GetValue(npc) is { } native && native.GetType() == NativeNpc.FieldType)
            {
                try
                {
                    if (FullName.GetValue(native) is string name && !string.IsNullOrWhiteSpace(name)) return name;
                }
                catch (System.Reflection.TargetInvocationException) { }
            }
            // Retain S1API's handling of derived types and missing or blank names.
            return npc.FullName;
        }

        private static (NPC Buyer, string Id, string Name)? ReadBuyer(NPC npc, string id, string name)
        {
            if (string.IsNullOrEmpty(id)) return null;
            // Unlocks, customer components and travelling customers' presence
            // can change without a registry resize.
            if (!Identities.TryGetValue(id, out var identity) || identity.Name != name)
                Identities[id] = identity = (name, HippieVisitors.Includes(id, name));
            if (identity.Visitor)
            {
                var transform = npc.Transform;
                if (transform == null || !transform.gameObject.activeInHierarchy) return null;
            }
            return (npc, id, name);
        }

        private static void LoadBuiltInBuyers()
        {
            if (_registryProperty == null && _registryField == null)
            {
                var manager = GameBridge.GetGameType("ScheduleOne.NPCs.NPCManager");
                if (manager == null) return;
                _registryProperty = AccessTools.Property(manager, "NPCRegistry");
                _registryField = AccessTools.Field(manager, "NPCRegistry");
            }
            var registry = _registryProperty?.GetValue(null) ?? _registryField?.GetValue(null);
            if (registry == null || GameBridge.GetMember(registry, "Count") is not int count ||
                count == _npcRegistryCount) return;
            var indexer = registry.GetType().GetProperty("Item", new[] { typeof(int) });
            if (indexer == null) return;

            // NPC.All only contains wrappers S1API has already created. Resolve the
            // native IDs so base-game customers can join even on an existing save.
            // NPC.Get(string) scans All and reads each wrapper's live ID. Skip
            // that repeated search for IDs already present when the registry grew.
            var wrapped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var wrapper in NPC.All) wrapped.Add(wrapper.ID);
            var args = new object[1];
            for (int index = 0; index < count; index++)
            {
                args[0] = index;
                if (indexer.GetValue(registry, args) is { } npc &&
                    GameBridge.GetMember(npc, "ID") is string id && !wrapped.Contains(id))
                    NPC.Get(id);
            }
            _npcRegistryCount = count;
        }

        private static void RefreshStock(MarketState group, bool manual, bool allowEarlyPost = false)
        {
            int now = ClinicModule.Now;
            // Between edits only existing listings can change quantity.
            bool quantitiesOnly = !manual && group.PostDay == now / 1440;
            if (quantitiesOnly && group.Listings.Count == 0) return;
            if (!group.RefreshPost(now, ReadListings(quantitiesOnly), manual, allowEarlyPost)) return;
            if (Rivals is { } rivals)
                RivalMarket.RefreshPublicPrices(group, rivals, now);
            if (group.Listings.Count > 0)
                Logger.Msg($"Customer group stock post for day {group.PostDay} contains {group.Listings.Count} products.");
        }

        private static IEnumerable<MarketListing> ReadListings(bool quantitiesOnly)
        {
            // Only stock the player can use in a handover counts as immediately available.
            var stock = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var (slot, id) in GameBridge.CarriedItems())
            {
                if (GameBridge.GetMember(slot, "IsRemovalLocked") is true ||
                    GameBridge.GetMember(slot, "ItemInstance") is not { } item ||
                    CustomerSales.PackagedProduct(item) is not { } product) continue;
                var type = product.GetType();
                if (!TotalAmountMethods.TryGetValue(type, out var total))
                    TotalAmountMethods[type] = total = AccessTools.Method(type, "GetTotalAmount", Type.EmptyTypes);
                if (total?.Invoke(product, null) is not int units || units <= 0) continue;
                string listing = WeedCuts.Labels.Listing(id);
                stock.TryGetValue(listing, out int existing);
                stock[listing] = existing + units;
            }

            // RefreshPost zeros missing quantities. With no packaged stock we
            // can skip S1API's array copy and wrapper creation for every listing.
            if (quantitiesOnly && stock.Count == 0) yield break;
            foreach (var product in ProductManager.ListedProducts)
            {
                string id = product.ID;
                if (WeedCuts.Labels.Hidden(id)) continue;
                if (!stock.TryGetValue(id, out int count) && quantitiesOnly) continue;
                yield return new MarketListing
                {
                    ProductId = id,
                    Name = quantitiesOnly ? "" : product.Name,
                    Price = product.Price,
                    Stock = count
                };
            }
        }

        internal static bool IsAvailable(string id)
        {
            if (!Buyers.TryGetValue(id, out NPC buyer) || !buyer.Relationship.IsUnlocked ||
                !buyer.IsConscious || !CanText(buyer) ||
                BuyerScare.IsBlocked(id) ||
                GameBridge.GetMember(buyer.Customer, "Component") is not { } native)
                return false;
            return !HasNativeOffer(native) && !HasNativeAssignment(native) &&
                !IsLive(GameBridge.GetMember(native, "AssignedDealer"));
        }

        private static bool CanText(NPC npc) =>
            GameBridge.GetMember(npc, "S1NPC") is { } native && IsLive(GameBridge.GetMember(native, "MSGConversation"));

        private static bool HasNativeOffer(object native) => IsLive(GameBridge.GetMember(native, "OfferedContractInfo"));
        private static bool HasNativeAssignment(object native) => IsLive(GameBridge.GetMember(native, "CurrentContract"));
        private static bool IsLive(object? instance) => instance is UnityEngine.Object obj ? obj != null : instance != null;

        private static void SendOrder(MarketState group, MarketOrder order, int now)
        {
            NPC buyer = Buyers[order.CustomerId];
            if (order.Reservation)
            {
                AskForReservation(buyer, order);
                return;
            }

            if (!OfferNativeOrder(buyer, order, now))
                group.DropPending(order.Id);
        }

        internal static bool OfferNativeOrder(NPC buyer, MarketOrder order, int now)
        {
            if (ItemManager.GetDefinition(order.ProductId) is not ProductDefinition product ||
                GameBridge.GetMember(buyer.Customer, "Component") is not { } native) return false;

            string? location = NativeLocation(buyer, native);
            if (string.IsNullOrEmpty(location)) return false;
            var builder = new ContractInfoBuilder()
                .WithPayment(order.Price * order.Quantity)
                .AddProduct(product, order.Quantity, (Quality)0)
                .WithDeliveryLocationByGuid(location)
                .ExpiresAfter(Math.Max(10, 17 * 60 - now % 1440));

            if (order.Reservation) builder.WithDeliveryWindow(1800, 2359);
            bool offered = buyer.Customer.OfferContract(builder.Build()) && HasNativeOffer(native);
            if (offered && order.Reservation)
            {
                // The player confirmed this reservation by private text yesterday.
                var accept = AccessTools.Method(native.GetType(), "AcceptContractClicked", Type.EmptyTypes);
                accept?.Invoke(native, null);
            }
            if (offered)
                Logger.Msg($"Offered native group contract to {buyer.FullName} for {order.Quantity}× {product.ID}.");
            return offered;
        }

        private static string? NativeLocation(NPC buyer, object nativeCustomer)
        {
            if (Core.Bellhaven.BellhavenPlan.Find(buyer.ID) is { Dealer: false } local)
                return Bellhaven.Town.Ready ? local.LocationId : null;
            if (GameBridge.GetMember(nativeCustomer, "DefaultDeliveryLocation") is { } location &&
                GameBridge.GetMember(location, "GUID") is { } id)
                return id.ToString();

            return DeliveryLocation.GetAll()
                .Where(location => location.CustomerStandPoint is { } point && point != null &&
                    !Core.Bellhaven.BellhavenPlan.Contains(point.position.x, point.position.z))
                .OrderBy(location => (location.CustomerStandPoint!.position - buyer.Position).sqrMagnitude)
                .FirstOrDefault()?.GUID;
        }

        private static void SynchronizeNativeOrders(MarketState group, int now)
        {
            int day = now / 1440;
            int minuteOfDay = now % 1440;
            if (PromptedReservations.Count != 0)
                PromptedReservations.RemoveWhere(id => !group.Orders.Any(order =>
                    order.Id == id && order.Status == MarketOrderStatus.Pending));
            if (!group.Orders.Exists(order => order.Status == MarketOrderStatus.Pending ||
                order.Reservation && order.Status == MarketOrderStatus.Accepted)) return;
            // Keep the snapshot for callbacks that can modify Orders. Completed
            // orders stay in history for days but need no native customer lookup.
            foreach (var order in group.Orders.ToArray())
            {
                if (order.Reservation)
                {
                    if (order.Status == MarketOrderStatus.Pending)
                    {
                        if (!PromptedReservations.Contains(order.Id) && IsAvailable(order.CustomerId))
                            AskForReservation(Buyers[order.CustomerId], order);
                    }
                    else if (order.Status == MarketOrderStatus.Accepted && order.DueDay == day &&
                        minuteOfDay >= MarketState.ReservationStart && minuteOfDay < MarketState.ReservationEnd &&
                        order.NativeOfferMinute < 0 && IsAvailable(order.CustomerId) &&
                        OfferNativeOrder(Buyers[order.CustomerId], order, now))
                        order.NativeOfferMinute = now;
                    continue;
                }
                if (order.Status != MarketOrderStatus.Pending || RivalMarket.IsContested(order.Id) ||
                    !Buyers.TryGetValue(order.CustomerId, out NPC buyer) ||
                    GameBridge.GetMember(buyer.Customer, "Component") is not { } native) continue;
                if (HasNativeAssignment(native))
                    order.Status = MarketOrderStatus.Accepted;
                else if (now > order.CreatedMinute + 1 && !HasNativeOffer(native))
                    order.Status = MarketOrderStatus.Expired;
            }
        }

        private static void TryReferral(MarketState group, int now)
        {
            int day = now / 1440;
            if (_lastReferralDay == day || group.Reputation < 70 || now % 1440 < 3 * 60) return;
            _lastReferralDay = day;
            int interval = Mathf.CeilToInt(5f / group.ReferralMultiplier());
            if (day - group.LastReferralDay < interval) return;

            // A well-connected regular can still refer someone when the first buyer knows nobody new.
            foreach (var regular in Buyers.Values.Where(buyer =>
                group.Members.TryGetValue(buyer.ID, out var member) && !member.Lost &&
                member.CleanSales >= 2 && member.Trust >= 65).ToArray())
            foreach (string contactId in regular.Relationship.ConnectionIDs)
            {
                if (NPC.Get(contactId) is not { } contact || !contact.Customer.IsCustomer || contact.Relationship.IsUnlocked ||
                    HippieVisitors.Includes(contact.ID, contact.FullName))
                    continue;
                contact.Relationship.Unlock(NPCRelationship.UnlockType.DirectApproach, notify: true);
                if (!contact.Relationship.IsUnlocked) continue;
                group.LastReferralDay = day;
                SyncBuyers(group);
                contact.SendTextMessage($"{regular.FirstName} said you've been reliable. Put me in the group.");
                return;
            }
        }
    }
}
