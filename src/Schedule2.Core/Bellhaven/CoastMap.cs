using System;

namespace Schedule2.Core.Bellhaven
{
    public static partial class BellhavenPlan
    {
        // West of Hyland's original edge only the new road should be opaque.
        public const int CoastLeft = 146, CoastBottom = -209;
        public const int CoastWidth = 428 * PixelsPerMetre, CoastHeight = 410 * PixelsPerMetre;
        public static readonly Point TunnelLabel = (-161, -23);
        public static readonly Point[] WardLabels = { (-56, -99), (56, -99), (-56, 102), (56, 102) };
        public const float WardLabelWidth = 54, WardLabelHeight = 13, TownLabelZ = 120;

        private static void DrawWater(MapCanvas map)
        {
            // Leave the names and contact hints on uninterrupted deep water.
            var glints = new Random(161);
            for (int j = 0; j < 320; j++)
            {
                float x = glints.Next(-116, 165), z = glints.Next(-147, 263);
                if (Math.Abs(x) < 93 && (Math.Abs(z-TownLabelZ) < 9 ||
                    Math.Abs(z-WardLabels[0].z) < 10 || Math.Abs(z-WardLabels[2].z) < 10)) continue;
                map.Line((x, z), (x+2+j%4, z), .45f, Ink.Ripple);
                if (j % 3 == 0) map.Line((x+3, z-1.43f), (x+5.5f, z-1.43f), .45f, Ink.Ripple);
            }
            foreach (var (width, ink) in new[] { (19f, Ink.Sound), (9f, Ink.Shoal), (3.3f, Ink.Foam) })
            foreach (var bank in new[] { NorthBank, SouthBank })
                for (int i = 0; i < bank.Length; i++)
                    map.Line(bank[i], bank[(i+1)%bank.Length], width, ink);

            for (int s = -1; s <= 1; s += 2)
            {
                map.Line((40*s, TownLabelZ), (74*s, TownLabelZ), .52f, Ink.Shoal);
                map.Disc((40*s, TownLabelZ), 1.09f, Ink.Foam);
            }

            void Pier(Point p, Point axis, int length)
            {
                map.Line(p, p+axis*length, 3.3f, Ink.Seawall, false);
                map.Line(p, p+axis*length, 2.2f, Ink.Timber, false);
                for (int j = 2; j < length; j += 3)
                    map.Box(p + axis*j, axis, 2.2f, .41f, Ink.Paving);
            }
            Pier((-80, -46), (-.105f, -.995f), 16);
            Pier((-87, -49), (-.407f, -.914f), 13);
            Pier((105.5f, -40), (.966f, -.259f), 12);
            foreach (var (x, z, yaw) in new[] { (-76,-58,192), (-84,-55,205), (-95,-64,233), (-57,-1,85),
                         (27,-6,273), (100,-69,-47), (-47,-76,84), (-31,-76,119) })
            {
                float a = yaw * MathF.PI/180;
                Point heading = (MathF.Sin(a), MathF.Cos(a)), p = (x, z);
                map.Line(p-heading*2.2f, p+heading*2.2f, 2.68f, Ink.Foam);
                map.Box(p, heading, 1.49f, 3.75f, Ink.Rail);
                map.Box(p+heading*.83f, heading, 1.56f, 1.47f, Ink.Porcelain);
            }
        }

        private static void DrawHeadland(Ink[] pixels)
        {
            const float edge = 10.49f + 1024/Scale;
            for (int row = 0; row < CoastHeight; row++)
            {
                float z = CoastBottom + (row+.5f)/PixelsPerMetre;
                float swell = .5f + .31f*MathF.Sin(z*.163f) + .19f*MathF.Cos(z*.33f);
                float shelf = Math.Clamp((Math.Abs(z-QuayZ)-6)/14, 0, 1);
                float toe = Ridge + 3.7f + shelf * (1.1f + 5.6f*swell + .49f*MathF.Sin(z*.72f));
                float high = Ridge - 21 + 10*MathF.Sin(z*.054f) + 4*MathF.Cos(z*.19f);
                float low = high - 21 - 8*MathF.Sin(z*.121f);

                int start = row * CoastWidth;
                void Band(float east, Ink paint)
                {
                    int end = row * CoastWidth + (int)MathF.Round((east-CoastLeft) * PixelsPerMetre);
                    Array.Fill(pixels, paint, start, end-start);
                    start = end;
                }
                Band(edge-.5f, Ink.Clear);
                Band(low, Ink.Hill);
                Band(high, Ink.Upland);
                Band(toe-6-4*swell, Ink.Forest);
                Band(toe-2-1.7f*swell, Ink.Ridge);
                Band(toe, Ink.Rock);
                Band(toe+1, Ink.Seawall);
                Band(toe+1.73f, Ink.Foam);
                Band(toe+4, Ink.Shoal);
            }
        }

        private static void DrawTunnel(Ink[] pixels)
        {
            for (int col = 0; col < CoastWidth; col++)
            {
                float x = CoastLeft + (col+.5f)/PixelsPerMetre;
                if (x < RoadStart || x > QuayX) continue;
                float z = RoadZ(x);
                bool dashed = x >= Portal && x < BridgeStart && (int)(x-Portal)%8 < 5;
                bool arch = Math.Abs(x-Portal) < .93f || Math.Abs(x-BridgeStart) < .93f;
                int centre = (int)((z-CoastBottom)*PixelsPerMetre);
                for (int row = centre-5*PixelsPerMetre; row <= centre+5*PixelsPerMetre; row++)
                {
                    float offset = Math.Abs(CoastBottom + (row+.5f)/PixelsPerMetre - z);
                    if (offset > RoadHalfWidth) continue;
                    pixels[row*CoastWidth+col] = arch && offset >= 1.76f ? Ink.Badge :
                        offset > LaneEdge ? Ink.Kerb : dashed && offset < .9f ? Ink.Landmark : Ink.Avenue;
                }
            }
        }

        public static Ink[] DrawCoast(bool businessesOpen = true)
        {
            var coast = new MapCanvas(CoastWidth, CoastHeight, CoastLeft-(int)X, CoastBottom-(int)Z);
            DrawWater(coast);
            DrawHeadland(coast.Pixels);
            var town = DrawAtlas(businessesOpen);
            const int left = ((int)X - CoastLeft)*PixelsPerMetre - AtlasWidth/2;
            const int bottom = ((int)Z - CoastBottom)*PixelsPerMetre - AtlasHeight/2;
            for (int row = 0; row < AtlasHeight; row++)
            for (int col = 0; col < AtlasWidth; col++)
            {
                var ink = town[row*AtlasWidth+col];
                if (ink != Ink.Water) coast.Pixels[(bottom+row)*CoastWidth + left+col] = ink;
            }
            DrawTunnel(coast.Pixels);
            Point sign = (17.5f, 0);
            coast.Line(TunnelLabel-sign, TunnelLabel+sign, 7, Ink.Badge);

            // Tie each live caption to its own shore, clear of the native pins.
            for (int i = 0; i < WardLabels.Length; i++)
            {
                var mark = WardLabels[i];
                float z = mark.z - Math.Sign(mark.z)*(WardLabelHeight/2 + .9f);
                Point foot = (mark.x, i == 0 ? -74 : i == 1 ? -83 : 84);
                Ink paint = (Ink)((int)Ink.Quay + i);
                coast.Line((mark.x-12, z), (mark.x+12, z), .72f, paint);
                coast.Line((mark.x, z), foot, .62f, paint);
                coast.Disc(foot, 1.27f, paint);
            }
            return coast.Pixels;
        }
    }
}
