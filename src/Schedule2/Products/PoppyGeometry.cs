using System;
using System.Collections.Generic;
using System.Numerics;
using Schedule2.Core.Clinic;

namespace Schedule2.Products
{
    // Coordinates are in metres from the surface of the soil. Each face has a single palette swatch.
    internal sealed class PoppyGeometry
    {
        internal enum Paint { Stem, Leaf, Vein, Calyx, Petal, Rim, Ink, Pollen }
        internal enum Stage { Rosette, Bud, Flower, HarvestHead }
        internal readonly List<(Vector3 Point, Paint Color)> Corners = new();
        private static readonly Vector3 Up = Vector3.UnitY;
        private static readonly float[] LeafWidths = { 0, .15f, .095f, .23f, .126f, .21f, .08f, .14f, 0 };
        private const float Turn = 2 * MathF.PI;

        internal PoppyGeometry(PoppySeed seed, Stage stage)
        {
            if (stage == Stage.HarvestHead)
            {
                Flower(Vector3.Zero, Up, 0);
                return;
            }

            bool early = seed == PoppySeed.Earlybird;
            bool tall = seed == PoppySeed.Longbloom;
            float height = early ? .57f : tall ? .78f : .68f;
            float phase = (int)seed * 1.04f;
            Vector3 foot = Up * .025f;
            for (int i = 0; i < 8; i++)
                Leaf(foot, phase + i * 2.40f, .22f - .011f * i, .32f + i * .12f);
            if (stage == Stage.Rosette)
            {
                Profile(Vector3.UnitX, (Vector3.Zero, .012f, Paint.Stem), (foot, .011f, Paint.Stem));
                return;
            }

            Vector3 fork = Up * height * .44f + Radial(phase) * .026f;
            Profile(Vector3.UnitX, (Vector3.Zero, .012f, Paint.Stem), (foot, .011f, Paint.Stem),
                (fork, .008f, Paint.Stem));
            for (int i = 0; i < 4; i++)
                Leaf(Vector3.Lerp(foot, fork, .34f + i * .21f), phase + i * 2.4f, .185f - i * .013f, .86f);

            int branches = tall ? 4 : 3;
            for (int i = 0; i < branches; i++)
            {
                Vector3 outwards = Radial(phase + i * Turn / branches);
                Vector3 shoulder = fork + outwards * (.042f + i * .017f) + Up * (.17f - i * .022f);
                Vector3 tip = outwards * (.09f + i * .026f) + Up * height * (1 - i * .117f);
                Profile(Vector3.Cross(Up, outwards), (fork - Up * .008f, .007f, Paint.Stem),
                    (shoulder, .0055f, Paint.Stem), (tip + Up * .003f, .004f, Paint.Stem));
                Leaf(shoulder, phase + i * Turn / branches + .75f, .116f, .66f);

                if (stage == Stage.Bud || i == branches - 1 && early)
                    Bud(tip, outwards);
                else if (i == branches - 1)
                    Capsule(tip, Up);
                else
                    Flower(tip, Vector3.Normalize(Up + outwards * (.65f + i * .38f)), i * 1.4f + phase);
            }
        }

        private static Vector3 Radial(float angle) => new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));

        private void Leaf(Vector3 start, float angle, float length, float lift)
        {
            Vector3 forward = Radial(angle);
            Vector3 across = Vector3.Cross(Up, forward);
            float curl = .09f * MathF.Sin(angle * 3);
            // Alternating broad lobes and notches meet along a raised, curved midrib.
            Vector3 center = start;
            Vector3 left = start;
            Vector3 right = start;
            for (int i = 1; i < LeafWidths.Length; i++)
            {
                float t = i / (float)(LeafWidths.Length - 1);
                Vector3 next = start + length * (forward * t + Up * (lift * t + .16f * MathF.Sin(t * MathF.PI))
                    + across * (curl * t * t));
                float width = LeafWidths[i] * length;
                Vector3 edge = next - Up * width * .34f - forward * width * .31f;
                Vector3 a = edge + across * width;
                Vector3 b = edge - across * width;
                Sheet(center, left, a, next, Paint.Leaf);
                Sheet(right, center, next, b, Paint.Vein);
                center = next;
                left = a;
                right = b;
            }
        }

        private void Bud(Vector3 tip, Vector3 direction)
        {
            Vector3 bend = tip + direction * .033f + Up * .022f;
            Vector3 neck = tip + direction * .062f + Up * .011f;
            Vector3 axis = Vector3.Normalize(direction * .35f - Up);
            Profile(Vector3.Cross(Up, direction), (tip, .004f, Paint.Stem), (bend, .004f, Paint.Stem),
                (neck, .007f, Paint.Stem), (neck + axis * .031f, .025f, Paint.Calyx),
                (neck + axis * .067f, 0, Paint.Leaf));
        }

        private void Capsule(Vector3 tip, Vector3 axis)
        {
            Profile(Vector3.UnitX, (tip, .008f, Paint.Stem), (tip + axis * .034f, .034f, Paint.Leaf),
                (tip + axis * .064f, .022f, Paint.Calyx), (tip + axis * .072f, .032f, Paint.Vein),
                (tip + axis * .079f, 0, Paint.Calyx));
        }

        private void Flower(Vector3 tip, Vector3 axis, float rotation)
        {
            Vector3 u = Vector3.Normalize(Vector3.Cross(axis, Vector3.UnitX));
            Vector3 v = Vector3.Cross(axis, u);
            // Four broad, overlapping lobes and a dark eye match the packet artwork.
            for (int petal = 0; petal < 4; petal++)
            {
                int layer = petal % 2;
                Vector3 root = tip + axis * (.005f + layer * .005f);
                Vector3 lastInner = default, lastFold = default, lastRim = default;
                for (int i = 0; i <= 4; i++)
                {
                    float s = (i - 2) / 2f;
                    float angle = rotation + petal * Turn / 4 + s * .94f;
                    Vector3 ray = u * MathF.Cos(angle) + v * MathF.Sin(angle);
                    Vector3 inner = root + ray * (.036f - .006f * s * s) + axis * .009f;
                    Vector3 fold = root + ray * (.068f - .010f * s * s) + axis * (.020f + .006f * (i % 2));
                    Vector3 rim = root + ray * (.108f - s * s * .043f) +
                        axis * (.058f + .009f * (i % 2) + .007f * s + .011f * layer - .012f * s * s);
                    if (i != 0)
                    {
                        TwoSided(root, lastInner, inner, Paint.Ink);
                        Sheet(lastInner, lastFold, fold, inner, Paint.Petal);
                        Sheet(lastFold, lastRim, rim, fold, i == 2 + layer ? Paint.Rim : Paint.Petal);
                    }
                    lastInner = inner;
                    lastFold = fold;
                    lastRim = rim;
                }
            }
            Profile(Vector3.UnitX, (tip, .011f, Paint.Stem), (tip + axis * .009f, .024f, Paint.Calyx),
                (tip + axis * .027f, .021f, Paint.Ink), (tip + axis * .035f, .014f, Paint.Pollen),
                (tip + axis * .039f, 0, Paint.Pollen));
        }

        // Adjacent segments share a ring at each bend. Separately oriented tubes
        // left holes at the bud necks and at the base of a detached flower.
        private void Profile(Vector3 guide, params (Vector3 Center, float Radius, Paint Color)[] points)
        {
            const int sides = 6;
            var previous = new Vector3[sides];
            var ring = new Vector3[sides];
            for (int i = 0; i < points.Length; i++)
            {
                var (center, radius, color) = points[i];
                var before = points[Math.Max(0, i - 1)].Center;
                var after = points[Math.Min(i + 1, points.Length - 1)].Center;
                Vector3 axis = Vector3.Normalize(after - before);
                Vector3 u = Vector3.Normalize(Vector3.Cross(axis, guide));
                Vector3 v = Vector3.Cross(axis, u);
                for (int j = 0; j < sides; j++)
                {
                    float angle = j * Turn / sides;
                    ring[j] = center + (u * MathF.Cos(angle) + v * MathF.Sin(angle)) * radius;
                }
                for (int j = 0; j < sides; j++)
                {
                    int k = (j + 1) % sides;
                    if (i == 0)
                    {
                        Face(center, ring[k], ring[j], color);
                        continue;
                    }
                    Face(previous[j], previous[k], ring[k], color);
                    if (radius == 0) continue;
                    Face(previous[j], ring[k], ring[j], color);
                    if (i == points.Length - 1) Face(center, ring[j], ring[k], color);
                }
                (previous, ring) = (ring, previous);
            }
        }

        private void Sheet(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Paint paint)
        {
            TwoSided(a, b, c, paint);
            TwoSided(a, c, d, paint);
        }

        private void TwoSided(Vector3 a, Vector3 b, Vector3 c, Paint paint)
        {
            if (a == b || b == c || c == a) return; // Pointed leaf ends.
            Face(a, b, c, paint);
            Face(a, c, b, paint);
        }

        private void Face(Vector3 a, Vector3 b, Vector3 c, Paint paint)
        {
            Corners.Add((a, paint));
            Corners.Add((b, paint));
            Corners.Add((c, paint));
        }
    }
}
