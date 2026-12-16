using System;

namespace Schedule2.Core.Bellhaven
{
    // Metres relative to the island origin, with +z pointing north. One survey
    // drives the meshes, phone atlas, schedules and native contract transforms.
    public static partial class BellhavenPlan
    {
        public readonly struct Point
        {
            public readonly float x, z;
            public Point(float x, float z) => (this.x, this.z) = (x, z);
            public static implicit operator Point((float x, float z) p) => new Point(p.x, p.z);
            public (float x, float z) Pair => (x,z);
            public static Point operator +(Point a, Point b) => new Point(a.x+b.x,a.z+b.z);
            public static Point operator -(Point a, Point b) => new Point(a.x-b.x,a.z-b.z);
            public static Point operator *(Point a, float s) => new Point(a.x*s,a.z*s);
            public float Length => MathF.Sqrt(x*x+z*z);
            public Point Unit => this * (1f / Math.Max(.0001f,Length));
            public Point Right => new Point(z,-x);
        }

        // Front is the door on the street, not the centre of the building.
        public readonly struct Lot
        {
            public readonly Point Front, Facing;
            public readonly float Yaw, Width, Depth;
            public readonly int Floors;
            public Lot(float x,float z,float yaw,float width,float depth,int floors)
            {
                Front=(x,z);
                Yaw=yaw;
                Width=width;
                Depth=depth;
                Floors=floors;
                float radians=yaw*MathF.PI/180;
                Facing=(MathF.Sin(radians),MathF.Cos(radians));
            }
            public Point Position(float across,float outwards) => Front + Facing.Right * across + Facing * outwards;
            public (float x,float z) At(float across,float outwards) => Position(across,outwards).Pair;
            public bool Covers(Point point)
            {
                var to=point-Front;
                float across=to.x*Facing.z-to.z*Facing.x;
                float depth=-to.x*Facing.x-to.z*Facing.z;
                return Math.Abs(across)<Width*.5f && depth>0 && depth<Depth;
            }
        }

        public const float LandingX=-45, LandingZ=-61;
        public static readonly Point ClockSquare=(-9,-13);
        public static readonly Point Mill=(-68,64), Wheel=(96,-42);
        public static readonly Point[] SouthBank = {
            (-103,-23),(-88,-17),(-76,-7),(-73,-5),(-63,-5),(-48,-7),(-36,-8),(-26,-5),
            (-15,2),(-3,2),(6,-1),(13,-7),(26,-12),(37,-11),(47,-8),(58,3),(70,3),(76,5),
            (88,2),(102,-1),(105,-23),(103,-31),(106,-44),(104,-49),(96,-54),(84,-62),(81,-71),
            (70,-79),(56,-80),(46,-77),(34,-80),(18,-87),(1,-81),(-8,-72),(-14,-67),
            (-28,-72),(-53,-72),(-64,-69),(-70,-61),(-73,-51),(-78,-46),(-85,-47),
            (-94,-54),(-100,-53),(-106,-46),(-108,-37),(-108,-27)
        };
        public static readonly Point[] NorthBank = {
            (-104,-9),(-90,-6),(-81,0),(-73,7),(-63,7),(-52,4),(-42,3),(-31,4),(-15,14),
            (-3,14),(1,13),(10,8),(17,3),(31,1),(48,4),(58,16),(70,16),(79,16),
            (91,11),(104,12),(108,31),(99,44),(91,49),(92,62),(87,70),(74,74),
            (62,77),(51,84),(35,86),(23,81),(16,74),(6,74),(-6,80),(-20,85),
            (-36,86),(-56,81),(-66,69),(-76,69),(-90,58),(-97,44),(-94,33),
            (-102,24),(-101,12),(-107,0)
        };
        public static readonly (float x,float south,float north,float width)[] Bridges = {
            (-68,-5,7,6), (-9,2,14,9), (64,3,16,8)
        };

        // The two approaches to the orchard meet on a level ridge. Both grades
        // are 1 in 3 and the old wharf, yards and bridges all stay at sea level.
        public static float Ground(float x, float z) => Math.Clamp(Math.Min(z-18, -x-10), 0, 15) / 3;

        // Both shores run west to east as far as the mouth of the channel.
        private static float BankAt(Point[] bank, float x)
        {
            for(int i=1;i<bank.Length;i++)
            {
                Point a=bank[i-1], b=bank[i];
                if(x<=b.x || b.x>=100)
                    return a.z+(b.z-a.z)*Math.Clamp((x-a.x)/(b.x-a.x),0,1);
            }
            return 0;
        }

        public static int Zone(float x, float z)
        {
            x-=X; z-=Z;
            float tide=(BankAt(SouthBank,x)+BankAt(NorthBank,x))*.5f;
            if(z>=tide) return x< -9+.2f*(z-12) ? 2 : 3;
            return x< -2+.08f*(z+10) ? 0 : 1;
        }

        // A save from the rectangular town may put a player in the new
        // channel or behind a relocated facade. Keep valid street positions.
        public static bool CanResume(Point p, bool businessesOpen = false)
        {
            if (OnRoad(X+p.x,Z+p.z)) return true;
            foreach(var (x,s,n,w) in Bridges)
                if(p.z>=s && p.z<=n && Math.Abs(p.x-x)<w*.5f) return true;
            if(!OnBank(p,NorthBank) && !OnBank(p,SouthBank)) return false;
            foreach(var lot in Addresses) if(lot.Covers(p)) return false;
            for (int i=0; i<Terraces.Length; i++)
            {
                if (businessesOpen && (i==0 || i==PuffsLot)) continue;
                if (Terraces[i].Covers(p)) return false;
            }
            return true;
        }

        public enum Way { Avenue, Lane, Trail, Rail }
        public sealed class Street
        {
            public readonly Way Kind;
            public readonly Point[] Path;
            public readonly float Width;
            public Street(Way kind,float width,params Point[] through)
            {
                Kind=kind;
                Width=width;
                const int samples=6;
                Path = new Point[(through.Length-1)*samples+1];
                for(int i=0;i<through.Length-1;i++)
                {
                    Point a=through[Math.Max(0,i-1)], b=through[i], c=through[i+1], d=through[Math.Min(through.Length-1,i+2)];
                    for(int j=0;j<samples;j++)
                    {
                        float t=j/(float)samples;
                        Path[i*samples+j]=b + ((c-a) + (a*2-b*5+c*4-d + (b*3-a-c*3+d)*t)*t)*(.5f*t);
                    }
                }
                Path[Path.Length-1]=through[through.Length-1];
            }
        }

        public static readonly Street[] Streets = {
            new Street(Way.Avenue,6f,(-108,-32),(-102,-32),(-95,-32),(-83,-27),(-70,-21),(-56,-22),(-42,-25),(-29,-23),(-17,-16),(-9,-13)),
            new Street(Way.Avenue,6.5f,(-9,-13),(6,-19),(15,-29),(29,-33),(44,-30),(55,-23),(65,-18),(77,-16),(89,-21)),
            new Street(Way.Lane,4.6f,(-68,-21),(-66,-37),(-57,-48),(-46,-50),(-32,-49),(-17,-46),(-5,-53),(1,-65),(15,-70),(28,-64),(38,-57),(50,-58),(61,-60),(73,-56),(83,-45),(89,-21)),
            new Street(Way.Trail,4,(-45,-62),(-46,-50),(-42,-40),(-36,-32),(-34,-24)),
            new Street(Way.Lane,3.7f,(-17,-46),(-13,-28),(-9,-13)),
            new Street(Way.Lane,4.1f,(15,-29),(19,-45),(28,-64)),
            new Street(Way.Trail,4.3f,(55,-23),(53,-39),(61,-60)),
            new Street(Way.Lane,4.4f,(-68,-21),(-68,-5),(-68,7),(-73,17),(-70,29),(-63,40),(-49,47),(-35,45),(-22,38),(-9,28)),
            new Street(Way.Trail,3.2f,(-73,17),(-86,25),(-85,43),(-72,54),(-51,64),(-34,65),(-20,60),(-22,38)),
            new Street(Way.Avenue,5.4f,(-9,-13),(-9,2),(-9,14),(-9,28),(5,20),(19,19),(36,24),(51,30),(64,31),(76,37),(79,51),(68,57),(47,57),(29,47),(10,49),(-2,39),(-9,28)),
            new Street(Way.Avenue,5.7f,(64,-18),(64,3),(64,16),(64,31)),
            new Street(Way.Lane,3.8f,(19,19),(20,31),(29,47),(28,58),(19,71)),
            new Street(Way.Rail,2.5f,(89,19),(88,33),(87,51),(78,63),(57,68),(27,70))
        };

        // Independent street addresses in stable resident order. The last
        // frontage in each group belongs to that district's dealer.
        public static readonly Lot[] Addresses = {
            // Fish market, sail lofts and old terraced houses.
            new Lot(-55,-29,8,8,8,2), new Lot(-46,-32,19,7,7,3),
            new Lot(-82,-36,-29,10,7,3), new Lot(-76,-16,156,7,6,1),
            new Lot(-59,-15,183,8,6,2), new Lot(-48,-17,193,9,6,1),
            new Lot(-31,-16,163,8,6,3), new Lot(-22,-11,148,8,6,2),
            new Lot(-32,-55,-9,9,8,1), new Lot(-24,-43,180,8,5,2),
            new Lot(-25,-29,-14,11,7,3),
            // Cinema strip, narrow backstreet clubs and pier.
            new Lot(4,-29,-39,9,6,3), new Lot(8,-42,81,8,8,2),
            new Lot(23,-25,170,9,6,3), new Lot(36,-24,194,11,8,2),
            new Lot(46,-40,10,8,7,1), new Lot(62,-39,-91,7,6,3),
            new Lot(72,-25,12,10,9,4), new Lot(77,-44,102,9,8,2),
            new Lot(45,-65,8,13,8,2), new Lot(13,-63,159,9,7,3),
            new Lot(33,-40,-3,12,8,3),
            // Raised gardens, cider square and a road beside the water.
            new Lot(-52,39,-10,8,6,2), new Lot(-41,40,9,8,7,2),
            new Lot(-38,53,190,9,7,2), new Lot(-67,45,122,8,6,1),
            new Lot(-79,40,-71,9,7,2), new Lot(-81,12,112,9,7,1),
            new Lot(-56,13,-167,9,5,2), new Lot(-37,12,179,10,6,2),
            new Lot(-32,69,177,8,8,1), new Lot(-43,69,166,9,7,1),
            new Lot(-52,53,187,12,5,2),
            // Print works, basin yards and converted railway arches.
            new Lot(6,27,169,9,6,3), new Lot(26,14,-18,13,7,1),
            new Lot(36,32,168,11,8,3), new Lot(48,22,-18,10,7,2),
            new Lot(72,26,-36,9,6,2), new Lot(70,43,81,10,7,3),
            new Lot(55,49,-4,12,9,2), new Lot(42,47,-56,8,5,1),
            new Lot(14,58,195,11,6,2), new Lot(5,55,146,8,6,2),
            new Lot(13,41,-15,10,6,3)
        };

        // Non-contract addresses fill the lanes behind the shops.
        public const string LaundryName = "High Tide Laundry", LaundryCode = "schedule2_quaylaundry";
        public const string PuffsName = "Brynmore Puffs", PuffsCode = "schedule2_brynmorepuffs";
        public const string CornerName = "Kings Corner", CornerCode = "schedule2_kingscorner";
        public const int PuffsLot = 7, CornerLot = 4;
        public static Lot Laundry => Terraces[0];
        public static Lot Puffs => Terraces[PuffsLot];
        public static Lot Corner => Terraces[CornerLot];
        public static readonly Lot[] Terraces = {
            new Lot(-64,-50,15,6,8,1),
            new Lot(-54.546f,-55.376f,29,6,6,2),
            new Lot(-19.695f,-52.513f,5,6,7,2),
            new Lot(-12.847f,-55.604f,-14,6,7,2),
            new Lot(-90.712f,-25.143f,149,7,5,1),
            new Lot(3.362f,-73.903f,33,8,5,2),
            new Lot(28.303f,-68.939f,-29,7,7,1),
            new Lot(68.567f,-66.266f,-21,6,8,1),
            new Lot(80.787f,-10.410f,167,8,7,2),
            new Lot(91.500f,-11.598f,150,8,6,2),
            new Lot(-88.543f,7.721f,55,8,6,1),
            new Lot(-55.063f,69.682f,158,6,5,1),
            new Lot(38.572f,12.945f,11,5,6,2),
            new Lot(28,73.5f,180,6,5,1),
        };

        // After work the residents gather in pairs at the quay, the funfair,
        // on the ridge and by the freight yard instead of lining up at one wall.
        public static readonly Point[] Dusk = {
            (-54,-48),(-52,-50),(-70,-39),(-72,-40),(-86,-27),(-85,-25),(-15,-10),(-14,-8),(-32,-45),(-30,-44),
            (82,-37),(83,-35),(69,-52),(67,-53),(48,-51),(46,-50),(15,-74),(17,-73),(11,-49),(12,-51),
            (-61,53),(-62,55),(-71,38),(-71,35),(-56,62),(-54,63),(-35,21),(-37,22),(-30,51),(-31,49),
            (32,59),(34,60),(56,33),(58,34),(68,18),(65,19),(82,56),(83,54),(3,40),(1,38)
        };
    }
}
