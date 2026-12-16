using System;

namespace Schedule2.Core.Bellhaven
{
    public static partial class BellhavenPlan
    {
        // Small, fixed pictograms help orient the player without competing with
        // the game's selectable pins. Keep them on the same sheet as the roads.
        private static void DrawLandmarks(MapCanvas map, bool businessesOpen)
        {
            Point centre = default;
            void Badge(Point at)
            {
                centre = at;
                map.Disc(at + new Point(.4f, -.95f), 5.36f, Ink.Shadow);
                map.Disc(at, 5.36f, Ink.Porcelain);
                map.Disc(at, 4.72f, Ink.Badge);
            }
            void Bar(Point a, Point b, float w = .82f, Ink ink = Ink.Landmark) =>
                map.Line(centre+a, centre+b, w, ink, false);
            void Dot(Point p, float r, Ink ink = Ink.Landmark) => map.Disc(centre+p, r, ink);

            Badge(Corner.Position(0,-Corner.Depth/2));
            Bar((-2,-2.1f),(2,-2.1f),.8f);
            for (int s=-1;s<=1;s+=2)
            {
                Bar((2.21f*s,-.9f),(2.92f*s,1.66f),.84f);
                Bar((2.92f*s,1.66f),(1.18f*s,.28f));
                Bar((1.18f*s,.28f),(0,2.37f));
                Bar((0,-.68f),(2.1f*s,-.68f),1.13f);
            }
            if (businessesOpen)
            {
                Badge(Puffs.Position(0,-Puffs.Depth/2));
                Dot((-2.03f,-.54f),1.39f,Ink.Blossom);
                Dot((-.43f,.41f),2.24f,Ink.Blossom);
                Dot((1.87f,-.23f),1.67f,Ink.Blossom);
                Bar((-2,-1.41f),(2,-1.41f),.95f,Ink.Blossom);
                Dot((2.24f,2.18f),.55f,Ink.Porcelain);
            }

            Badge(ClockSquare);
            Dot((0, 0), 3.6f, Ink.Landmark);
            Bar((0, 0), (0, 2.8f), .84f, Ink.Badge);
            Bar((0, 0), (2.1f, -.8f), .84f, Ink.Badge);
            Dot((0, 0), .67f, Ink.Badge);
            Dot((0, 0), .28f);

            Badge((-97, -40));
            Bar((0, -3), (0, 1.1f), 2.46f, Ink.Porcelain);
            Bar((0, -2), (0, -.74f), 2.91f, Ink.Iron);
            Bar((-1.74f, -2.6f), (1.74f, -2.6f), 1.21f, Ink.Porcelain);
            Bar((-1.84f, .79f), (1.84f, .79f), .84f, Ink.Iron);
            Dot((0, 2.05f), .88f);
            Bar((-3.59f, 1.53f), (-1.58f, 2.03f), .65f);
            Bar((3.59f, 1.53f), (1.58f, 2.03f), .65f);
            Bar((-1.4f, 2.96f), (1.4f, 2.96f), .74f, Ink.Iron);

            Badge(Mill);
            Point blade = new Point(.82f, .57f).Unit;
            for (int i = 0; i < 4; i++)
            {
                Bar((0, 0), blade*3.81f, .63f, Ink.Porcelain);
                Bar(blade*1.67f + blade.Right*.42f, blade*3.72f + blade.Right*.42f, 1.43f, Ink.Porcelain);
                blade = blade.Right;
            }
            Dot((0, 0), 1.17f);

            Badge(Wheel);
            Dot((0, 0), 3.57f);
            Dot((0, 0), 2.86f, Ink.Badge);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * MathF.PI / 4;
                var v = new Point(MathF.Cos(angle), MathF.Sin(angle)) * 3.33f;
                Bar((0, 0), v, .47f, Ink.Porcelain);
                Dot(v, .82f, i%2 == 0 ? Ink.Blossom : Ink.Landmark);
            }
            Dot((0, 0), .95f);

            // The Shell bandstand and the crane above the freight siding.
            Badge((19, -80));
            Bar((-1.27f, -2), (-1.27f, 1.99f));
            Bar((-1.66f, 1.92f), (2.55f, 2.79f), 1.4f);
            Bar((2.31f, -1.11f), (2.31f, 2.82f));
            Dot((-2.11f, -2), 1.3f);
            Dot((1.47f, -1.11f), 1.3f);

            Badge((94, 27));
            Bar((-1.36f, -3.29f), (-1.36f, 3.36f), 1.16f);
            Bar((-3.5f, 1.44f), (3.5f, 1.44f), 1.03f);
            Bar((-1.49f, 3.12f), (2.98f, 1.41f), .56f);
            Bar((2.62f, 1.36f), (2.62f, -1.5f), .56f, Ink.Porcelain);
            Dot((2.62f, -1.61f), .79f, Ink.Porcelain);
            Bar((-2.82f, -3.07f), (.14f, -3.07f));

            // The warehouse roof and fish auction are wide enough to read
            // either side of the twin stacks and the market's fish sign.
            map.Box((43, 77), (-.122f, .993f), 21, 8, Ink.Shadow);
            map.Box((43, 77), (-.122f, .993f), 20, 7, Ink.Roof);
            Badge((43, 77));
            Bar((-3.13f, -1.32f), (3.13f, -1.32f), 2.8f);
            for (int s = 0; s < 2; s++)
            {
                float u = s*2.12f - 2.29f;
                Bar((u, -.4f), (u, 2.86f+s*.7f), 1.32f);
                Bar((u, 1.32f+s*.7f), (u, 2.07f+s*.7f), 1.32f, Ink.Porcelain);
            }
            Bar((.25f, -.1f), (2.68f, 1.41f), 1.3f);
            Bar((2.43f, -.39f), (2.43f, 1.2f), 1.37f);
            for (int i = -1; i <= 1; i++) Dot((i*1.84f, -1.36f), .53f, Ink.Badge);

            map.Box((-45, -66), (.052f, .999f), 13.5f, 6.1f, Ink.Roof);
            Badge((-45, -66));
            Dot((.39f, 0), 2.22f, Ink.Market);
            Bar((-3.42f, 1.81f), (-1.52f, -.2f), 1.19f, Ink.Market);
            Bar((-3.42f, -1.81f), (-1.52f, .2f), 1.19f, Ink.Market);
            Dot((1.21f, .44f), .54f, Ink.Badge);
        }
    }
}
