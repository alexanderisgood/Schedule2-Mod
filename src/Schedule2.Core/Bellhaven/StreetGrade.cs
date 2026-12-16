using System;
using System.Collections.Generic;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Core.Bellhaven
{
    // The town survey describes the walking level. Recess vehicle lanes below
    // that datum, leaving doorsteps, the quay, bridges and meeting spots in place.
    public sealed class StreetGrade
    {
        public const float Depth = .115f, Bevel = .065f;
        private readonly Dictionary<(int,int), List<Section>> _cells = new();

        public static StreetGrade Shared { get; } = new StreetGrade();

        public static Point Side(Street road, int i)
        {
            // Meet the ends of the bridge decks squarely even when the
            // road immediately curves away from the channel.
            Point p = road.Path[i];
            foreach (var (x, south, north, _) in Bridges)
                if (p.x == x && (p.z == south || p.z == north)) return (1,0);
            // Spread the turn off the middle bridge over the approach to
            // the loop. The inside pavement otherwise doubles back on itself.
            int reach = road == Streets[9] ? Math.Max(1, 9-Math.Abs(i-18)) : 1;
            var side = (road.Path[Math.Min(i+reach,road.Path.Length-1)]-road.Path[Math.Max(0,i-reach)]).Unit.Right;
            // Ease the timber bridge's square landing into the orchard bend.
            if (road == Streets[7] && i > 12 && i < 16)
                side = (new Point(16-i,0) + side*(i-12)).Unit;
            return side;
        }

        private static float Dot(Point a, Point b) => a.x*b.x + a.z*b.z;

        // A raised table connects each crossing to both kerbs. Approach the
        // timber decks, clock court and the two open ends at walking level too.
        private static float Recess(int index, int i)
        {
            var street = Streets[index];
            var p = street.Path[i];
            float run = Math.Min((p-ClockSquare).Length - 14, p.x - (QuayX-X));
            run = Math.Min(run, (p-Streets[1].Path[^1]).Length - 3.5f);
            run = Math.Min(run, (p-Streets[11].Path[^1]).Length);
            foreach (var (x, south, north, _) in Bridges)
                if (Math.Abs(p.x-x) < 6)
                    run = Math.Min(run, Math.Max(south-p.z, p.z-north)-.2f);
            foreach (var (road, station) in Crosswalks)
                if (index == road)
                {
                    if (Math.Abs(i-station)<=1) return 0;
                    run = Math.Min(run, (p-street.Path[station+Math.Sign(i-station)]).Length);
                }
            return Depth * Math.Clamp(run / 1.8f, 0, 1);
        }

        private readonly struct Section
        {
            private readonly Point _a, _b, _start, _end, _left, _right, _l, _r, _leftLip, _rightLip;
            private readonly float _from, _to;

            internal Section(Point a, Point b, Point u, Point v, float width, float from, float to)
            {
                _a=a; _b=b; _from=from; _to=to;
                _start=u.Right; _end=v.Right;
                _l=a-u*width; _r=a+u*width;
                _left=(b-v*width-_l).Unit.Right;
                _right=(b+v*width-_r).Unit.Right;
                _leftLip=(b-v*(width+Bevel)-(_l-u*Bevel)).Unit.Right;
                _rightLip=(b+v*(width+Bevel)-(_r+u*Bevel)).Unit.Right;
            }

            internal float Lowering(Point p)
            {
                // Interpolate along the two actual mitres rather than a
                // centreline projection, which leans sideways around bends.
                float start = Dot(_a-p,_start), end = Dot(p-_b,_end);
                if (start < -.0001f || end < -.0001f) return 0;
                float left = Dot(_l-p,_left), right = Dot(p-_r,_right);
                float edge = Math.Max(left, right);
                if (edge >= Bevel) return 0;
                float run = Math.Clamp(start / Math.Max(.0001f, start+end), 0, 1);
                float h = _from + (_to-_from)*run;
                if (edge <= .00005f) return h;
                // Measure to both edges of the bevel. Its projected width
                // changes along curves, especially on the inside of a turn.
                Point offset = _start.Right*Bevel;
                float lip = left > right ? Dot(p-(_l+offset), _leftLip) : Dot(_r-offset-p, _rightLip);
                return lip <= .00005f ? 0 : h * lip / (edge+lip);
            }
        }

        private StreetGrade()
        {
            for (int index=0;index<Streets.Length;index++)
            {
                var road=Streets[index];
                if (road.Kind != Way.Lane && road.Kind != Way.Avenue) continue;
                float half=road.Width/2, margin=half+Bevel;
                for (int i=1;i<road.Path.Length;i++)
                {
                    Point a=road.Path[i-1], b=road.Path[i];
                    var s=new Section(a,b,Side(road,i-1),Side(road,i),half,Recess(index,i-1),Recess(index,i));
                    for (int x=Cell(Math.Min(a.x,b.x)-margin);x<=Cell(Math.Max(a.x,b.x)+margin);x++)
                    for (int z=Cell(Math.Min(a.z,b.z)-margin);z<=Cell(Math.Max(a.z,b.z)+margin);z++)
                    {
                        if (!_cells.TryGetValue((x,z),out var bin)) _cells[(x,z)]=bin=new List<Section>();
                        bin.Add(s);
                    }
                }
            }
        }

        private static int Cell(float x) => (int)Math.Floor(x/6);

        public float Height(Point p) => Ground(p.x,p.z) - Drop(p);

        public float Drop(Point p)
        {
            if (!_cells.TryGetValue((Cell(p.x),Cell(p.z)),out var bin)) return 0;
            float drop=0;
            // At junctions a crossing road always cuts through the other
            // verge. All coincident vertices use the same winning height.
            foreach (var section in bin)
            {
                drop=Math.Max(drop,section.Lowering(p));
                if (drop>=Depth) return Depth;
            }
            return drop;
        }
    }
}
