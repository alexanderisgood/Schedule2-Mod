using System;
using System.Collections.Generic;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Core.Bellhaven
{
    /// <summary>
    /// Cuts convex paving patches into a single visible surface. Higher layers
    /// win at junctions, then later paint wins within a layer. Work in XZ before
    /// folding the result over the hill, so each shared edge has the same grade.
    /// </summary>
    public sealed class PavingPlan<T>
    {
        private const float Epsilon = .00001f;
        private readonly List<Patch> _patches = new();
        private readonly Stack<List<Point>> _pool = new();

        private sealed class Patch
        {
            public readonly int Layer, Index;
            public readonly Point[] Ring;
            public readonly T Paint;
            public readonly bool CutOnly;
            public readonly float Left, Right, South, North;

            public Patch(T paint, int layer, int index, Point[] ring, bool cutOnly)
            {
                Paint = paint;
                Layer = layer;
                Index = index;
                Ring = ring;
                CutOnly = cutOnly;
                Left = Right = ring[0].x;
                North = South = ring[0].z;
                for (int i = 1; i < ring.Length; i++)
                {
                    Left = Math.Min(Left, ring[i].x);
                    Right = Math.Max(Right, ring[i].x);
                    South = Math.Min(South, ring[i].z);
                    North = Math.Max(North, ring[i].z);
                }
            }

            public bool Overlaps(Patch p) => p.Left < Right && p.Right > Left && p.South < North && p.North > South;
        }

        private static float Side(Point a, Point b, Point p) =>
            (b.x-a.x)*(p.z-a.z) - (b.z-a.z)*(p.x-a.x);

        public void Add(T paint, int layer, params Point[] ring) => Add(paint,layer,ring,false);

        // Cut the footprint of a group of adjacent patches from lower layers
        // in one operation. No extra ground is drawn below the final surface.
        public void Mask(int layer, params Point[] ring) => Add(default!,layer,ring,true);

        private void Add(T paint, int layer, Point[] ring, bool cutOnly)
        {
            if (ring.Length < 3) return;
            float area = 0;
            for (int i = 2; i < ring.Length; i++) area += Side(ring[0], ring[i-1], ring[i]);
            if (Math.Abs(area) < Epsilon) return;
            if (area < 0)
            {
                ring = (Point[])ring.Clone();
                Array.Reverse(ring);
            }
            _patches.Add(new Patch(paint, layer, _patches.Count, ring, cutOnly));
        }

        private List<Point> Rent() => _pool.Count == 0 ? new List<Point>(8) : _pool.Pop();
        private void GiveBack(List<Point> ring)
        {
            ring.Clear();
            _pool.Push(ring);
        }

        // Reject even touching neighbours before splitting. Extending the cut
        // lines of a disjoint patch would needlessly fragment the coastline.
        private static bool Separate(IReadOnlyList<Point> a, IReadOnlyList<Point> b)
        {
            Point last = a[a.Count-1];
            for (int i = 0; i < a.Count; i++)
            {
                Point next = a[i];
                var edge = next - last;
                float span = Math.Max(Math.Abs(edge.x), Math.Abs(edge.z));
                if (span < .0001f) continue;
                int j = 0;
                while (j < b.Count && Side(last, next, b[j]) <= Epsilon * span) j++;
                if (j == b.Count) return true;
                last = next;
            }
            return false;
        }

        private static bool Coincident(Point a,Point b) =>
            Math.Abs(a.x-b.x)<.00002f && Math.Abs(a.z-b.z)<.00002f;

        private static void Push(List<Point> ring,Point p)
        {
            if (ring.Count==0 || !Coincident(p,ring[ring.Count-1])) ring.Add(p);
        }

        // Consume one polygon and return just the convex pieces outside the
        // cutter. Only the interior needs to pass through the following edges.
        private void Subtract(List<Point> ring, Patch patch, List<List<Point>> result)
        {
            // Once a long shore triangle is split, most pieces miss the
            // remaining local detail. Test their bounds before clipping.
            int mask = 15;
            foreach (Point p in ring)
            {
                if (p.x > patch.Left) mask &= ~1;
                if (p.x < patch.Right) mask &= ~2;
                if (p.z > patch.South) mask &= ~4;
                if (p.z < patch.North) mask &= ~8;
                if (mask == 0) break;
            }
            if (mask != 0)
            {
                result.Add(ring);
                return;
            }
            var cutter = patch.Ring;
            if (Separate(cutter, ring) || Separate(ring, cutter))
            {
                result.Add(ring);
                return;
            }
            Point a = cutter[cutter.Length-1];
            foreach (var b in cutter)
            {
                if (ring.Count < 3) break;
                // Some outlines explicitly repeat the first point to close
                // the loop. A zero-length cut would emit the whole ring twice.
                if (a.x == b.x && a.z == b.z) continue;
                var inside = Rent();
                var outside = Rent();
                Point prev = ring[ring.Count-1];
                float before = Side(a, b, prev);
                foreach (var p in ring)
                {
                    float after = Side(a, b, p);
                    if ((before > 0 && after < 0) || (before < 0 && after > 0))
                    {
                        Point hit = prev + (p-prev) * (before/(before-after));
                        Push(inside,hit);
                        Push(outside,hit);
                    }
                    if (after >= 0) Push(inside,p);
                    if (after <= 0) Push(outside,p);
                    prev = p;
                    before = after;
                }
                if (inside.Count>2 && Coincident(inside[0],inside[^1])) inside.RemoveAt(inside.Count-1);
                if (outside.Count>2 && Coincident(outside[0],outside[^1])) outside.RemoveAt(outside.Count-1);
                if (outside.Count > 2) result.Add(outside);
                else GiveBack(outside);
                GiveBack(ring);
                ring = inside;
                a = b;
            }
            GiveBack(ring);
        }

        public void Draw(Action<T, Point, Point, Point> emit)
        {
            _patches.Sort((a,b) => a.Layer != b.Layer ? a.Layer.CompareTo(b.Layer) : a.Index.CompareTo(b.Index));
            // The majority of intersection candidates are distant. Use eight
            // metre bins, visiting each candidate once even across bin edges.
            var cells = new Dictionary<(int,int), List<int>>();
            var seen = new int[_patches.Count];
            var candidates = new List<int>();
            var parts = new List<List<Point>>();
            var next = new List<List<Point>>();
            for (int i = _patches.Count-1; i >= 0; i--)
            {
                var p = _patches[i];
                candidates.Clear();
                for (int x = (int)Math.Floor(p.Left/8); x <= (int)Math.Floor(p.Right/8); x++)
                for (int z = (int)Math.Floor(p.South/8); z <= (int)Math.Floor(p.North/8); z++)
                {
                    if (!cells.TryGetValue((x,z), out var bin)) cells[(x,z)] = bin = new List<int>();
                    foreach (int j in bin)
                    {
                        if (seen[j] == i+1) continue;
                        seen[j] = i+1;
                        if (p.Overlaps(_patches[j])) candidates.Add(j);
                    }
                    bin.Add(i);
                }
                if (p.CutOnly) continue;
                // Broad beds and paving first, then the finer markings.
                candidates.Sort();
                var initial = Rent();
                initial.AddRange(p.Ring);
                parts.Add(initial);
                foreach (var j in candidates)
                {
                        foreach (var part in parts) Subtract(part, _patches[j], next);
                    parts.Clear();
                    (parts, next) = (next, parts);
                    if (parts.Count == 0) break;
                }
                foreach (var part in parts)
                {
                    for (int j = 2; j < part.Count; j++)
                    {
                        // A nearly collinear remnant can become a vertical
                        // spike after its ends are projected onto a kerb.
                        var u=part[j-1]-part[0];
                        var v=part[j]-part[0];
                        float span=Math.Max(Math.Max(Math.Abs(u.x),Math.Abs(u.z)),Math.Max(Math.Abs(v.x),Math.Abs(v.z)));
                        if (Side(part[0], part[j-1], part[j]) > Epsilon * Math.Max(1,span*2))
                            emit(p.Paint, part[0], part[j-1], part[j]);
                    }
                    GiveBack(part);
                }
                parts.Clear();
            }
        }
    }
}
