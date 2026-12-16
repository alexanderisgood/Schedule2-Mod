using System;

namespace Schedule2.Core.Bellhaven
{
    public static partial class BellhavenPlan
    {
        // The phone uploads one static sheet. Live names and POIs stay on top.
        // Coordinates on both the town and coast sheets are metres from (X,Z).
        public const int PixelsPerMetre = 3;
        public const int AtlasWidth = 228 * PixelsPerMetre, AtlasHeight = 188 * PixelsPerMetre;
        public enum Ink : byte
        {
            Water, Quay, Mile, Orchard, Works, Avenue, Lane, Trail, Rail, Roof, Landmark, Market, Clear, Hill, Ridge,
            Sound, Shoal, Foam, Ripple, Upland, Forest, Rock, Seawall, Garden, Tree, Leaf, Blossom,
            Kerb, Paving, Timber, Iron, Shadow, Eave, Porcelain, Badge
        }

        public static bool OnBank(Point p, Point[] ring)
        {
            bool inside = false;
            Point a = ring[ring.Length-1];
            foreach (Point b in ring)
            {
                if ((a.z > p.z) != (b.z > p.z) && p.x < a.x + (p.z-a.z)*(b.x-a.x)/(b.z-a.z))
                    inside = !inside;
                a = b;
            }
            return inside;
        }

        public static int AtlasIndex(Point p)
        {
            int col = (int)MathF.Floor(p.x * PixelsPerMetre + AtlasWidth * .5f);
            int row = (int)MathF.Floor(p.z * PixelsPerMetre + AtlasHeight * .5f);
            return col < 0 || row < 0 || col >= AtlasWidth || row >= AtlasHeight ? -1 : row * AtlasWidth + col;
        }

        // Test pixel centres against each segment once. Round caps join curves
        // without gaps. Square ends give buildings and bridge decks exact corners.
        private sealed class MapCanvas
        {
            private readonly int _width, _height, _left, _bottom;
            public readonly Ink[] Pixels;

            public MapCanvas(int width, int height, int left, int bottom)
            {
                (_width, _height, _left, _bottom) = (width, height, left, bottom);
                Pixels = new Ink[width * height];
            }

            public void Line(Point a, Point b, float width, Ink paint, bool round = true)
            {
                float r = width * .5f;
                int x0 = Math.Max(0, (int)((Math.Min(a.x, b.x) - r - _left) * PixelsPerMetre));
                int z0 = Math.Max(0, (int)((Math.Min(a.z, b.z) - r - _bottom) * PixelsPerMetre));
                int x1 = Math.Min(_width-1, (int)((Math.Max(a.x, b.x) + r - _left) * PixelsPerMetre));
                int z1 = Math.Min(_height-1, (int)((Math.Max(a.z, b.z) + r - _bottom) * PixelsPerMetre));
                Point v = b - a;
                float inv = 1 / Math.Max(.0001f, v.x*v.x + v.z*v.z);
                for (int row = z0; row <= z1; row++)
                {
                    float z = (row + .5f) / PixelsPerMetre + _bottom - a.z;
                    for (int col = x0; col <= x1; col++)
                    {
                        float x = (col + .5f) / PixelsPerMetre + _left - a.x;
                        float t = (x*v.x + z*v.z) * inv;
                        if (!round && (t < 0 || t > 1)) continue;
                        t = Math.Clamp(t, 0, 1);
                        float dx = x - v.x*t, dz = z - v.z*t;
                        if (dx*dx + dz*dz <= r*r) Pixels[row*_width+col] = paint;
                    }
                }
            }

            public void Disc(Point p, float radius, Ink paint) => Line(p, p, 2*radius, paint);

            public void Box(Point centre, Point facing, float width, float depth, Ink paint)
            {
                Point end = facing * (depth * .5f);
                Line(centre-end, centre+end, width, paint, false);
            }
        }

        private static void DrawBank(MapCanvas map, Point[] bank)
        {
            var cuts = new float[bank.Length];
            for (int row = 0; row < AtlasHeight; row++)
            {
                float z = (row + .5f - AtlasHeight*.5f) / PixelsPerMetre;
                int n = 0;
                Point a = bank[bank.Length-1];
                foreach (var b in bank)
                {
                    if ((a.z > z) != (b.z > z)) cuts[n++] = a.x + (z-a.z)*(b.x-a.x)/(b.z-a.z);
                    a = b;
                }
                Array.Sort(cuts, 0, n);
                for (int k = 1; k < n; k += 2)
                {
                    int first = (int)MathF.Ceiling(cuts[k-1] * PixelsPerMetre + AtlasWidth*.5f - .5f);
                    int end = (int)MathF.Ceiling(cuts[k] * PixelsPerMetre + AtlasWidth*.5f - .5f);
                    for (int i = first; i < end; i++)
                    {
                        float x = (i + .5f - AtlasWidth*.5f) / PixelsPerMetre;
                        map.Pixels[row*AtlasWidth+i] = (Ink)((int)Ink.Quay + Zone(X+x, Z+z));
                    }
                }
            }
            for (int i = 0; i < bank.Length; i++)
                map.Line(bank[i], bank[(i+1) % bank.Length], 1.65f, Ink.Seawall);
        }

        private static void DrawTrees(MapCanvas map)
        {
            for (int ward = 0; ward < Groves.Length; ward++)
            {
                int i = ward * 104;
                foreach (var p in Groves[ward])
                {
                    i++;
                    bool blossom = ward == 2 && i%5 == 1 && i%4 != 0 && p.x >= -87;
                    float r = (ward == 2 ? 1.72f : 1.24f) + (i*7 % 11) * .052f;
                    map.Disc(p + new Point(.28f, -.52f), r, Ink.Forest);
                    map.Disc(p, r * .9f, blossom ? Ink.Blossom : Ink.Tree);
                    if (!blossom) map.Disc(p + new Point(-.34f, .44f), r * .62f, Ink.Leaf);
                }
            }
        }

        private static void DrawRoads(MapCanvas map)
        {
            // Case the entire network first so the outlines stop at junctions.
            foreach (var street in Streets)
                if (street.Kind != Way.Rail) Stroke(street, street.Width + 1.55f, Ink.Kerb);
            foreach (var kind in new[] { Way.Trail, Way.Lane, Way.Avenue })
            foreach (var street in Streets)
                if (street.Kind == kind)
                    Stroke(street, street.Width, kind == Way.Avenue ? Ink.Avenue : kind == Way.Lane ? Ink.Lane : Ink.Trail);

            void Stroke(Street street, float width, Ink ink)
            {
                for (int j = 1; j < street.Path.Length; j++)
                    map.Line(street.Path[j-1], street.Path[j], width, ink);
            }

            foreach (var track in Streets)
            {
                if (track.Kind != Way.Rail) continue;
                Stroke(track, track.Width, Ink.Rail);
                float distance = 0;
                for (int j = 1; j < track.Path.Length; j++)
                {
                    Point a = track.Path[j-1], v = track.Path[j]-a;
                    float length = v.Length;
                    for (; distance < length; distance += 3.4f)
                        map.Box(a + v.Unit * distance, v.Unit, 1.28f, 1.92f, Ink.Paving);
                    distance -= length;
                }
            }

            for (int i=0; i<FreightStops.Length; i++)
            {
                var (centre, forward) = FreightCar(i);
                map.Box(centre,forward,3.35f,8.5f,Ink.Eave);
                map.Box(centre,forward,2.35f,7.2f,i%3==0 ? Ink.Timber : Ink.Paving);
            }
            foreach (var (road, station) in Crosswalks)
            {
                var path = Streets[road].Path;
                Point p = path[station], along = (path[station+1] - path[station-1]).Unit;
                for (int j = -2; j <= 2; j++)
                    map.Box(p + along.Right * (j * 1.08f), along, .58f, 1.9f, Ink.Landmark);
            }

            foreach (var (x, south, north, width) in Bridges)
            {
                map.Line((x, south), (x, north), width, Ink.Avenue, false);
                Ink trim = x < -15 ? Ink.Timber : x > 0 ? Ink.Iron : Ink.Quay;
                for (int s = -1; s <= 1; s += 2)
                {
                    float u = x + s * (width * .5f - .27f);
                    map.Line((u, south), (u, north), 1.68f, Ink.Seawall);
                    map.Line((u, south), (u, north), .94f, trim);
                    map.Disc((u, south), 1.16f, Ink.Porcelain);
                    map.Disc((u, north), 1.16f, Ink.Porcelain);
                }
            }

            map.Disc(ClockSquare, 10.6f, Ink.Lane);
            map.Disc(ClockSquare, 9.72f, Ink.Avenue);
            map.Disc(ClockSquare, 8.1f, Ink.Paving);
        }

        private static void DrawBuildings(MapCanvas map, Lot[] lots)
        {
            foreach (var lot in lots)
            {
                var p = lot.Position(0, -lot.Depth/2);
                float reach = .62f + .24f * lot.Floors;
                map.Box(p + new Point(reach*.6f, -reach), lot.Facing, lot.Width, lot.Depth, Ink.Shadow);
                map.Box(p, lot.Facing, lot.Width, lot.Depth, Ink.Eave);
                map.Box(p, lot.Facing, lot.Width-.97f, lot.Depth-.97f, Ink.Roof);
                map.Box(lot.Front, lot.Facing, 2.2f, .92f, Ink.Porcelain);
            }
        }

        public static Ink[] DrawAtlas(bool businessesOpen = true)
        {
            var map = new MapCanvas(AtlasWidth, AtlasHeight, -AtlasWidth/(2*PixelsPerMetre), -AtlasHeight/(2*PixelsPerMetre));
            DrawBank(map, NorthBank);
            DrawBank(map, SouthBank);
            map.Line((-61, 48), (-37, 48), 42, Ink.Garden);
            map.Disc((-30, 24), 9, Ink.Garden);
            for (int j = 0; j < 4; j++)
            {
                Point row = (-64+j*1.5f, 20+j*2.62f);
                map.Line(row, row + new Point(19-j, 1.26f), 1.32f, Ink.Leaf);
            }
            DrawTrees(map);
            DrawRoads(map);
            DrawBuildings(map, Addresses);
            DrawBuildings(map, Terraces);
            DrawLandmarks(map,businessesOpen);
            return map.Pixels;
        }
    }
}
