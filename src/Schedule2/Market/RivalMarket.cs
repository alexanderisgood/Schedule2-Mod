using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Entities;
using S1API.Items;
using S1API.Law;
using S1API.Logging;
using S1API.Map;
using S1API.Products;
using Schedule2.Clinic;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using UnityEngine;
using UnityEngine.AI;

namespace Schedule2.Market
{
    internal static partial class RivalMarket
    {
        private static readonly Log Logger = new Log("Schedule2.Rivals");
        private static MapPOI? _westMarker;
        private static MapPOI? _cartelMarker;
        private static bool _impactError;
        private static float _nicoDefendedAt = float.NegativeInfinity;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            var type = GameBridge.GetGameType("ScheduleOne.NPCs.NPC");
            if (type == null) return;
            var rpcMethods = AccessTools.GetDeclaredMethods(type)
                .Where(m => m.Name is "SendImpact" or "ReceiveImpact" ||
                    m.Name.StartsWith("RpcLogic___SendImpact_", StringComparison.Ordinal) ||
                    m.Name.StartsWith("RpcLogic___ReceiveImpact_", StringComparison.Ordinal));
            var attached = new List<string>();
            foreach (var method in rpcMethods.Where(TakesImpact))
                Attach(method, nameof(AfterImpact));
            foreach (string name in new[] { "NPCResponses", "NPCResponses_Civilian" })
            {
                if (GameBridge.GetGameType("ScheduleOne.NPCs.Responses." + name) is not { } responses) continue;
                foreach (var method in AccessTools.GetDeclaredMethods(responses)
                    .Where(m => m.Name == "ImpactReceived" && !m.IsAbstract && TakesImpact(m)))
                    Attach(method, nameof(AfterResponseImpact));
            }
            if (attached.Count == 0) Logger.Warning("Rival impact handlers are unavailable on this build.");
            else Logger.Msg($"Rival responses attached to {string.Join(", ", attached)}.");

            static bool TakesImpact(MethodInfo method) => method.GetParameters() is { Length: 1 } parameters &&
                parameters[0].ParameterType.Name == "Impact";

            void Attach(MethodInfo method, string callback)
            {
                string name = $"{method.DeclaringType?.Name}.{method.Name}";
                try
                {
                    harmony.Patch(method, postfix: new HarmonyMethod(typeof(RivalMarket), callback));
                    attached.Add(name);
                }
                catch (Exception ex)
                {
                    Logger.Warning($"Could not attach rival responses to {name}: {ex.GetBaseException().Message}");
                }
            }
        }

        internal static void Reset()
        {
            _westMarker?.Remove();
            _cartelMarker?.Remove();
            _westMarker = _cartelMarker = null;
            _impactError = false;
            _nicoDefendedAt = float.NegativeInfinity;
            Routes.Clear();
            ResetMeetups();
        }

        internal static void HideInactive()
        {
            SetVisible(Spawned<EllisWard>(), false);
            SetVisible(Spawned<NicoCruz>(), false);
        }

        private static NPC? Spawned<T>() where T : NPC
        {
            // S1API registers wrappers before it validates the active Avatar in Awake.
            // Hiding or moving them at that point can make the network spawn fail.
            var npc = NPC.Get<T>();
            if (npc == null || NPC.CustomNpcsReady) return npc;
            // Another mod's pending NPC must not hold up a rival that has already spawned.
            return GameBridge.GetMember(npc, "S1NPC") is { } native &&
                GameBridge.GetMember(native, "NetworkObject") is { } network &&
                GameBridge.GetMember(network, "IsSpawned") is true ? npc : null;
        }

        internal static void RecordSale(RivalMarketState rivals, NPC buyer)
        {
            if (rivals.RecordSale(buyer.Region.ToString()))
                buyer.SendTextMessage($"Heard {NicoCruz.DisplayName} is setting up in {rivals.Cartel.District}. Check the map for his name.");
        }

        internal static void Tick(int now, MarketState market, RivalMarketState rivals, IEnumerable<NPC> buyers)
        {
            if (!market.Joined || !GameBridge.IsHost) return;
            var west = Spawned<EllisWard>();
            var cartel = Spawned<NicoCruz>();
            UpdateRoute(now, rivals.Westville, west, Region.Westville, ref _westMarker);
            if (string.IsNullOrEmpty(rivals.Cartel.District) || !Enum.TryParse(rivals.Cartel.District, out Region district))
                SetVisible(cartel, false);
            else UpdateRoute(now, rivals.Cartel, cartel, district, ref _cartelMarker);

            UpdateMeetup(now, market, rivals.Westville, west);
            UpdateMeetup(now, market, rivals.Cartel, cartel);
            if (rivals.RetaliationMinute >= 0 && now >= rivals.RetaliationMinute)
                Retaliate(rivals);
            if (market.PostDay != now / 1440 || now % 1440 < MarketState.PostMinute) return;
            Report(market, rivals.Westville, buyers, now / 1440, west);
            if (rivals.Cartel.District.Length > 0)
                Report(market, rivals.Cartel, buyers, now / 1440, cartel);
        }

        internal static void SetVisible(NPC? npc, bool visible, bool resend = false)
        {
            if (npc == null || (!resend && npc.IsVisible == visible) || GameBridge.GetMember(npc, "S1NPC") is not { } native) return;
            AccessTools.Method(native.GetType(), "SetVisible", new[] { typeof(bool), typeof(bool) })
                ?.Invoke(native, new object[] { visible, true });
        }

        private static NPC? SharedBuyer(MarketState market, RivalDealer dealer, IEnumerable<NPC> buyers)
        {
            if (!Enum.TryParse(dealer.District, out Region district) || district.ToString() != dealer.District)
                return null;
            foreach (var buyer in buyers)
            {
                if (buyer.Region == district && market.Members.TryGetValue(buyer.ID, out var member) &&
                    member.Unlocked && !member.Lost) return buyer;
            }
            return null;
        }

        internal static void RefreshPublicPrices(MarketState market, RivalMarketState rivals, int now)
        {
            if (!market.Joined || !market.ShowPrices || market.PostDay != now / 1440 ||
                !market.Listings.Exists(listing => listing.Stock > 0)) return;
            foreach (var dealer in new[] { rivals.Westville, rivals.Cartel })
            {
                if (dealer.District.Length == 0 || SharedBuyer(market, dealer, NPC.All) is not { } shared) continue;
                foreach (var item in market.Listings)
                    if (market.AvailableStock(item.ProductId) > 0)
                        dealer.HearPrice(item.ProductId, item.Price, shared.ID, now / 1440);
            }
        }

        private static RivalProduct Comparable(MarketListing listing)
        {
            if (ItemManager.GetDefinition(listing.ProductId) is not ProductDefinition product)
                return new RivalProduct(listing, 0);
            float value = product.MarketValue > 0 ? product.MarketValue : product.BasePrice;
            string? title = product is CustomProductDefinition custom &&
                custom.ProductKind.Id == OpioidCatalog.ProductKindId ? product.Name : null;
            return new RivalProduct(listing, value, title);
        }

        private static void Report(MarketState market, RivalDealer dealer, IEnumerable<NPC> buyers, int day, NPC? seller)
        {
            if (dealer.Contest != null || day - dealer.LastReportDay < 3 || seller == null ||
                !market.Listings.Exists(listing => listing.Stock > 0) || !seller.IsVisible || !seller.IsConscious ||
                DealerPin(seller) is not { IsRemoved: false } || SharedBuyer(market, dealer, buyers) is not { } shared) return;
            var item = market.Listings.Where(x => market.AvailableStock(x.ProductId) > 0)
                .OrderBy(x => dealer.Reports.TryGetValue(x.ProductId, out var seen) ? seen.Day : -1).FirstOrDefault();
            if (item == null) return;
            var rival = Comparable(item);
            if (rival.Value <= 0) return;
            float price = dealer.Quote(item.ProductId, rival.Value, day);
            dealer.Observe(item.ProductId, price, shared.ID, day);
            shared.SendTextMessage($"I saw {seller.FullName} in {dealer.District} asking ${price:0} for {rival.Name}. " +
                $"Look for {seller.FullName} · Rival on the map. Talk to him to get his number.");
        }

        private static void AfterResponseImpact(object __instance, object __0)
        {
            if (!CustomerMarket.Ready || __instance is not UnityEngine.Object responses || responses == null) return;
            try
            {
                if (OwnsResponses(NPC.Get<EllisWard>(), responses)) ReactToImpact(EllisWard.Id, __0);
                else if (OwnsResponses(NPC.Get<NicoCruz>(), responses)) ReactToImpact(NicoCruz.Id, __0);
            }
            catch (Exception ex) { ReportImpactError(ex); }
        }

        private static bool OwnsResponses(NPC? rival, UnityEngine.Object responses) => rival != null &&
            GameBridge.GetMember(rival, "S1NPC") is { } native &&
            GameBridge.GetMember(native, "Responses") is UnityEngine.Object own && own == responses;

        private static void AfterImpact(object __instance, object __0)
        {
            try
            {
                if (GameBridge.GetMember(__instance, "ID") is string id && id is EllisWard.Id or NicoCruz.Id)
                    ReactToImpact(id, __0);
            }
            catch (Exception ex) { ReportImpactError(ex); }
        }

        private static void ReactToImpact(string npcId, object impact)
        {
            if (!CustomerMarket.Ready || CustomerMarket.Group is not { Joined: true } market ||
                CustomerMarket.Rivals is not { } rivals || impact == null) return;
            if (!(GameBridge.GetMember(impact, "ImpactDamage") is float damage && damage > 0) &&
                !(GameBridge.GetMember(impact, "ImpactForce") is float force && force > 0 &&
                  GameBridge.GetMember(impact, "ImpactType")?.ToString() == "Punch")) return;
            if (ImpactPlayer(impact) is not { } attacker || NPC.Get(npcId) is not { } rival) return;

            bool police = npcId == EllisWard.Id;
            int now = ClinicModule.Now;
            var dealer = police ? rivals.Westville : rivals.Cartel;
            // The response and network callbacks can observe the same hit.
            bool reportAssault = rivals.Attacked(dealer, now, PlayerKey(attacker));
            if (!police && dealer.District.Length > 0 && rival.IsConscious &&
                Time.realtimeSinceStartup - _nicoDefendedAt >= 2f)
            {
                _nicoDefendedAt = Time.realtimeSinceStartup;
                Defend(rival, attacker, reportAssault ? "You just made this personal." : null);
            }
            if (!reportAssault) return;
            if (dealer.Contest is { } contest)
            {
                var order = market.Orders.FirstOrDefault(candidate => candidate.Id == contest.OrderId);
                Finish(dealer, contest, rival);
                if (order != null) SendNormal(market, order, NPC.Get(order.CustomerId), now);
            }
            if (police)
            {
                Logger.Msg("Ellis reported an assault.");
                TryResponse("marking the player's location", () => attacker.CrimeData.RecordLastKnownPosition());
                TryResponse("setting the pursuit level", () =>
                {
                    if (LawManager.GetWantedLevel(attacker) < PursuitLevel.NonLethal)
                        LawManager.SetWantedLevel(attacker, PursuitLevel.NonLethal);
                    Logger.Msg($"Ellis assault pursuit level: {LawManager.GetWantedLevel(attacker)}.");
                });
                TryResponse("dispatching police", () => LawManager.CallPolice(attacker));
                if (rival.IsConscious) Defend(rival, attacker, "Police! Hands where I can see them.");
                market.Announce($"{EllisWard.DisplayName} is undercover. Police are responding.", now);
                TryResponse("sending Ellis's warning", () =>
                    rival.SendTextMessage("That was assaulting an officer. Police are on their way."));
            }
            else
            {
                Logger.Msg("Nico reported an assault. A cartel retaliation is scheduled.");
                market.Announce("Nico works for the cartel. His crew will be looking for you.", now);
                TryResponse("sending Nico's warning", () =>
                    rival.SendTextMessage("You hit me. My crew will come find you."));
            }
        }

        private static void Defend(NPC rival, Player attacker, string? warning)
        {
            TryResponse($"starting {rival.FirstName}'s defense", () => rival.CombatBehaviour.SetAndAttackTarget(attacker));
            if (warning != null)
                TryResponse($"showing {rival.FirstName}'s warning", () => rival.Dialogue.ShowWorldText(warning, 4f));
        }

        private static Player? ImpactPlayer(object impact)
        {
            var playerType = GameBridge.GetGameType("ScheduleOne.PlayerScripts.Player");
            if (playerType != null && AccessTools.Method(impact.GetType(), "IsPlayerImpact",
                    new[] { playerType.MakeByRefType() }) is { } identify)
            {
                var args = new object?[] { null };
                try
                {
                    if (identify.Invoke(impact, args) is true && args[0] is UnityEngine.Object nativePlayer && nativePlayer != null &&
                        Player.All.FirstOrDefault(player => GameBridge.GetMember(player, "S1Player") is UnityEngine.Object native &&
                            native == nativePlayer) is { } attacker) return attacker;
                }
                catch (TargetInvocationException ex) { ReportImpactError(ex); }
            }
            if (GameBridge.GetMember(impact, "ImpactSource") is not UnityEngine.Object source || source == null) return null;
            object? sourceId = GameBridge.GetMember(source, "ObjectId");
            return Player.All.FirstOrDefault(player =>
                GameBridge.GetMember(player, "S1Player") is { } native &&
                GameBridge.GetMember(native, "NetworkObject") is UnityEngine.Object network && network != null &&
                (network == source || (sourceId != null && Convert.ToInt64(sourceId) >= 0 &&
                    Equals(sourceId, GameBridge.GetMember(network, "ObjectId")))));
        }

        private static void TryResponse(string action, Action respond)
        {
            try { respond(); }
            catch (Exception ex) { Logger.Warning($"Rival response failed while {action}: {ex.GetBaseException().Message}"); }
        }

        private static void ReportImpactError(Exception ex)
        {
            if (!_impactError) Logger.Warning($"Rival response failed: {ex.GetBaseException().Message}");
            _impactError = true;
        }

        private static string PlayerKey(Player player)
        {
            if (GameBridge.GetMember(player, "S1Player") is { } native &&
                GameBridge.GetMember(native, "SteamID")?.ToString() is { Length: > 0 } steamId && steamId != "0")
                return steamId;
            return player.Name;
        }

        private static void Retaliate(RivalMarketState rivals)
        {
            var player = Player.All.FirstOrDefault(candidate => PlayerKey(candidate) == rivals.RetaliationTarget);
            if (player == null || player.IsDead || player.IsArrested || player.IsSleeping ||
                player.IsInVehicle || player.CurrentProperty != null) return;
            Vector3 approach = player.Position - player.Transform.forward * 12f;
            if (!NavMesh.SamplePosition(approach, out var hit, 4f, NavMesh.AllAreas)) return;
            var crew = S1API.Cartel.Cartel.Instance?.GoonPool?.SpawnGoons(hit.position, 2);
            if (crew == null || crew.Count == 0) return;
            // Clear before issuing AI commands. A partial failure must not spawn a second crew.
            rivals.RetaliationMinute = -1;
            rivals.RetaliationTarget = "";
            foreach (var goon in crew) goon.Attack(player);
        }
    }
}
