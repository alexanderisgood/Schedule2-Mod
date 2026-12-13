using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Entities;
using S1API.Entities.Interfaces;
using S1API.Items;
using S1API.Logging;
using S1API.Products;
using Schedule2.Clinic;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Schedule2.Logistics;
using Schedule2.Market;
using Schedule2.Playtest;

namespace Schedule2.Products
{
    internal static class CustomerSales
    {
        private const string Screen = "ScheduleOne.UI.Handover.HandoverScreen";
        private static readonly Log Logger = new Log("Schedule2.Sales");
        private static readonly Random Random = new Random();

        internal static void Register()
        {
            var harmony = new HarmonyLib.Harmony("schedule2.sales");
            // Only submitted deals reach these methods. Slot previews, samples, and
            // cancellation do not trigger a roll. Each path owns its own inventory.
            Install(Screen + "ContractMode", "Submit", nameof(SubmitPlayer));
            Install(Screen + "OfferMode", "Submit", nameof(SubmitWalkUp));
            Install("ScheduleOne.NPCs.Behaviour.DealerAttendDealBehaviour", "BeginHandover", nameof(SubmitDealer));
            Install("ScheduleOne.Economy.Customer", "ProcessHandoverServerSide", nameof(Complete), true);
            try
            {
                var contract = GameBridge.GetGameType("ScheduleOne.Quests.Contract");
                if (contract != null && AccessTools.Method(contract, "DoesProductListMatchSpecified") is { } match)
                    harmony.Patch(match, postfix: new HarmonyMethod(typeof(CustomerSales), nameof(MatchAlternative)));
            }
            catch (Exception exception)
            {
                Logger.Warning($"Could not attach the batch match: {exception.GetBaseException().Message}");
            }

            void Install(string typeName, string name, string hook, bool completed = false)
            {
                try
                {
                    var type = GameBridge.GetGameType(typeName) ?? throw new TypeLoadException(typeName);
                    var methods = AccessTools.GetDeclaredMethods(type);
                    // FishNet generates an outbound RPC and a server implementation. Hook only
                    // the latter, once, so a host never records its own sale twice.
                    var method = completed ? methods.FirstOrDefault(m => m.Name.StartsWith("RpcLogic___" + name + "_",
                        StringComparison.Ordinal) && m.GetParameters().Length == 6) : null;
                    method ??= methods.Single(m => m.Name == name && m.GetParameters().Length == (completed ? 6 : 0));
                    var patch = new HarmonyMethod(typeof(CustomerSales), hook);
                    if (completed) harmony.Patch(method, postfix: patch);
                    else harmony.Patch(method, prefix: patch);
                    Logger.Msg($"Listening to {type.Name}.{method.Name}.");
                }
                catch (Exception exception)
                {
                    Logger.Warning($"Could not attach to {typeName}.{name}: {exception.GetBaseException().Message}");
                }
            }
        }

        private static bool SubmitWalkUp(object __instance)
        {
            WalkUpSales.Reset();
            if (!SubmitPlayer(__instance)) return false;
            try
            {
                if (ClinicModule.Ready && GameBridge.GetMember(__instance, "_customer") is { } customer &&
                    Buyer(customer) is { } buyer && GameBridge.GetMember(__instance, "_priceSelector") is { } selector &&
                    GameBridge.GetMember(selector, "SelectedAmount") is { } total &&
                    GameBridge.NativeSingleton(Screen) is { } screen && GameBridge.GetMember(screen, "IsOpen") is true &&
                    Invoke(screen, "GetHandoverItems") is { } items)
                    WalkUpSales.Submitted(buyer.ID, Convert.ToSingle(total), ReadItems(items));
            }
            catch (Exception error) { Logger.Warning($"Could not read a walk-up offer: {error.GetBaseException().Message}"); }
            return true;
        }

        private static bool SubmitPlayer(object __instance)
        {
            if (!ClinicModule.Ready || !GameBridge.IsHost || Player.Local is not { } seller) return true;
            try
            {
                var screen = GameBridge.NativeSingleton(Screen);
                if (screen == null || GameBridge.GetMember(screen, "IsOpen") is not true ||
                    Invoke(screen, "GetHandoverItems") is not { } items) return true;
                var contents = ReadItems(items);
                var contract = GameBridge.GetMember(__instance, "CurrentContract");
                var customer = GameBridge.GetMember(__instance, contract == null ? "_customer" : "CurrentCustomer");
                if (customer == null || Buyer(customer) is not { } buyer) return true;

                var history = CustomerMarket.Dependence(buyer.ID);
                double surprise = 0;
                if (contract != null)
                {
                    if (ReadOrder(contract) is not { } order ||
                        Invoke(contract, "DoesProductListMatchSpecified", items, false) is not true) return true;
                    if (Alternative(order, contents) is { } pair)
                    {
                        var promised = CustomerMarket.PromisedBatch(buyer.ID, pair.PromisedId) ?? pair.Promised;
                        surprise = promised.SurpriseChance(pair.Actual, history ?? new CustomerDependence());
                    }
                }

                if (surprise == 0 && contents.Cuts == 0 ||
                    Invoke(__instance, "GetError", new object?[] { null }) is not false ||
                    Invoke(__instance, "GetSuccessChance") is not float chance || !(chance > 0)) return true;
                bool substituted = surprise > 0;
                bool rejected = PlaytestActions.TakeCutRejection() ||
                    Random.NextDouble() < (substituted ? surprise : RefusalChance(contents, customer, contract, __instance));
                if (!rejected) return true;

                // Run the same cancel callback as Escape. It returns staged goods to their
                // owners and ends the dialogue without entering the normal rejection path.
                Invoke(__instance, "Cancel");
                Reject(buyer, seller, contract, substituted);
                return false;
            }
            catch (Exception exception)
            {
                Logger.Warning($"Could not inspect the handoff: {exception.GetBaseException().Message}");
                return true;
            }
        }

        private static bool SubmitDealer(object __instance)
        {
            if (!ClinicModule.Ready || !GameBridge.IsHost) return true;
            try
            {
                // The dealer coroutine removes products before asking the customer. Inspect
                // the filled order here, while the actual seller still owns every package.
                if (GameBridge.GetMember(__instance, "_contract") is not { } contract ||
                    GameBridge.GetMember(__instance, "_customer") is not { } customer ||
                    GameBridge.GetMember(__instance, "_dealer") is not { } dealer ||
                    GameBridge.GetMember(dealer, "ID") is not string sellerId ||
                    ReadOrder(contract, dealer) is not { Cuts: > 0 } contents ||
                    Buyer(customer) is not { } buyer ||
                    NPC.Get(sellerId) is not { } seller || !seller.Dealer.IsRecruited() ||
                    Random.NextDouble() >= RefusalChance(contents, customer, contract, null)) return true;
                // A dealer's filled order contains the exact product the buyer requested.
                Reject(buyer, seller, contract, false);
                return false;
            }
            catch (Exception exception)
            {
                Logger.Warning($"Could not inspect the dealer's handoff: {exception.GetBaseException().Message}");
                return true;
            }
        }

        private static void MatchAlternative(object __instance, object __0, ref bool __result)
        {
            if (__result || !ClinicModule.Ready) return;
            try
            {
                if (ReadOrder(__instance) is not { } order ||
                    GameBridge.GetMember(__instance, "ProductList") is not { } list ||
                    GameBridge.GetMember(list, "entries") is not { } entries) return;
                var actualContents = ReadItems(__0);
                if (!WeedCuts.Labels.Fills(order.Units, actualContents.Units) &&
                    (!GameBridge.IsHost || Alternative(order, actualContents) == null)) return;
                var qualities = Entries(entries).Select(entry => GameBridge.GetMember(entry, "Quality")).ToArray();
                if (qualities.Length == 0 || qualities.Any(quality => quality == null)) return;
                int minimum = qualities.Max(quality => Convert.ToInt32(quality));
                // A substitute may change the recipe, never the packaging requirement.
                __result = Entries(__0).All(item => PackagedProduct(item) is { } product &&
                    GameBridge.GetMember(product, "Quality") is { } actual &&
                    Convert.ToInt32(actual) >= minimum);
            }
            catch (Exception exception)
            {
                Logger.Warning($"Could not match a replacement batch: {exception.GetBaseException().Message}");
            }
        }

        private static (string PromisedId, BatchComposition Promised, BatchComposition Actual)? Alternative(
            SaleContents order, SaleContents actual)
        {
            // A deliberate swap is an exact-sized handover of one product with the same primary.
            if (order.Units.Count != 1 || actual.Units.Count != 1) return null;
            var requested = order.Units.First();
            var delivered = actual.Units.First();
            if (requested.Value != delivered.Value || requested.Key == delivered.Key ||
                BatchProducts.Composition(requested.Key) is not { } promised ||
                BatchProducts.Composition(delivered.Key) is not { } replacement ||
                promised.Primary != replacement.Primary || promised.Matches(replacement)) return null;
            // A plain strain cut uses the normal cut risk. A different strain
            // cannot satisfy this order just because both are cannabis.
            if (promised.Primary == "weed" &&
                (StrainLabels.IsPlainCut(replacement) || StrainLabels.IsPlainCut(promised))) return null;
            return (requested.Key, promised, replacement);
        }

        private static SaleContents? ReadOrder(object contract, object? dealer = null) =>
            GameBridge.GetMember(contract, "ProductList") is { } order ? ReadProductList(order, dealer) : null;

        private static SaleContents? ReadProductList(object list, object? dealer = null)
        {
            if (GameBridge.GetMember(list, "entries") is not { } entries) return null;
            var contents = new SaleContents();
            foreach (var entry in Entries(entries))
            {
                if (GameBridge.GetMember(entry, "ProductID") is not string id || string.IsNullOrWhiteSpace(id) ||
                    GameBridge.GetMember(entry, "Quantity") is not int units || units < 1) return null;
                Add(contents, id, units);
                if (dealer == null) continue;
                if (GameBridge.GetMember(entry, "Quality") is not { } quality) return null;
                var maximum = Enum.ToObject(quality.GetType(), 4);
                if (Invoke(dealer, "GetOrderableProductQuantity", id, quality, maximum) is not int available ||
                    available < contents.Units[id]) return null;
            }
            return contents.Units.Count > 0 ? contents : null;
        }

        private static double RefusalChance(SaleContents contents, object customer, object? contract, object? offer)
        {
            // These totals include all packages. A listed price may have changed since
            // the contract was agreed, or the player may have moved the offer slider.
            var total = contract != null ? GameBridge.GetMember(contract, "Payment") :
                offer != null && GameBridge.GetMember(offer, "_priceSelector") is { } selector
                    ? GameBridge.GetMember(selector, "SelectedAmount") : null;
            var data = GameBridge.GetMember(customer, "CustomerData");
            var standards = data != null ? GameBridge.GetMember(data, "Standards") : null;
            double risk = contents.RefusalChance(Convert.ToDouble(total),
                standards == null ? 2 : Convert.ToInt32(standards));
            return WeedCuts.Labels.RefusalRisk(contents.Units, risk);
        }

        private static void Reject(NPC buyer, IEntity seller, object? contract, bool substituted)
        {
            // After cancellation no exception in an optional integration may resume the sale.
            bool cancelled = contract != null && Attempt("end the contract", () => Invoke(contract, "Cancel", true));
            if (!substituted)
            {
                if (cancelled) Attempt("release the order", () => CustomerMarket.RecordRefusal(buyer.ID));
                Attempt("show the refusal", () => buyer.Dialogue.ShowWorldText("Too cut for that price. I'll pass.", 3f));
                return;
            }
            Attempt("record the unexpected batch", () =>
                CustomerMarket.Dependence(buyer.ID, true)?.RecordCaught());
            Attempt("update the relationship", () => buyer.Relationship.Add(-.5f));
            Attempt("show the refusal", () => buyer.Dialogue.ShowWorldText("You thought I wouldn't notice?", 3f));
            Attempt("start the confrontation", () => buyer.CombatBehaviour.SetAndAttackTarget(seller));
            Attempt("record the complaint", () => CustomerMarket.RecordCaught(buyer.ID, cancelled));
            Logger.Msg($"{buyer.FullName} noticed an unexpected batch and refused the sale.");
        }

        private static void Complete(object __instance, object __0, float __2, object? __3)
        {
            if (!ClinicModule.Ready || !GameBridge.IsHost || !(__2 > 0)) return;
            try
            {
                if (Buyer(__instance) is not { } buyer) return;
                var contents = ReadItems(__0);
                if (contents.Units.Count == 0) return;
                Attempt("settle a walk-up bonus", () => WalkUpSales.Confirm(buyer.ID, __2, contents));
                // This postfix runs on the server's completed handoff only.
                // Keep it outside the product loop and independent of group membership.
                Attempt("lower regional cartel influence", () =>
                {
                    var region = buyer.Region;
                    if (!Enum.IsDefined(typeof(S1API.Map.Region), region) ||
                        S1API.Cartel.Cartel.Instance?.Influence is not { } influence) return;
                    float delta = contents.InfluenceChange(influence.GetInfluence(region), __2);
                    if (delta < 0) influence.ChangeInfluence(region, delta);
                });
                var order = __3 == null ? null : ReadProductList(__3);
                var replacement = order == null ? null : Alternative(order, contents);
                var history = CustomerMarket.Dependence(buyer.ID, true);
                bool newVisit = true;
                foreach (var line in contents.Units)
                {
                    string promisedId = replacement?.PromisedId ?? WeedCuts.Labels.Listing(line.Key);
                    if (history != null && BatchProducts.Composition(line.Key) is { } actual)
                    {
                        var expected = CustomerMarket.PromisedBatch(buyer.ID, promisedId) ?? replacement?.Promised ??
                            (promisedId != line.Key ? BatchProducts.Composition(promisedId) : null) ?? actual;
                        history.RecordPurchase(expected, actual, ClinicModule.Now / 1440, "player", BatchProducts.HabitStrength, newVisit);
                        newVisit = false;
                    }
                }
                foreach (var group in contents.Units.GroupBy(p => replacement?.PromisedId ?? WeedCuts.Labels.Listing(p.Key)))
                    CustomerMarket.RecordDelivery(buyer.ID, group.Key, group.Sum(p => p.Value));
                bool clean = contents.Cuts == 0 && replacement == null;
                bool reaction = !clean && contents.CausesReaction(Random.NextDouble);
                // Persist the result of the roll. Reloading must neither reroll it nor
                // postpone an existing complaint if this customer buys again in the meantime.
                if (reaction)
                    ClinicSaveData.State.PendingBuyerReactions.TryAdd(buyer.ID, ClinicModule.Now + 30);
                CustomerMarket.RecordFeedback(buyer.ID, contents.Units, clean, reaction, replacement?.PromisedId);
            }
            catch (Exception exception)
            {
                Logger.Warning($"Could not record a completed handoff: {exception.GetBaseException().Message}");
            }
        }

        internal static void FlushReactions()
        {
            if (!ClinicModule.Ready || !GameBridge.IsHost) return;
            var pending = ClinicSaveData.State.PendingBuyerReactions;
            if (pending.Count == 0) return;
            int now = ClinicModule.Now;
            foreach (var pair in pending.ToArray())
            {
                if (now < pair.Value || NPC.Get(pair.Key) is not { } buyer ||
                    GameBridge.GetMember(buyer, "S1NPC") is not { } native ||
                    GameBridge.GetMember(native, "MSGConversation") == null) continue;

                ReportReaction(buyer);
            }
        }

        internal static void ReportReaction(NPC buyer)
        {
            buyer.SendTextMessage(Random.Next(3) switch
            {
                0 => "What the hell was in that? I'm drenched in sweat. Don't sell me anything else today.",
                1 => "My vision went dark after that last batch. I'm pissed. We're done for today.",
                _ => "That stuff made me dizzy as hell. Keep it. I'm not buying again today."
            });
            ClinicSaveData.State.PendingBuyerReactions.Remove(buyer.ID);
            BuyerScare.BlockForToday(buyer.ID);
            CustomerMarket.RecordReaction(buyer.ID);
        }

        private static NPC? Buyer(object customer) =>
            GameBridge.GetMember(customer, "NPC") is { } npc && GameBridge.GetMember(npc, "ID") is string id
                ? NPC.Get(id) : null;

        // IL2CPP can expose a product as its base ItemInstance, which hides both
        // AppliedPackaging and GetTotalAmount. Read these from the native product.
        private static object? ProductItem(object item) =>
            GameBridge.GetGameType("ScheduleOne.Product.ProductItemInstance") is { } type
                ? DispatchNative.Cast(item, type) : null;

        internal static object? PackagedProduct(object item) =>
            ProductItem(item) is { } product &&
            GameBridge.GetMember(product, "AppliedPackaging") is UnityEngine.Object packaging && packaging != null
                ? product : null;

        private static SaleContents ReadItems(object items)
        {
            var result = new SaleContents();
            foreach (var item in Entries(items))
            {
                if (ProductItem(item) is not { } product || GameBridge.GetMember(product, "ID") is not string id)
                    continue;
                if (DispatchNative.Method(product, "GetTotalAmount", 0)?.Invoke(product, null) is int units)
                    Add(result, id, units);
                else if (GameBridge.GetMember(product, "Quantity") is int count && count > 0)
                    Add(result, id, checked(count * Math.Max(1, GameBridge.GetMember(product, "Amount") as int? ?? 1)));
            }
            return result;
        }

        private static void Add(SaleContents contents, string id, int units)
        {
            // A player can rename a vanilla mix. Only trust generated titles for our kind.
            var definition = ItemManager.GetDefinition(id) as ProductDefinition;
            string? name = definition is CustomProductDefinition product &&
                product.ProductKind.Id == OpioidCatalog.ProductKindId ? product.Name : null;
            var composition = BatchProducts.Composition(id);
            float price = composition != null && OpioidCatalog.TryGetBatch(composition.Primary, out var opioid, out _)
                ? opioid.BasePrice : definition?.MarketValue ?? 0;
            contents.Add(id, units, name, price, composition?.Cuts ?? 0);
        }

        private static IEnumerable<object> Entries(object list) => DispatchNative.Items(list);

        private static object? Invoke(object target, string name, params object?[] args)
        {
            MethodInfo method = AccessTools.Method(target.GetType(), name)
                ?? throw new MissingMethodException(target.GetType().FullName, name);
            return method.Invoke(target, args);
        }

        private static bool Attempt(string operation, Action action)
        {
            try { action(); return true; }
            catch (Exception exception)
            {
                Logger.Warning($"Could not {operation}: {exception.GetBaseException().Message}");
                return false;
            }
        }
    }
}
