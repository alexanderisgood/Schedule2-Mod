using System;
using System.Collections.Generic;
using Point = System.Numerics.Vector3;

namespace Schedule2.Products
{
    internal sealed partial class HybridArt
    {
        // Draw in millimetres, Y up, with the front towards -Z. The high bit
        // above RGB marks the few swatches that light up in dark interiors.
        private const int Glow = 1 << 24;
        private const int Gold = 0xffc84b, Ice = Glow | 0xafffff, Lemon = Glow | 0xfff4a0;

        private sealed partial class Geometry
        {
            private const float Turn = 2 * MathF.PI;
            private static readonly Point Up = Point.UnitY;
            internal readonly List<Point> Points = new();
            internal readonly List<int> Paint = new();
            internal float Height, Diameter;

            internal void Center()
            {
                Point min = Points[0], max = min;
                foreach (var point in Points)
                {
                    min = Point.Min(min, point);
                    max = Point.Max(max, point);
                }
                Point center = (min + max) * .5f;
                Height = (max.Y - min.Y) * .001f;
                for (int i = 0; i < Points.Count; i++)
                {
                    var offset = (Points[i] - center) * .001f;
                    Diameter = Math.Max(Diameter, offset.Length() * 2);
                    Points[i] = offset + Up * (Height * .5f);
                }
            }

            private void Face(Point a, Point b, Point c, int ink)
            {
                Points.Add(a);
                Points.Add(b);
                Points.Add(c);
                Paint.Add(ink);
            }

            private static Point Ray(float angle) => new(MathF.Cos(angle), 0, -MathF.Sin(angle));

            private void Profile(Point origin, int sides, params (float y, float radius, int ink)[] rings)
            {
                for (int i = 0; i < sides; i++)
                {
                    Point u = Ray(Turn * i / sides), v = Ray(Turn * ((i + 1) % sides) / sides);
                    Point a = origin + Up * rings[0].y, b = a;
                    for (int j = 1; j < rings.Length; j++)
                    {
                        var (y, radius, ink) = rings[j];
                        Point center = origin + Up * y;
                        Point c = center + v * radius, d = center + u * radius;
                        if (rings[j - 1].radius > 0) Face(a, b, c, ink);
                        if (radius > 0) Face(c, d, a, ink);
                        a = d;
                        b = c;
                    }
                }
            }

            // A raised, faceted star. Its two axes follow the surface slope.
            private void Star(Point at, Point u, Point v, int ink, int tips = 4)
            {
                Point normal = Point.Normalize(Point.Cross(u, v));
                Point Corner(int i)
                {
                    float angle = i * MathF.PI / tips + MathF.PI / 2;
                    return at + (u * MathF.Cos(angle) + v * MathF.Sin(angle)) * (i % 2 == 0 ? 1 : .38f);
                }
                for (int i = 0; i < 2 * tips; i++)
                {
                    Point a = Corner(i), b = Corner(i + 1);
                    Face(at + normal * 1.4f, a, b, ink);
                    Face(at - normal * 2, b, a, ink);
                }
            }

            internal void Bud(int leaf, int vein, int low, int mid, int high, int tip,
                bool mirror = false, bool crown = false)
            {
                // Two staggered whorls of individual florets around a tapered core.
                Profile(Point.Zero, 7, (0, 0, leaf), (0, 6, leaf), (12, 14, low),
                    (29, 11, mid), (40, 9, high), (48, 0, tip));
                for (int i = 0; i < 6; i++)
                {
                    var ray = Ray((i + .5f) * Turn / 6);
                    Profile(ray * 11, 5, (3, 0, low), (8, 8, low), (15, 10, low),
                        (21, 7, mid), (25 + i % 3, 0, high));
                    if (mirror)
                        Star(ray * 20 + Up * 15, Point.Cross(Up, ray) * 4, Up * 5, Ice);

                    // Folded green blades, each with a contrasting raised midrib.
                    var direction = Ray(i * Turn / 6);
                    var edge = direction * 19 + Up * 5;
                    var side = Point.Cross(Up, direction) * 6;
                    var peak = direction * 26 + Up * (14 + i % 3 * 3);
                    var ridge = edge + Up * 4;
                    Face(Point.Zero, edge - side, ridge, leaf);
                    Face(edge - side, peak, ridge, leaf);
                    Face(Point.Zero, ridge, edge + side, vein);
                    Face(ridge, peak, edge + side, vein);
                    Face(Point.Zero, peak, edge - side, leaf);
                    Face(Point.Zero, edge + side, peak, leaf);
                }
                for (int i = 0; i < 5; i++)
                {
                    var ray = Ray((i + .13f) * Turn / 5);
                    Profile(ray * 9, 5, (15, 0, mid), (23, 8, mid), (30, 8, high),
                        (35, 6, high), (40 + i % 3, 0, tip));
                    if (mirror || crown)
                        Star(ray * 16 + Up * 30, Point.Cross(Up, ray) * 3.5f, Up * 5, crown ? Lemon : Ice);
                }
                if (!crown) return;
                for (int i = -1; i <= 1; i++)
                    Profile(new Point(i * 10, 0, -4), 4, (31, 0, vein), (39, 5, Gold),
                        (43, 4, Lemon), (56 - Math.Abs(i) * 7, 0, Ice));
            }

            internal void Mushrooms(bool night)
            {
                Mushroom(-5, 2, -.25f, 1);
                Mushroom(5, -5, .34f, .69f);

                void Mushroom(float x, float z, float angle, float size)
                {
                    int start = Points.Count;
                    int cap = night ? 0x382478 : 0xc52e79;
                    int crown = night ? 0x6257cd : 0xff7083;
                    int gills = night ? Gold : 0x8fe6cd;
                    Profile(Point.Zero, 10, (0, 0, cap), (0, 5, 0xde997d), (6, 7, 0xf9d1aa),
                        (17, 4, 0xffe3bf), (23, 6, 0xf8bc88), (22, 13, gills), (24, 17, gills),
                        (28, 16, cap), (37, 9, crown), (40, 4, crown), (41, 0, crown));
                    for (int i = 0; i < 6; i++)
                    {
                        var ray = Ray((i + .5f) * Turn / 6);
                        float r = i % 2 == 0 ? 2.4f : 4.4f;
                        Star(ray * 12.7f + Up * 32.5f, Point.Cross(Up, ray) * r,
                            (Up * .8f - ray * .6f) * r, night ? Lemon : Ice, night ? 5 : 4);
                    }
                    if (night) Star(Up * 41, Point.UnitX * 7, -Point.UnitZ * 7, Lemon, 5);
                    float c = MathF.Cos(angle), s = MathF.Sin(angle);
                    for (int i = start; i < Points.Count; i++)
                    {
                        var p = Points[i] * size;
                        float y = p.Y == 0 ? 0 : p.Y * c - p.X * s;
                        Points[i] = new Point(x + p.X * c + p.Y * s, y, z + p.Z);
                    }
                }
            }

            internal void Heartbeat()
            {
                Profile(Point.Zero, 14, (0, 0, 0), (0, 25, 0xb22d59), (4, 31, 0xe63969),
                    (13, 31, 0xf95979), (17, 27, 0xffa7ab), (17, 0, 0xff7b92));
                // A bevelled heart impression with a cream lip and recessed red centre.
                (int x, int z)[] path = { (0, 8), (5, 13), (12, 14), (17, 10), (18, 3),
                    (14, -4), (0, -17), (-14, -4), (-18, 3), (-17, 10), (-12, 14), (-5, 13) };
                for (int i = 0; i < path.Length; i++)
                {
                    var p = path[i];
                    var q = path[(i + 1) % path.Length];
                    Point a = new(p.x, 0, p.z), b = new(q.x, 0, q.z);
                    Point c = b * .8f + Up * 19, d = a * .8f + Up * 19;
                    Face(a + Up * 17, b + Up * 17, c, 0xffedcc);
                    Face(c, d, a + Up * 17, 0xffedcc);
                    Face(Up * 17.3f, d, c, 0xbd133f);
                }
            }

            internal void Kaleidoscope()
            {
                Profile(Point.Zero, 8, (0, 0, 0), (0, 27, 0x3d2069), (4, 32, 0x613c9c),
                    (12, 32, 0x24bad7), (16, 29, Gold), (16, 0, 0x482b84));
                int[] prism = { 0xfa4367, 0xff9840, 0xffdd60, 0x3cf1ad, 0x38d8ea, 0x6676fa, 0xbd65fc, 0xff61ad };
                for (int i = 0; i < 8; i++)
                {
                    Point tip = Ray(i * Turn / 8) * 28 + Up * 16.2f;
                    Point left = Ray((i - .5f) * Turn / 8) * 15 + Up * 16.2f;
                    Point right = Ray((i + .5f) * Turn / 8) * 15 + Up * 16.2f;
                    Point center = Up * 20;
                    Face(center, left, tip, prism[i]);
                    Face(center, tip, right, prism[(i + 2) % 8]);
                }
                Star(Up * 20, Point.UnitX * 9, -Point.UnitZ * 9, Lemon);
            }

            internal void Pulsewave()
            {
                Profile(Point.Zero, 6, (0, 0, 0), (0, 26, 0x142447), (4, 32, 0x2e55bd),
                    (8, 32, 0x693bc7), (11, 32, Glow | 0xff4fb8), (14, 32, 0x693bc7),
                    (18, 28, Ice), (18, 0, 0x212563));
                (int x, int z)[] wave = { (-22, 0), (-13, 0), (-9, 7), (-4, -8),
                    (2, 14), (8, -6), (13, 0), (22, 0) };
                for (int i = 1; i < wave.Length; i++)
                {
                    var p = wave[i - 1];
                    var q = wave[i];
                    Point a = new(p.x, 18.4f, p.z - 2.6f), b = new(q.x, 18.4f, q.z - 2.6f);
                    var offset = Point.UnitZ * 5.2f;
                    Face(a, a + offset, b + offset, Glow | 0x3ffadb);
                    Face(a, b + offset, b, Glow | 0x3ffadb);
                }
            }
        }
    }
}
