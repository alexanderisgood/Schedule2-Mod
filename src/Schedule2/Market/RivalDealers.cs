using S1API.Entities;
using S1API.Entities.Appearances.BodyLayerFields;
using S1API.Entities.Appearances.CustomizationFields;
using S1API.Map;
using S1API.Messaging;
using UnityEngine;

namespace Schedule2.Market
{
    public sealed class EllisWard : NPC
    {
        internal const string Id = "schedule2_ellis_ward";
        internal const string DisplayName = "Ellis Ward";
        internal static readonly Vector3 Corner = new Vector3(-74.45f, -3.88f, 72.20f);
        public override bool IsPhysical => true;

        protected override void ConfigurePrefab(NPCPrefabBuilder builder)
        {
            builder.WithIdentity(Id, "Ellis", "Ward").WithRegion(Region.Westville)
                .WithSpawnPosition(Corner, Quaternion.Euler(0, 160, 0))
                .WithAppearanceDefaults(avatar =>
                {
                    avatar.HairPath = HairStyle.BuzzCut;
                    avatar.HairColor = new Color32(65, 52, 41, 255);
                    avatar.SkinColor = new Color32(160, 118, 84, 255);
                    avatar.LeftEyeLidColor = avatar.RightEyeLidColor = avatar.SkinColor;
                    avatar.WithBodyLayer(Shirts.FlannelButtonUp, new Color32(52, 77, 99, 255))
                        .WithBodyLayer(Pants.Jeans, new Color32(43, 45, 49, 255));
                });
        }

        protected override void OnResponseLoaded(Response response) => RivalMarket.RestoreReply(this, response);

        protected override void OnCreated()
        {
            base.OnCreated();
            Dialogue.BuildAndRegisterContainer(Id, dialogue => dialogue.AddNode("ENTRY",
                "Word travels fast in Westville. Your regulars ask me for prices too."));
            Dialogue.UseContainerOnInteract(Id);
            Dialogue.OnConversationStart(() => RivalMarket.Introduce(this));
        }
    }

    public sealed class NicoCruz : NPC
    {
        internal const string Id = "schedule2_nico_cruz";
        internal const string DisplayName = "Nico Cruz";
        public override bool IsPhysical => true;

        protected override void ConfigurePrefab(NPCPrefabBuilder builder)
        {
            // The second district is save-dependent. Tick assigns the actual region
            // and finds a walkable corner by a local customer's delivery point.
            builder.WithIdentity(Id, "Nico", "Cruz").WithRegion(Region.Northtown)
                .WithSpawnPosition(EllisWard.Corner + Vector3.right * 3, Quaternion.identity)
                .WithAppearanceDefaults(avatar =>
                {
                    avatar.HairPath = HairStyle.LongSlicked;
                    avatar.HairColor = new Color32(39, 34, 33, 255);
                    avatar.SkinColor = new Color32(191, 139, 104, 255);
                    avatar.LeftEyeLidColor = avatar.RightEyeLidColor = avatar.SkinColor;
                    avatar.WithBodyLayer(Shirts.RolledButtonUp, new Color32(148, 65, 54, 255))
                        .WithBodyLayer(Pants.Jeans, new Color32(48, 42, 43, 255));
                });
        }

        protected override void OnResponseLoaded(Response response) => RivalMarket.RestoreReply(this, response);

        protected override void OnCreated()
        {
            base.OnCreated();
            Dialogue.BuildAndRegisterContainer(Id, dialogue => dialogue.AddNode("ENTRY",
                "You've got customers here now. Keep it to business. My people take things personally."));
            Dialogue.UseContainerOnInteract(Id);
            Dialogue.OnConversationStart(() => RivalMarket.Introduce(this));
        }
    }
}
