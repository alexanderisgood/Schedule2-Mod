using System.Linq;
using S1API.Economy;
using S1API.Entities;
using S1API.Entities.Appearances.AccessoryFields;
using S1API.Entities.Appearances.BodyLayerFields;
using S1API.Entities.Appearances.CustomizationFields;
using S1API.Entities.Voices;
using S1API.Entities.Equippables;
using S1API.Entities.Schedule;
using S1API.GameTime;
using S1API.Map;
using S1API.Products;
using Schedule2.Core.Bellhaven;
using UnityEngine;

namespace Schedule2.Bellhaven
{
    // S1API discovers individual concrete types and queries role properties before
    // invoking any constructors. Keep the ID and role independent of save state.
    public abstract class Islander : NPC
    {
        protected abstract int Number { get; }
        public override bool IsPhysical => true;
        public override bool IsCustomer => !BellhavenPlan.People[Number].Dealer;
        public override bool IsDealer => BellhavenPlan.People[Number].Dealer;

        private static readonly string[] Hair =
        {
            HairStyle.MessyBob, HairStyle.Balding, HairStyle.Bun, HairStyle.MidFringe, HairStyle.LongSlicked,
            HairStyle.SidePartBob, HairStyle.Mohawk, HairStyle.LowBun, HairStyle.Spiky, HairStyle.LongCurly,
            HairStyle.ShoulderLength, HairStyle.Receding, HairStyle.Afro, HairStyle.MessyBob, HairStyle.LowBun,
            HairStyle.BuzzCut, HairStyle.SidePartBob, HairStyle.Peaked, HairStyle.Bun, HairStyle.Afro
        };
        private static readonly string[] ShirtsByStyle = { Shirts.FlannelButtonUp, Shirts.TShirt,
            Shirts.VNeck, Shirts.RolledButtonUp, Shirts.Buttonup, Shirts.TuckedTShirt };
        private static readonly int[] Complexions = { 0xd9a46f, 0x915b43, 0xefbc95, 0xb57551, 0x704633, 0xc18d6c };
        private static readonly int[] HairColors = { 0x301f24, 0x55382b, 0xa7512c, 0xe1ad68, 0x231e23, 0x978c84 };
        private static readonly int[] Clothes = { 0x298484, 0xd65d36, 0xe9ae39, 0x3a557a, 0x20605f,
            0xb34a86, 0x29273b, 0x5078b9, 0x932e47, 0x75499b, 0xa44338, 0x466b43, 0x9c8436,
            0xc2cc7b, 0x287252, 0xb34f2e, 0x5395a0, 0x344655, 0xf09337, 0x64352b };
        private static readonly string[] Effects = { "Calming", "Energizing", "Focused", "Euphoric", "Refreshing", "Sedating" };
        private static Color32 ColorOf(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        protected override void ConfigurePrefab(NPCPrefabBuilder builder)
        {
            var person = BellhavenPlan.People[Number];
            int i = person.Index;
            var facing = new Vector3(person.Address.Facing.x, 0, person.Address.Facing.z);
            builder.WithIdentity(person.Id, person.First, person.Last)
                .WithRegion((Region)person.WardIndex)
                .WithSpawnPosition(Town.At(person.Home), Quaternion.LookRotation(facing))
                .WithVoice(person.Female ? (i % 2 == 0 ? NPCVoiceCatalog.Female1 : NPCVoiceCatalog.Female2)
                    : i % 3 == 0 ? NPCVoiceCatalog.Hippie : i % 3 == 1 ? NPCVoiceCatalog.Monotone : NPCVoiceCatalog.Timid,
                    .91f + .04f * (i % 6))
                .WithAppearanceDefaults(a =>
                {
                    a.Gender = person.Female ? 1f : 0f;
                    a.Height = .92f + .025f * (i * 3 % 7);
                    a.Weight = .27f + .08f * (i * 4 % 7);
                    a.EyebrowRestingAngle = (i % 5 - 2) * 2f;
                    a.HairPath = Hair[i % Hair.Length];
                    a.HairColor = ColorOf(HairColors[(i + person.Slot) % HairColors.Length]);
                    a.SkinColor = ColorOf(Complexions[(i * 5) % Complexions.Length]);
                    a.LeftEyeLidColor = a.RightEyeLidColor = a.SkinColor;
                    a.WithBodyLayer(ShirtsByStyle[i % ShirtsByStyle.Length], ColorOf(Clothes[i % Clothes.Length]))
                        .WithBodyLayer(i % 3 == 0 ? Pants.CargoPants : Pants.Jeans, ColorOf(i % 2 == 0 ? 0x344357 : 0x524943))
                        .WithAccessoryLayer(person.Dealer ? Feet.DressShoes : Feet.Sneakers, ColorOf(i % 3 == 0 ? 0xd9c5aa : 0x272734));
                })
                .WithRelationshipDefaults(r => r.WithConnectionsById(person.Connections().ToArray()))
                .WithSchedule(s =>
                {
                    foreach (var stop in BellhavenPlan.Routine(person))
                    {
                        // The prefab is prepared before the scene. S1API resolves
                        // this stable name once the doors have registered.
                        if (stop.Task == BellhavenPlan.Activity.Rest)
                        {
                            s.Add(new StayInBuildingSpec
                            {
                                BuildingName = person.HomeName, DoorIndex = 0,
                                StartTime = stop.Time, DurationMinutes = stop.Duration, Name = "Rest"
                            });
                            continue;
                        }
                        var at = Town.At(stop.Place.Pair);
                        if (stop.Duration == 0)
                        {
                            s.WalkTo(at, stop.Time, within: .45f, warpIfSkipped: true,
                                forward: new Vector3(stop.Facing.x, 0, stop.Facing.z), name: stop.Task.ToString());
                            continue;
                        }
                        var pause = s.LocationBased(at, stop.Time, stop.Duration)
                            .Within(.45f).WarpIfSkipped().FaceDestinationDirection(false).Named(stop.Task.ToString());
                        if (stop.Task == BellhavenPlan.Activity.Coffee)
                            pause.WithDrink(EquippablePath.Coffee).OnArriveDrinking();
                        else
                            pause.WithItem(EquippablePath.Phone_Raised).OnArriveHoldItem();
                    }
                });

            if (person.Dealer)
            {
                builder.WithDealerDefaults(d =>
                {
                    d.WithDealerType(DealerType.PlayerDealer).WithSigningFee(person.District.Fee)
                        .WithCut(person.District.Cut).WithHomeName(person.District.House)
                        .AllowExcessQuality(true);
                });
                return;
            }

            // Our lab family (including LSD and 2C-B) uses MDMA compatibility.
            // Clinic products use Heroin. Native scoring still accounts for quality,
            // mixed properties, listings, learned preferences and dealer inventory.
            builder.WithCustomerDefaults(c => c.WithSpending(person.Budget * .6f, person.Budget)
                .WithOrdersPerWeek(2, 4).WithPreferredOrderDay((Day)(i % 7)).WithOrderTime(person.Time)
                .WithStandards(person.Slot == 0 ? CustomerStandard.Low :
                    person.Budget >= 1300 ? CustomerStandard.High : CustomerStandard.Moderate)
                .AllowDirectApproach(true).GuaranteeFirstSample(person.Slot <= 1)
                .WithMutualRelationRequirement(1.5f, 3f)
                .WithAffinities(new[]
                {
                    (DrugType.Marijuana, person.Affinity(BellhavenPlan.Family.Green)),
                    (DrugType.Methamphetamine, person.Affinity(BellhavenPlan.Family.Crystal)),
                    (DrugType.Cocaine, person.Affinity(BellhavenPlan.Family.White)),
                    (DrugType.MDMA, person.Affinity(BellhavenPlan.Family.Club)),
                    (DrugType.Shrooms, person.Affinity(BellhavenPlan.Family.Fungi)),
                    (DrugType.Heroin, person.Affinity(BellhavenPlan.Family.Rx))
                })
                .WithPreferredPropertiesByName(Effects[(int)person.Favorite], Effects[(int)person.Secondary]));
        }

        protected override void OnCreated()
        {
            base.OnCreated();
            Town.Bind(this, BellhavenPlan.People[Number]);
        }
    }

    public sealed class PiaRowe : Islander { protected override int Number => 0; }
    public sealed class OttoKeel : Islander { protected override int Number => 1; }
    public sealed class NellWaters : Islander { protected override int Number => 2; }
    public sealed class SolAbril : Islander { protected override int Number => 3; }
    public sealed class TessMorse : Islander { protected override int Number => 4; }
    public sealed class LenDrake : Islander { protected override int Number => 5; }
    public sealed class IvySalt : Islander { protected override int Number => 6; }
    public sealed class OmarHale : Islander { protected override int Number => 7; }
    public sealed class GiaShoal : Islander { protected override int Number => 8; }
    public sealed class BoSawyer : Islander { protected override int Number => 9; }
    public sealed class ReefCalder : Islander { protected override int Number => 10; }
    public sealed class JunoWilde : Islander { protected override int Number => 11; }
    public sealed class KitLowell : Islander { protected override int Number => 12; }
    public sealed class ValHsu : Islander { protected override int Number => 13; }
    public sealed class LexHart : Islander { protected override int Number => 14; }
    public sealed class NicoRay : Islander { protected override int Number => 15; }
    public sealed class AvaStarling : Islander { protected override int Number => 16; }
    public sealed class ZedMoon : Islander { protected override int Number => 17; }
    public sealed class MonaWells : Islander { protected override int Number => 18; }
    public sealed class CyRivers : Islander { protected override int Number => 19; }
    public sealed class LuzQuinn : Islander { protected override int Number => 20; }
    public sealed class RomyVega : Islander { protected override int Number => 21; }
    public sealed class IdaBell : Islander { protected override int Number => 22; }
    public sealed class AmosReed : Islander { protected override int Number => 23; }
    public sealed class WesLark : Islander { protected override int Number => 24; }
    public sealed class CleoLin : Islander { protected override int Number => 25; }
    public sealed class RueGreen : Islander { protected override int Number => 26; }
    public sealed class FinnBirch : Islander { protected override int Number => 27; }
    public sealed class NinaLake : Islander { protected override int Number => 28; }
    public sealed class HugoDale : Islander { protected override int Number => 29; }
    public sealed class JuneMoss : Islander { protected override int Number => 30; }
    public sealed class EliField : Islander { protected override int Number => 31; }
    public sealed class BriarPark : Islander { protected override int Number => 32; }
    public sealed class RafFlint : Islander { protected override int Number => 33; }
    public sealed class BeaWalsh : Islander { protected override int Number => 34; }
    public sealed class DexPorter : Islander { protected override int Number => 35; }
    public sealed class JoSparks : Islander { protected override int Number => 36; }
    public sealed class EttaShaw : Islander { protected override int Number => 37; }
    public sealed class CalTurner : Islander { protected override int Number => 38; }
    public sealed class AdaMills : Islander { protected override int Number => 39; }
    public sealed class VicYork : Islander { protected override int Number => 40; }
    public sealed class DotCrane : Islander { protected override int Number => 41; }
    public sealed class RoyHarlow : Islander { protected override int Number => 42; }
    public sealed class MaceFerris : Islander { protected override int Number => 43; }
}
