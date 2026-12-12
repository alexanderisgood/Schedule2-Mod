using S1API.Entities;
using S1API.Entities.Appearances.AccessoryFields;
using S1API.Entities.Appearances.BodyLayerFields;
using S1API.Entities.Appearances.CustomizationFields;
using S1API.Entities.Appearances.FaceLayerFields;
using S1API.Map;
using UnityEngine;

namespace Schedule2.Clinic
{
    public sealed class DrVanceNPC : NPC
    {
        internal const string Id = "schedule2_dr_vance";
        public override bool IsPhysical => true;
        public override bool IsSupplier => true;

        protected override void ConfigurePrefab(NPCPrefabBuilder builder)
        {
            builder.WithIdentity(Id, "Dr. Martin", "Vance")
                .WithRegion(Region.Westville)
                .WithSpawnPosition(new Vector3(-159.4f, -3.80f, 75.5f), Quaternion.Euler(0, 90, 0))
                .WithAppearanceDefaults(avatar =>
                {
                    avatar.HairPath = HairStyle.Balding;
                    avatar.HairColor = new Color(0.35f, 0.34f, 0.30f);
                    avatar.SkinColor = new Color32(193, 151, 124, 255);
                    avatar.LeftEyeLidColor = avatar.RightEyeLidColor = avatar.SkinColor;
                    avatar.WithFaceLayer(Face.SlightFrown, new Color(0.55f, 0.30f, 0.23f))
                        .WithFaceLayer(Eyes.TiredEyes, new Color(0.62f, 0.40f, 0.36f))
                        .WithBodyLayer(Shirts.Buttonup, new Color(0.34f, 0.58f, 0.55f))
                        .WithBodyLayer(Pants.Jeans, new Color(0.22f, 0.23f, 0.22f))
                        .WithAccessoryLayer(Chest.Blazer, new Color(0.90f, 0.88f, 0.81f))
                        .WithAccessoryLayer(Head.RectangleFrameGlasses, new Color(0.17f, 0.19f, 0.18f))
                        .WithAccessoryLayer(Feet.DressShoes, new Color(0.22f, 0.17f, 0.13f));
                })
                .WithRelationshipDefaults(relationship => relationship.WithConnectionsById(SeedDealer.Id))
                .WithSupplierDefaults(supplier => supplier
                    .WithPersistentId(Id)
                    .WithOrderLimits(300, 2500)
                    .WithUnlockHint("Speak to Vance about the ledger at the clinic.")
                    .WithRecommendationMessage("Walk-in rates stop at sundown. Ask at the back window."));

            // ClinicLocation assigns indoor stations after the storefront and its floor exist.
        }

        protected override void OnCreated()
        {
            base.OnCreated();
            ClinicContacts.EnsureDialogueDatabase(this);
            DrVanceDialogue.Configure(this);
        }
    }
}
