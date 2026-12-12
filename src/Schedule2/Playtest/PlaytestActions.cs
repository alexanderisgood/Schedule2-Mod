using System;
using System.Linq;
using S1API.Entities;
using S1API.Items;
using S1API.Products;
using Schedule2.Clinic;
using Schedule2.Config;
using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Schedule2.Market;
using Schedule2.Products;
using Schedule2.Properties;

namespace Schedule2.Playtest
{
    internal static class PlaytestActions
    {
        private const string SoloOnly = "Enable playtest tools and load a solo host save.";
        private static bool _rejectNextCut;

        internal static bool Available => ModConfig.PlaytestToolsEnabled && CustomerMarket.Ready &&
            Player.All.Count == 1;

        internal static void Reset() => _rejectNextCut = false;

        internal static string Describe()
        {
            if (!Available) return SoloOnly;
            string status = CustomerMarket.Group switch
            {
                null => "Customer group data is loading.",
                { Joined: true } group => $"{MarketMessages.ReputationText(group)} · {MarketMessages.MemberText(group)}",
                _ when ClinicModule.Rank < MarketState.RequiredRank => "Groups unlock at Hoodlum III.",
                _ when CustomerMarket.CanJoin => "Create a group in Messages → New group.",
                _ => "Customer group scheduling unavailable."
            };
            return _rejectNextCut ? $"{status} · Cut rejection armed" : status;
        }

        internal static string GiveCleanCodeine() => GiveCodeine(0);
        internal static string GiveCutCodeine() => GiveCodeine(1);

        private static string GiveCodeine(int cuts)
        {
            if (!Available) return SoloOnly;
            if (OpioidRegistry.RegisterBatch(OpioidCatalog.Codeine, cuts) is not { } product)
                return "Codeine is unavailable in this save.";
            var bag = product.ValidPackaging.FirstOrDefault(packaging => packaging.Quantity == 1);
            if (bag == null) return "Single-unit packaging is unavailable.";
            if (!GameBridge.TryGive(product, 4, bag)) return "Make space for four items and try again.";
            product.Discover(listForSale: true);
            if (!ProductManager.ListedProducts.Any(item => item.ID == product.ID)) product.SetListed(true);
            return ProductManager.ListedProducts.Any(item => item.ID == product.ID)
                ? $"Added 4 × {product.Name} in bags and listed it for sale."
                : $"Added 4 × {product.Name}. Check its listing in Products.";
        }

        // Use the normal inventory and consumption path. Retrying after making space
        // only supplies missing samples, and never touches anything already carried.
        internal static string GiveSamples(bool lab)
        {
            if (!Available || !GameBridge.IsHost) return SoloOnly;
            var carried = GameBridge.CarriedItems().Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int added = 0;
            foreach (var item in ProductEffect.All)
            {
                bool isLabProduct = !OpioidCatalog.TryGetByProductId(item.Id, out _);
                if (isLabProduct != lab || carried.Contains(item.Id)) continue;
                if (ItemManager.GetDefinition(item.Id) is not CustomProductDefinition product ||
                    product.ValidPackaging.FirstOrDefault(pack => pack.Quantity == 1) is not { } bag)
                    return $"Added {added}. {item.Name} is unavailable.";
                if (!GameBridge.TryGive(product, 1, bag))
                    return $"Added {added}. Make space and try again for the rest.";
                added++;
            }
            return added switch
            {
                0 => "You already have every sample in this set.",
                1 => "Added the missing sample. Equip it to try its effect.",
                _ => $"Added {added} samples. Equip one and use it to try its effect."
            };
        }

        internal static string GivePharmaCut()
        {
            if (!Available) return SoloOnly;
            if (OpioidRegistry.GetPrecursorDefinition(OpioidCatalog.CuttingAgentId) is not { } cut)
                return "Pharmaceutical Cut is unavailable in this save.";
            return GameBridge.TryGive(cut, 4) ? $"Added 4 × {cut.Name}." : "Make space for four items and try again.";
        }

        internal static string ForceNextCutRejection()
        {
            if (!Available) return SoloOnly;
            _rejectNextCut = true;
            return "Next cut handoff will be refused. Substituting for clean starts a confrontation.";
        }

        internal static bool TakeCutRejection()
        {
            if (!_rejectNextCut) return false;
            Reset();
            return Available;
        }

        internal static string ChangeReputation(int delta) => WithGroup(group =>
        {
            group.Reputation = Math.Clamp(group.Reputation + delta, 0, 100);
            MarketMessages.Refresh();
            return MarketMessages.ReputationText(group);
        });

        internal static string PostStock() => WithGroup(group => CustomerMarket.PlaytestPost(group, false));
        internal static string SendOrder() => WithGroup(group => CustomerMarket.PlaytestPost(group, true));
        internal static string ReportSideEffect() => WithGroup(CustomerMarket.PlaytestReaction);
        internal static string VisitBunker() => !Available ? SoloOnly :
            BunkerProperty.VisitEntrance() ? "Moved to the Sublevel Bunker entrance." : "The bunker hasn't registered.";
        internal static string FindRival() => WithGroup(group =>
        {
            string post = CustomerMarket.PlaytestPost(group, false);
            if (group.PostDay != ClinicModule.Now / 1440 ||
                !group.Listings.Any(item => group.AvailableStock(item.ProductId) > 0)) return post;
            return RivalMarket.PlaytestMeetup(group);
        });

        private static string WithGroup(Func<MarketState, string> action)
        {
            if (!Available) return SoloOnly;
            return CustomerMarket.Group is { Joined: true } group ? action(group) : Describe();
        }
    }
}
