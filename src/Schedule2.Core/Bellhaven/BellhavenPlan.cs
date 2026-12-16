using System;
using System.Collections.Generic;

namespace Schedule2.Core.Bellhaven
{
    // Distinct IDs survive renames and changes to presentation. Save files refer to
    // customer IDs and delivery GUIDs, never to an object instance or spawn order.
    public static partial class BellhavenPlan
    {
        public const float X = 404, Y = 4, Z = -62, HalfWidth = 110, HalfDepth = 89;
        public const string Prefix = "schedule2_bh_";
        public const int CustomersPerWard = 10, PeoplePerWard = CustomersPerWard + 1;
        public const int Introductions = 3;
        public static readonly string[] Regions = { "Northtown", "Westville", "Downtown", "Docks" };
        public static bool CanIntroduce(int ward, bool regionOpen, int previous) =>
            regionOpen && (ward == 0 || previous >= Introductions);

        public static readonly Ward[] Wards =
        {
            new Ward("Netter's Quay", "Fillet & Son", 1250, .20f),
            new Ward("Neon Mile", "The Lyric", 2000, .19f),
            new Ward("Orchard Hill", "Cider House", 2400, .18f),
            new Ward("Foundry Ward", "Union Works", 3000, .17f)
        };

        public enum Family { Green, Crystal, White, Club, Fungi, Rx }

        public sealed class Ward
        {
            public readonly string Name, House;
            public readonly int Fee;
            public readonly float Cut;
            public Ward(string name, string house, int fee, float cut) =>
                (Name, House, Fee, Cut) = (name, house, fee, cut);
        }

        public sealed class Resident
        {
            public readonly string Id, First, Last;
            public readonly int WardIndex, Slot, Budget, Time;
            public readonly bool Female;
            public readonly Family Favorite, Secondary;
            public Ward District => Wards[WardIndex];
            public bool Dealer => Slot == CustomersPerWard;
            public int Index => WardIndex * PeoplePerWard + Slot;
            public string LocationId => $"be11a001-2230-4570-a401-1000000000{Index:D2}";
            public string HouseId => Dealer ? $"be11a002-2230-4570-a401-1000000000{WardIndex:D2}" :
                $"be11a003-2230-4570-a401-1000000000{Index:D2}";
            public string HomeName => Dealer ? District.House : "Bellhaven / " + Shops[WardIndex, Slot];

            internal Resident(int district, int slot, string id, string name, bool female,
                Family favorite = Family.Green, Family secondary = Family.Club, int budget = 0, int time = 0)
            {
                WardIndex = district;
                Slot = slot;
                Id = Prefix + id;
                First = name.Split(' ')[0];
                Last = name.Split(' ')[1];
                Female = female;
                Favorite = favorite;
                Secondary = secondary;
                Budget = budget;
                Time = time;
            }

            public float Affinity(Family type) => type == Favorite ? .92f : type == Secondary ? .68f :
                type == (Family)(((int)Favorite + 3) % 6) ? -.22f : .08f;

            public Lot Address => Addresses[Index];
            public Lot Workplace => Dealer ? Address : Addresses[WardIndex*PeoplePerWard + (Slot+4)%CustomersPerWard];
            public (float x, float z) Home => Address.At(0,2.45f);
            public (float x, float z) Work => Workplace.At(Dealer ? -3 : 2,2.35f);
            public (float x, float z) Evening => Dealer ? Home : Dusk[WardIndex*CustomersPerWard + Slot].Pair;
            public Point EveningFacing => Dealer ? Address.Facing :
                (Dusk[WardIndex*CustomersPerWard + (Slot ^ 1)] - (Point)Evening).Unit;
            public (float x, float z) Meeting => Address.At(0,4.1f);
            public (float x, float z) Approach => Address.At(-2.8f,4.1f);
            public (float x, float z) Handoff => Address.At(0,5.3f);
            public (float x, float z) Threshold => Address.At(0,1.75f);
            public string MeetingName => District.Name + " / " + (Dealer ? District.House : Shops[WardIndex, Slot]);

            public IEnumerable<string> Connections()
            {
                int first = WardIndex * PeoplePerWard;
                if (Dealer)
                {
                    for (int i = 0; i < CustomersPerWard; i++) yield return People[first + i].Id;
                    yield break;
                }
                yield return People[first + CustomersPerWard].Id;
                yield return People[first + (Slot + 1) % CustomersPerWard].Id;
                yield return People[first + (Slot + CustomersPerWard - 1) % CustomersPerWard].Id;
                yield return People[first + (Slot + CustomersPerWard / 2) % CustomersPerWard].Id;
            }
        }

        public static readonly string[,] Shops = {
            { "Bait Box", "Low Tide", "Gull Inn", "Rope Co", "Salt Ice", "Reel Repair", "Anchor Bar", "Fishmongers", "East Net", "Harbour Baths" },
            { "Afterglow", "Side B", "Lucky 8", "Laser Cat", "Hot Slice", "Video Club", "Mirage", "Vinyl Works", "Pool Hall", "Midnight FM" },
            { "Pip & Co", "Sun Room", "Hill Books", "The Hive", "Farm Fresh", "Rose Cafe", "Honeycomb", "Wild Mint", "Apple Yard", "Green Shed" },
            { "Bolt Bros", "Shift End", "Red Kiln", "Tool Hire", "Alloy", "Steel Toe", "Tin Press", "Forge Cafe", "Piston Club", "Rail Post" }
        };

        public static readonly Resident[] People =
        {
            new Resident(0, 0, "pia", "Pia Rowe", true, Family.Green, Family.Club, 560, 800),
            new Resident(0, 1, "otto", "Otto Keel", false, Family.Crystal, Family.Rx, 740, 1015),
            new Resident(0, 2, "nell", "Nell Waters", true, Family.Fungi, Family.Green, 680, 1410),
            new Resident(0, 3, "sol", "Sol Abril", false, Family.Club, Family.White, 950, 1840),
            new Resident(0, 4, "tess", "Tess Morse", true, Family.Green, Family.Club, 620, 930),
            new Resident(0, 5, "len", "Len Drake", false, Family.Fungi, Family.White, 703, 1215),
            new Resident(0, 6, "ivy", "Ivy Salt", true, Family.Club, Family.Green, 786, 1430),
            new Resident(0, 7, "omar", "Omar Hale", false, Family.Crystal, Family.Rx, 869, 1610),
            new Resident(0, 8, "gia", "Gia Shoal", true, Family.Green, Family.Fungi, 952, 1925),
            new Resident(0, 9, "bo", "Bo Sawyer", false, Family.Rx, Family.Green, 1035, 2040),
            new Resident(0, 10, "reef", "Reef Calder", false),
            new Resident(1, 0, "juno", "Juno Wilde", true, Family.Club, Family.Fungi, 1100, 1230),
            new Resident(1, 1, "kit", "Kit Lowell", false, Family.White, Family.Club, 1390, 1600),
            new Resident(1, 2, "val", "Val Hsu", true, Family.Green, Family.Crystal, 810, 1745),
            new Resident(1, 3, "lex", "Lex Hart", false, Family.Club, Family.Green, 1240, 2030),
            new Resident(1, 4, "nico", "Nico Ray", false, Family.Club, Family.White, 830, 935),
            new Resident(1, 5, "ava", "Ava Starling", true, Family.White, Family.Rx, 913, 1220),
            new Resident(1, 6, "zed", "Zed Moon", false, Family.Club, Family.Fungi, 996, 1435),
            new Resident(1, 7, "mona", "Mona Wells", true, Family.Fungi, Family.Club, 1079, 1615),
            new Resident(1, 8, "cy", "Cy Rivers", false, Family.Green, Family.Club, 1162, 1930),
            new Resident(1, 9, "luz", "Luz Quinn", true, Family.Crystal, Family.White, 1245, 2045),
            new Resident(1, 10, "romy", "Romy Vega", true),
            new Resident(2, 0, "ida", "Ida Bell", true, Family.Fungi, Family.Club, 1040, 845),
            new Resident(2, 1, "amos", "Amos Reed", false, Family.Green, Family.Rx, 890, 1130),
            new Resident(2, 2, "wes", "Wes Lark", false, Family.Rx, Family.Fungi, 1310, 1450),
            new Resident(2, 3, "cleo", "Cleo Lin", true, Family.White, Family.Green, 1490, 1910),
            new Resident(2, 4, "rue", "Rue Green", true, Family.Fungi, Family.Green, 1040, 940),
            new Resident(2, 5, "finn", "Finn Birch", false, Family.Rx, Family.Fungi, 1123, 1225),
            new Resident(2, 6, "nina", "Nina Lake", true, Family.Green, Family.Crystal, 1206, 1440),
            new Resident(2, 7, "hugo", "Hugo Dale", false, Family.White, Family.Rx, 1289, 1620),
            new Resident(2, 8, "june", "June Moss", true, Family.Fungi, Family.Club, 1372, 1935),
            new Resident(2, 9, "eli", "Eli Field", false, Family.Green, Family.Rx, 1455, 2050),
            new Resident(2, 10, "briar", "Briar Park", true),
            new Resident(3, 0, "raf", "Raf Flint", false, Family.Crystal, Family.Rx, 980, 735),
            new Resident(3, 1, "bea", "Bea Walsh", true, Family.Rx, Family.White, 1460, 1100),
            new Resident(3, 2, "dex", "Dex Porter", false, Family.White, Family.Club, 1720, 1530),
            new Resident(3, 3, "jo", "Jo Sparks", true, Family.Crystal, Family.Green, 1350, 1810),
            new Resident(3, 4, "etta", "Etta Shaw", false, Family.Crystal, Family.Club, 1250, 945),
            new Resident(3, 5, "cal", "Cal Turner", true, Family.White, Family.Crystal, 1333, 1230),
            new Resident(3, 6, "ada", "Ada Mills", false, Family.Rx, Family.Green, 1416, 1445),
            new Resident(3, 7, "vic", "Vic York", true, Family.Crystal, Family.Fungi, 1499, 1625),
            new Resident(3, 8, "dot", "Dot Crane", false, Family.Club, Family.White, 1582, 1940),
            new Resident(3, 9, "roy", "Roy Harlow", true, Family.White, Family.Rx, 1665, 2055),
            new Resident(3, 10, "mace", "Mace Ferris", false)
        };

        private static readonly Dictionary<string, Resident> Directory = BuildDirectory();

        private static Dictionary<string, Resident> BuildDirectory()
        {
            var index = new Dictionary<string, Resident>(StringComparer.OrdinalIgnoreCase);
            foreach (var person in People) index.Add(person.Id, person);
            return index;
        }

        public static Resident? Find(string? id) => id != null && Directory.TryGetValue(id, out var p) ? p : null;
        public static bool Contains(float x, float z) => Math.Abs(x - X) <= HalfWidth + 3 && Math.Abs(z - Z) <= HalfDepth + 3;
        // Native phone coordinates, centred on the extended map for both towns.
        public const float Scale = 1024f / 204.54f, MapX = (X - 10.49f) * Scale - EastExtension / 2, MapY = (Z + 3.69f) * Scale;
        public const float EastExtension = 1792;
        public static (float x, float y) Project(float x, float z) => ((x - 10.49f) * Scale - EastExtension / 2, (z + 3.69f) * Scale);
    }
}
