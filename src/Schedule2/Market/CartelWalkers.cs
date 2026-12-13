using S1API.Entities;
using S1API.Entities.Appearances.AccessoryFields;
using S1API.Entities.Appearances.BodyLayerFields;
using S1API.Entities.Appearances.CustomizationFields;
using S1API.Map;
using Schedule2.Clinic;
using UnityEngine;

namespace Schedule2.Market
{
    // Register the same two physical NPC prefabs on every peer, regardless of story progress.
    // S1API owns their network spawn and save identity. Neither uses the game's quest goon pool.
    public sealed class RaulSoto : NPC
    {
        private const string Id = "schedule2_raul_soto";
        public override bool IsPhysical => true;

        protected override void ConfigurePrefab(NPCPrefabBuilder builder)
        {
            builder.WithIdentity(Id, "Raul", "Soto").WithRegion(Region.Westville)
                .WithSpawnPosition(new Vector3(-55.85f, -3.88f, 58.85f))
                .WithAppearanceDefaults(avatar =>
                {
                    avatar.HairPath = HairStyle.CloseBuzzCut;
                    avatar.HairColor = new Color32(45, 35, 26, 255);
                    avatar.SkinColor = new Color32(158, 104, 75, 255);
                    avatar.LeftEyeLidColor = avatar.RightEyeLidColor = avatar.SkinColor;
                    avatar.WithBodyLayer(Shirts.Buttonup, new Color32(119, 35, 50, 255))
                        .WithBodyLayer(Pants.Jeans, new Color32(32, 34, 40, 255))
                        .WithAccessoryLayer(Head.LegendSunglasses, new Color32(33, 29, 26, 255))
                        .WithAccessoryLayer(Feet.DressShoes, new Color32(46, 31, 25, 255));
                });
        }

        protected override void OnCreated()
        {
            base.OnCreated();
            ClinicContacts.EnsureDialogueDatabase(this);
            Dialogue.BuildAndRegisterContainer(Id, dialogue => dialogue.AddNode("ENTRY",
                "The cartel pays me to keep an eye on the neighbourhood. Today it's mostly parking tickets."));
            Dialogue.UseContainerOnInteract(Id);
        }
    }

    public sealed class TomasVega : NPC
    {
        private const string Id = "schedule2_tomas_vega";
        public override bool IsPhysical => true;

        protected override void ConfigurePrefab(NPCPrefabBuilder builder)
        {
            builder.WithIdentity(Id, "Tomas", "Vega").WithRegion(Region.Westville)
                .WithSpawnPosition(new Vector3(-160.25f, -3.88f, 66.25f))
                .WithAppearanceDefaults(avatar =>
                {
                    avatar.HairPath = HairStyle.Peaked;
                    avatar.HairColor = new Color32(37, 31, 30, 255);
                    avatar.SkinColor = new Color32(198, 145, 106, 255);
                    avatar.LeftEyeLidColor = avatar.RightEyeLidColor = avatar.SkinColor;
                    avatar.WithBodyLayer(Shirts.VNeck, new Color32(34, 30, 37, 255))
                        .WithBodyLayer(Pants.Jeans, new Color32(43, 42, 48, 255))
                        .WithAccessoryLayer(Chest.CollarJacket, new Color32(119, 35, 50, 255))
                        .WithAccessoryLayer(Neck.GoldChain, new Color32(234, 188, 84, 255))
                        .WithAccessoryLayer(Feet.Sneakers, new Color32(217, 211, 191, 255));
                });
        }

        protected override void OnCreated()
        {
            base.OnCreated();
            ClinicContacts.EnsureDialogueDatabase(this);
            Dialogue.BuildAndRegisterContainer(Id, dialogue => dialogue.AddNode("ENTRY",
                "Raul gets the short walk. I get the whole city. That's the cartel for you."));
            Dialogue.UseContainerOnInteract(Id);
        }
    }
}
