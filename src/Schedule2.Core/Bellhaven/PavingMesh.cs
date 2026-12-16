using System;
using System.Collections.Generic;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Core.Bellhaven
{
    // In plan view a long edge can meet several short edges. Once the road
    // drops below the footpath, a bend in just one side leaves an open seam.
    // Split at those bends before emitting either the visual or physical floor.
    public sealed class PavingMesh<T>
    {
        public readonly struct Corner
        {
            public readonly Point At;
            public readonly float Height;
            internal Corner(Point point, float height) => (At,Height)=(point,height);
        }

        private readonly Func<Point,float> _height;
        private readonly List<(T paint, Corner a, Corner b, Corner c)> _faces = new();
        private readonly Dictionary<(int,int),List<Corner>> _cells = new();
        private readonly Dictionary<(float,float),Corner> _vertices = new();
        private const float Tolerance = .00005f;
        private static int Bin(float v) => (int)Math.Floor(v/2);

        public PavingMesh(Func<Point,float> height) => _height=height;

        private Corner AddPoint(Point p)
        {
            if (_vertices.TryGetValue(p.Pair,out var vertex)) return vertex;
            vertex=new Corner(p,_height(p));
            _vertices.Add(p.Pair,vertex);
            var cell=(Bin(p.x),Bin(p.z));
            if (!_cells.TryGetValue(cell,out var list)) _cells.Add(cell,list=new List<Corner>());
            list.Add(vertex);
            return vertex;
        }

        public void Add(T paint, Point a, Point b, Point c, bool followProfile = false)
        {
            Corner u=AddPoint(a), v=AddPoint(b), w=AddPoint(c);
            _faces.Add((paint,u,v,w));
            if (!followProfile) return;
            Trace(u,v);
            Trace(v,w);
            Trace(w,u);
        }

        // A second road can cut diagonally across a kerb at a junction.
        // Record those changes of slope for both triangles sharing the edge.
        private void Trace(Corner a, Corner b)
        {
            if ((a.At-b.At).Length < .035f) return;
            Point p = (a.At+b.At)*.5f;
            if (Math.Abs(_height(p)-(a.Height+b.Height)*.5f) < .006f) return;
            var mid = AddPoint(p);
            Trace(a,mid);
            Trace(mid,b);
        }

        private bool Bend(Corner a,Corner b,out Corner cut)
        {
            var p=a.At; var q=b.At;
            float dx=q.x-p.x, dz=q.z-p.z, length2=dx*dx+dz*dz;
            cut=default;
            if (length2<.000001f) return false;
            float length=MathF.Sqrt(length2), margin=Tolerance*length;
            float largest=.00025f;
            for (int i=Bin(Math.Min(p.x,q.x)-Tolerance);i<=Bin(Math.Max(p.x,q.x)+Tolerance);i++)
            for (int j=Bin(Math.Min(p.z,q.z)-Tolerance);j<=Bin(Math.Max(p.z,q.z)+Tolerance);j++)
            {
                if (!_cells.TryGetValue((i,j),out var vertices)) continue;
                foreach (var v in vertices)
                {
                    float x=v.At.x-p.x,z=v.At.z-p.z;
                    if (Math.Abs(dx*z-dz*x)>margin) continue;
                    float dot=dx*x+dz*z;
                    if (dot<=margin || dot>=length2-margin) continue;
                    float distance=Math.Abs(v.Height-a.Height-(b.Height-a.Height)*(dot/length2));
                    if (distance<=largest) continue;
                    largest=distance;
                    cut=v;
                }
            }
            return largest>.00025f;
        }

        public void Draw(Action<T,Corner,Corner,Corner> emit)
        {
            void Triangle(T paint,Corner a,Corner b,Corner c,bool ab,bool bc,bool ca)
            {
                // Split the original perimeter only. The new internal edges
                // are already shared by both children.
                for (int i=0;i<3;i++)
                {
                    if (ab && Bend(a,b,out var mid))
                    {
                        var u=mid.At-a.At; var v=b.At-mid.At; var w=c.At-mid.At;
                        if ((u.x*w.z-u.z*w.x)*(v.x*w.z-v.z*w.x)>0)
                        {
                            Triangle(paint,a,mid,c,true,false,ca);
                            Triangle(paint,mid,b,c,true,bc,false);
                            return;
                        }
                    }
                    (a,b,c)=(b,c,a);
                    (ab,bc,ca)=(bc,ca,ab);
                }
                emit(paint,a,b,c);
            }
            foreach (var face in _faces) Triangle(face.paint,face.a,face.b,face.c,true,true,true);
        }
    }
}
