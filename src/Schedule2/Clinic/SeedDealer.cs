using System.Collections;
using MelonLoader;
using S1API.Entities;
using S1API.Entities.Appearances.BodyLayerFields;
using S1API.Entities.Appearances.CustomizationFields;
using S1API.Map;
using S1API.Money;
using Schedule2.Core.Clinic;
using Schedule2.Minigame;
using Schedule2.Products;
using UnityEngine;

namespace Schedule2.Clinic
{
    public sealed class SeedDealer : NPC
    {
        internal const string DisplayName = "Mara Finch";
        internal const string Id = "schedule2_mara_finch";
        private const string DialogueId = "schedule2_seed_dealer";

        public override bool IsPhysical => true;
        public override bool IsSupplier => true;

        protected override void ConfigurePrefab(NPCPrefabBuilder builder)
        {
            builder.WithIdentity(Id, "Mara", "Finch")
                .WithRegion(Region.Westville)
                .WithSpawnPosition(new Vector3(-159.4f, -3.8f, 78.5f), Quaternion.Euler(0, 90, 0))
                .WithAppearanceDefaults(avatar =>
                {
                    avatar.HairPath = HairStyle.SidePartBob;
                    avatar.HairColor = new Color(.23f, .12f, .08f);
                    avatar.SkinColor = new Color32(154, 107, 84, 255);
                    avatar.LeftEyeLidColor = avatar.RightEyeLidColor = avatar.SkinColor;
                    avatar.WithBodyLayer(Shirts.Buttonup, new Color(.30f, .43f, .31f))
                        .WithBodyLayer(Pants.Jeans, new Color(.24f, .28f, .31f));
                })
                .WithRelationshipDefaults(relationship => relationship.WithConnectionsById(DrVanceNPC.Id))
                .WithSupplierDefaults(supplier => supplier
                    .WithPersistentId(Id)
                    .WithUnlockHint("Find Mara's seed stand outside Vance Walk-In in Westville."));
        }

        protected override void OnCreated()
        {
            base.OnCreated();
            ClinicContacts.EnsureDialogueDatabase(this);
            Dialogue.BuildAndRegisterContainer(DialogueId, container => container
                .AddNode("ENTRY", "If you're waiting for Vance, his door's over there. If you're growing something, pull up.", choices => choices
                    .Add("STOCK", "Show me the seed packets.", "NEXT")
                    .Add("VARIETIES", "Which packet should I get?", "VARIETIES")
                    .Add("STAND", "How'd you end up out here?", "STAND"))
                .AddNode("VARIETIES", "Earlybird if you're impatient. Longbloom if you're short on pots. Field Mix if you're short on cash.", choices => choices
                    .Add("STOCK", "I'll take a look.", "NEXT"))
                .AddNode("STAND", "Vance said people needed a place to wait. Didn't say I had to give up the good corner for free.", choices => choices
                    .Add("STOCK", "Got anything growing?", "NEXT"))
                .AddNode("NEXT", "The time and yield are on the packets."));
            Dialogue.OnChoiceSelected("STOCK", () =>
            {
                Dialogue.End();
                MelonCoroutines.Start(OpenNextFrame());
            }).UseContainerOnInteract(DialogueId);
        }

        private static IEnumerator OpenNextFrame()
        {
            yield return null;
            ScamMinigameUI.OpenSeedDealer();
        }

        internal static string? CheckAccess()
        {
            if (Player.Local is not { } player || (!GameBridge.IsHost && !ClinicModule.Synced))
                return "Mara's stand is loading.";
            return CheckAccess(player.Position);
        }

        internal static bool AtStand(Vector3 position) =>
            ClinicModule.Ready && ClinicLocation.IsPlaced && ClinicLocation.SeedStandPosition is { } stand &&
            (position - stand).sqrMagnitude <= 16f;

        internal static string? CheckAccess(Vector3 playerPosition)
        {
            // The counter is fixed. S1API can hide idle suppliers during a join.
            // Never use a missing stand as permission to buy from anywhere.
            if (!AtStand(playerPosition))
                return "Visit Mara Finch's seed stand outside Vance Walk-In.";
            if (ClinicContacts.Spawned<SeedDealer>() is { } dealer && (!dealer.IsConscious || dealer.IsPanicking ||
                dealer.Supplier?.Status == SupplierStatus.Meeting))
                return "Mara is busy. Try again shortly.";
            return ClinicModule.SeedsUnlocked ? null : ClinicModule.SeedLockHint;
        }

        internal static string BuyLocal(string id)
        {
            if (CheckAccess() is { } blocked) return blocked;
            foreach (var seed in PoppyGarden.SeedVarieties)
            {
                var packet = PoppyGarden.SeedInfo(seed);
                if (packet.Id != id) continue;
                if (OpioidRegistry.GetPrecursorDefinition(packet.Id) is not { } item) break;
                if (Money.GetCashBalance() < packet.Price) return "You need more cash.";
                if (!GameBridge.TryGiveLocal(item, 1)) return "Make room in your inventory and try again.";
                Money.ChangeCashBalance(-packet.Price);
                return $"Bought {item.Name} for ${packet.Price}.";
            }
            return "That item is out of stock.";
        }
    }
}
