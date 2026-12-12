using System.Collections;
using MelonLoader;
using S1API.Entities;
using S1API.Entities.Appearances.BodyLayerFields;
using S1API.Entities.Appearances.CustomizationFields;
using S1API.Map;
using S1API.Money;
using Schedule2.Core.Opioids;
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
            if (!ClinicModule.Ready || Player.Local is not { } player ||
                Get<SeedDealer>() is not { IsVisible: true, IsConscious: true } dealer ||
                dealer.IsPanicking || (player.Position - (ClinicLocation.SeedStandPosition ?? dealer.Position)).sqrMagnitude > 16f)
                return "Visit Mara Finch's seed stand outside Vance Walk-In.";
            return GameBridge.IsHost ? null : "Mara takes orders from the host.";
        }

        internal static string Purchase(string id, int price)
        {
            if (CheckAccess() is { } blocked) return blocked;
            if (OpioidRegistry.GetPrecursorDefinition(id) is not { } item) return "That item is out of stock.";
            if (Money.GetCashBalance() < price) return "You need more cash.";
            if (!GameBridge.TryGive(item, 1)) return "Make room in your inventory and try again.";
            Money.ChangeCashBalance(-price);
            return $"Bought {item.Name} for ${price}.";
        }
    }
}
