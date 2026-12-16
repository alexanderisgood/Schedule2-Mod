using System;
using System.Collections.Generic;
using UnityEngine;
using Schedule2.Core.Bellhaven;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        private static Vector3 At(Point p,float above=0) => new(p.x,Ground(p.x,p.z)+above,p.z);
        private static float Cross(Point a,Point b,Point c) => (b.x-a.x)*(c.z-a.z)-(b.z-a.z)*(c.x-a.x);
        private static float Bearing(Point v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        // Cut the shore and the ribbons of paving at the same five changes of
        // grade. The visible roads follow the actual walkable hill under them.
        private static float PlaneDistance(Point p,int i) => i switch {
            0=>p.x+10, 1=>p.z-18, 2=>p.x+25, 3=>p.z-33, _=>p.x+p.z-8
        };

        private PavingPlan<Surface>? _paving;

        // Each asphalt triangle retains its original UV transform through
        // clipping at junctions, painted details and changes in gradient.
        private readonly struct Surface
        {
            public readonly int Color;
            public readonly Finish Material;
            private readonly Point _origin, _du, _dv;
            private readonly Vector2 _start, _along, _across;

            public Surface(int color, Finish material = Finish.Paint) : this() =>
                (Color, Material) = (color, material);

            public Surface(Point a, Point b, Point c, Vector2 ta, Vector2 tb, Vector2 tc)
                : this(Road, Finish.Asphalt)
            {
                _origin = a;
                float inv = 1 / Cross(a,b,c);
                _du = (c-a).Right * inv;
                _dv = (a-b).Right * inv;
                _start = ta;
                _along = tb-ta;
                _across = tc-ta;
            }

            public Vector2 Map(Point p)
            {
                var d = p - _origin;
                return _start + _along * (d.x*_du.x + d.z*_du.z) + _across * (d.x*_dv.x + d.z*_dv.z);
            }
        }

        private void GroundTri(Surface surface,Point a,Point b,Point c,int cut=0)
        {
            float signed=Cross(a,b,c);
            if(Math.Abs(signed)<.00001f) return;
            if(Math.Min(a.x,Math.Min(b.x,c.x)) < -10 && Math.Max(a.z,Math.Max(b.z,c.z)) > 18)
            {
                for(int i=cut;i<5;i++)
                {
                    float u=PlaneDistance(a,i), v=PlaneDistance(b,i), w=PlaneDistance(c,i);
                    if(Math.Min(u,Math.Min(v,w))>=-.0001f || Math.Max(u,Math.Max(v,w))<=.0001f) continue;
                    if((u>=0)==(v>=0)) { (a,b,c)=(c,a,b); (u,v,w)=(w,u,v); }
                    else if((u>=0)==(w>=0)) { (a,b,c)=(b,c,a); (u,v,w)=(v,w,u); }
                    var m=a+(b-a)*(u/(u-v));
                    var n=a+(c-a)*(u/(u-w));
                    GroundTri(surface,a,m,n,i+1);
                    GroundTri(surface,m,b,c,i+1);
                    GroundTri(surface,m,c,n,i+1);
                    return;
                }
            }
            if(signed>0) (b,c)=(c,b);
            if (surface.Material == Finish.Asphalt && Available(Finish.Asphalt))
                Append(_batches[(int)Finish.Asphalt],At(a),At(b),At(c),null,
                    surface.Map(a),surface.Map(b),surface.Map(c),default);
            else Face(surface.Color,At(a),At(b),At(c),finish:surface.Material);
        }

        private void Land(Point[] ring,bool north)
        {
            // Ear clipping for the concave shoreline. Only this top surface
            // gets a mesh collider, so the coloured details cannot snag feet.
            var loop=new List<Point>(ring);
            if(!north) loop.Reverse();
            while(loop.Count>=3)
            {
                int size=loop.Count;
                for(int i=0;i<size;i++)
                {
                    Point a=loop[(i+size-1)%size], b=loop[i], c=loop[(i+1)%size];
                    if(Cross(a,b,c)<=0) continue;
                    bool clear=true;
                    for(int j=2;j<size-1;j++)
                    {
                        Point p=loop[(i+j)%size];
                        if(Cross(a,b,p)>=0 && Cross(b,c,p)>=0 && Cross(c,a,p)>=0){ clear=false; break; }
                    }
                    if(!clear) continue;
                    var baseLayer = new Surface(north ? Mortar : Paving, Finish.Concrete);
                    GroundTri(new Surface(baseLayer.Color),a,b,c);
                    _paving!.Add(baseLayer,0,a,b,c);
                    loop.RemoveAt(i);
                    break;
                }
                if(loop.Count==size) throw new InvalidOperationException("Invalid Bellhaven coastline");
            }
            Flush(north ? "North bank" : "Old harbour",false,true,collisionOnly:true);
        }

        private void Patch(int color, int layer, params Point[] ring) =>
            _paving!.Add(new Surface(color),layer,ring);

        private void Oval(Point center,float rx,float rz,int color,int layer,int edges=18)
        {
            var ring = new Point[edges];
            for(int i=0;i<edges;i++)
            {
                var a=i*2*Mathf.PI/edges;
                ring[i]=center+new Point(rx*Mathf.Cos(a),rz*Mathf.Sin(a));
            }
            Patch(color,layer,ring);
        }

        private void Edge(Point[] bank,bool north)
        {
            var posts = new HashSet<(int,int)>();
            for(int i=0;i<bank.Length;i++)
            {
                Point a=bank[i], b=bank[(i+1)%bank.Length], diff=b-a;
                Point outward=diff.Unit.Right * (north?1:-1);
                float len=diff.Length;
                bool gate=!north && a.x==QuayX-X && b.x==a.x;
                if(gate)
                {
                    Parapet(a,(a.x,QuayZ-Z-RoadHalfWidth),outward,false,posts);
                    Parapet((a.x,QuayZ-Z+RoadHalfWidth),b,outward,false,posts);
                }
                foreach(var bridge in Bridges)
                {
                    if(Math.Abs((a.x+b.x)*.5f-bridge.x)>.01f || a.z!=b.z ||
                       a.z!=(north?bridge.north:bridge.south)) continue;
                    float gap=(len-bridge.width)*.5f;
                    Parapet(a,a+diff.Unit*gap,outward,false,posts);
                    Parapet(b-diff.Unit*gap,b,outward,false,posts);
                    gate=true;
                }
                if(!gate) Parapet(a,b,outward,north && (a.x<-16 || a.z>65),posts);
                int sections=Mathf.CeilToInt(len/1.8f);
                for(int j=0;j<sections;j++)
                {
                    Point p=a+diff*(j/(float)sections),q=a+diff*((j+1f)/sections);
                    Vector3 u=At(p), v=At(q);
                    var low=new Vector3(p.x,-8,p.z);
                    var bottom=new Vector3(q.x,-8,q.z);
                    int wall=(north && p.x<0)?Rock:Stone;
                    var finish=wall==Rock ? Finish.Cliff : Finish.Quay;
                    // The perimeter winding reverses between the banks.
                    if (north) Face(wall,u,v,bottom,low,finish);
                    else Face(wall,low,bottom,v,u,finish);
                    if(gate) continue;
                    float height=(u.y+v.y)*.5f;
                    var foot=(p+q)*.5f+outward*.18f;
                    if(j%3==1) Drum(foot.x,-3.1f,foot.z,.32f,.26f,height+3.18f,Wood,7,bottom:false);
                    float f=Noise(i*73+j);
                    if(f < (north && p.x<0 ? .28f : .63f)) continue;
                    var rock=foot+outward*(1+3*f);
                    Drum(rock.x,-3.2f,rock.z,.8f+f,.24f+f*Noise(j+4),.83f+Noise(i*34+j)*.86f,f>.78f ? Rock:Slate,6,bottom:false);
                    Box(rock.x,-2.56f,rock.z,2+2*f,.035f,.18f,Wave,yaw:-Bearing(diff.Right));
                }
            }
        }

        private void Parapet(Point a,Point b,Point outside,bool wild,HashSet<(int,int)> posts)
        {
            void Post(Vector3 p)
            {
                if (posts.Add((Mathf.RoundToInt(p.x*1000), Mathf.RoundToInt(p.z*1000))))
                    Beam(p,p+Vector3.up*1.17f,.18f,Slate);
            }
            Point delta=b-a;
            float length=delta.Length;
            if(length<.05f) return;
            int n=Mathf.Max(1,Mathf.CeilToInt(length/3.8f));
            for(int i=0;i<n;i++)
            {
                Point p=a+delta*(i/(float)n), q=a+delta*((i+1f)/n);
                Vector3 start=At(p),end=At(q),center=(start+end)*.5f;
                Vector3 up = Vector3.up;
                Solid("Water's edge",center+up*.82f,new Vector3(.32f,1.75f+Mathf.Abs(start.y-end.y),(end-start).magnitude+.03f))
                    .localRotation=Quaternion.Euler(0,Bearing(delta),0);
                if(wild)
                {
                    float r=Noise(i+37*(int)b.x);
                    var cliff=(p+q)*.5f+outside*(1.31f+r*1.07f);
                    float height=.54f+Noise(i+53*(int)a.x)*2.1f;
                    Drum(cliff.x,center.y-3.2f,cliff.z,3.26f+r*.88f,1.45f+r*.9f,height+3.2f,i%2==0 ? Rock:Truffle,7,bottom:false);
                    if(r>.34f) Drum(cliff.x,center.y+height,cliff.z,1.5f+r*.9f,.72f+r,.34f,r>.7f?Moss:Leaf,7);
                    continue;
                }
                Beam(start+up*.14f,end+up*.14f,.32f,Stone);
                Beam(start+up*1.08f,end+up*1.08f,.11f,Oak);
                Beam(start+up*.62f,end+up*.62f,.055f,Slate);
                if (i==0) Post(start);
                Post(end);
            }
        }

        private void CanalBridge(float x,float start,float end,float width)
        {
            float middle=(start+end)/2, span=end-start;
            bool wood=x< -15, mill=x>0;
            int paint=mill?Red:wood?Wood:Teal;
            Solid("Bridge deck",new Vector3(x,-.47f,middle),new Vector3(width,.94f,span));
            Box(x,-.5f,middle,width,.92f,span,wood?Oak:Stone);
            Patch(wood ? Wood : Stone,1,(x-width/2,start),(x+width/2,start),(x+width/2,end),(x-width/2,end));
            if(wood)
            {
                // Keep the boardwalk inlaid with the stone approach.
                Patch(Wood,80,(x-width/2,start),(x+width/2,start),(x+width/2,end),(x-width/2,end));
                for(int j=0;j<30;j++)
                {
                    float z=start+j*.4f;
                    Patch(j%4==0 ? Wood:Oak,81,(x-width/2,z+.02f),(x+width/2,z+.02f),
                        (x+width/2,z+.38f),(x-width/2,z+.38f));
                }
            }
            foreach(int side in Sides)
            {
                float u=x+side*(width*.5f-.1f);
                Box(u,.56f,middle,.12f,.11f,span,paint);
                // Narrow the visible beam into a handrail with open arch supports.
                Box(u,-.57f,middle,.52f,.55f,span+.68f,paint,true);
                Solid("Bridge edge",new Vector3(u,.8f,middle),new Vector3(.35f,1.7f,span));
                Box(u,1.06f,middle,.29f,.17f,span,paint);
                for(int j=0;j<=8;j++)
                {
                    float v=start+span*j/8;
                    float h=wood?1.18f:mill?3.1f:1.23f+Mathf.Sin(Mathf.PI*j/8)*1.77f;
                    Box(u,h/2,v,.2f,h,.21f,paint);
                    if(j>0)
                    {
                        float prev=mill?h:1.23f+Mathf.Sin(Mathf.PI*(j-1)/8)*1.77f;
                        if(!wood) Beam(new Vector3(u,prev,v-span/8),new Vector3(u,h,v),.26f,paint);
                        if(mill) Beam(new Vector3(u,j%2==0?h:.23f,v-span/8),new Vector3(u,j%2==0?.23f:h,v),.16f,Copper);
                    }
                    if(j==0 || j==8)
                    {
                        Drum(u,-3.2f,v,.93f,.46f,4.45f,Stone,8,bottom:false);
                        Drum(u,1.25f,v,.34f,.31f,.84f,Warm,8);
                        Drum(u,2.09f,v,.48f,0,.44f,Slate,8);
                    }
                }
            }
        }

        private void Ribbon(Street road)
        {
            var p=road.Path;
            float half=road.Width*.5f;
            Point Side(int i) => (p[Math.Min(i+1,p.Length-1)]-p[Math.Max(0,i-1)]).Unit.Right;
            float length=0;
            for(int i=1;i<p.Length;i++)
            {
                var a=p[i-1]; var b=p[i];
                Point u=Side(i-1),v=Side(i);
                float span=(b-a).Length;
                void Strip(float inner,float outer,int color,int layer)
                {
                    Point l=a+u*inner,r=a+u*outer,q=b+v*inner,t=b+v*outer;
                    if (color==Road)
                    {
                        float phase=length+(road==Streets[0] ? QuayX-RoadStart : 0);
                        float end=AsphaltV(phase+span), begin=AsphaltV(phase);
                        var tl=new Vector2(1,begin); var tr=new Vector2(0,begin);
                        var tq=new Vector2(1,end); var tt=new Vector2(0,end);
                        _paving!.Add(new Surface(l,q,t,tl,tq,tt),layer,l,q,t);
                        _paving.Add(new Surface(l,t,r,tl,tt,tr),layer,l,t,r);
                    }
                    else
                    {
                        var surface = new Surface(color,color==Stone ? Finish.Concrete : Finish.Paint);
                        _paving!.Add(surface,layer,l,q,t);
                        _paving.Add(surface,layer,l,t,r);
                    }
                }
                if(road.Kind==Way.Rail)
                {
                    Strip(-half,half,Pebble,28);
                    Strip(-.78f,-.65f,Ink,53);
                    Strip(.65f,.78f,Ink,53);
                    int count=Mathf.CeilToInt(span);
                    for(int j=0;j<count;j++)
                    {
                        var pt=a+(b-a)*(j/(float)count);
                        Box(pt.x,.045f,pt.z,2.13f,.025f,.19f,Wood,yaw:Bearing(b-a));
                    }
                }
                else if(road.Kind==Way.Trail)
                {
                    Strip(-half-.36f,half+.36f,Khaki,14);
                    Strip(-half,half,Canvas,19);
                }
                else
                {
                    bool ave=road.Kind==Way.Avenue;
                    Strip(-half-1.25f,half+1.25f,Stone,13);
                    Strip(-half-.21f,half+.21f,Chalk,24);
                    Strip(-half,half,ave ? Road:Pebble,ave ? 45 : 35);
                    if(ave && !Available(Finish.Asphalt) && length%5<span && Math.Abs(a.z)>4 && (a-ClockSquare).Length>10)
                    {
                        var mid=(a+b)*.5f;
                        var step=(b-a).Unit*Mathf.Min(.93f,span*.49f);
                        Patch(Cream,58,mid-step-u*.057f,mid-step+u*.057f,mid+step+v*.057f,mid+step-v*.057f);
                    }
                }
                length+=span;
            }
        }

        // Inlaid paint and drain slots are part of the same road surface.
        // Orient them with the local tangent, including on the orchard slope.
        private void Crossing(Street road, int station)
        {
            var path = road.Path;
            Point centre = path[station], forward = (path[station+1] - path[station-1]).Unit;
            Point across = forward.Right;
            void Inlay(float x,float z,float w,float d,int color,int layer)
            {
                Point at=centre + across*x + forward*z, u=across*(w/2), v=forward*(d/2);
                Patch(color,layer,at-u-v,at+u-v,at+u+v,at-u+v);
            }
            float step=(road.Width-.68f)/8;
            for (int n=0;n<8;n++) Inlay((n-3.5f)*step,0,step*.59f,1.58f,Chalk,60);
            foreach (int side in Sides)
            {
                float x=side*(road.Width/2-.25f);
                Inlay(x,-1.53f,.31f,.7f,Slate,60);
                for(int s=-2;s<=2;s++) Inlay(x,-1.53f+s*.114f,.21f,.058f,Ink,61);
                Inlay(side*(road.Width/2+.39f),0,.41f,1.66f,Mustard,60);
            }
        }

        private void Terrain()
        {
            _paving = new PavingPlan<Surface>();
            Land(NorthBank,true);
            Land(SouthBank,false);
            // Continue the water past the sightline, stopping inside the ridge.
            Box(204,-2.73f,0,660,.16f,890,Sea);
            for(int i=0;i<1100;i++)
            {
                float x=Noise(i+130)*269-118,z=Noise(i+5721)*238-119;
                if(Mathf.Abs(x)<75 && Mathf.Abs(z)<45 && Mathf.Abs(z)>8) continue;
                var center = new Vector3(x,i%8==0 ? -2.555f : -2.58f,z);
                var r = new Vector3(.985f,0,-.174f)*(.23f+Noise(i+35)*1.465f);
                var t = new Vector3(.0055f,0,.031f);
                Face(i%8==0?Wave:Shallows,center-r-t,center-r+t,center+r+t,center+r-t);
            }
            // Join the shallows around both banks and trim the overlap
            // where the channel narrows below the bridges.
            var shoals = new PavingPlan<int>();
            Vector3 Surf(Point a) => new Vector3(a.x,-2.621f,a.z);
            foreach(var bank in new[]{NorthBank,SouthBank})
            {
                int n=bank.Length;
                Point EdgeAt(int i) => (bank[(i+1)%n]-bank[(i+n-1)%n]).Unit.Right *
                    ((bank==NorthBank ? 1:-1)*(3.2f+Noise(i+14)*3.8f));
                for (int i=0;i<n;i++)
                {
                    int j=(i+1)%n;
                    Point p=bank[i],q=bank[j],r=EdgeAt(i),s=EdgeAt(j);
                    Point u=p-r*.1f,v=q-s*.1f,a=p+r,b=q+s;
                    shoals.Add(Shallows,0,u,v,b);
                    shoals.Add(Shallows,0,u,b,a);
                }
            }
            shoals.Draw((color,a,b,c) => Face(color,Surf(a),Surf(c),Surf(b)));
            Flush("Bell sound",false);
            Edge(SouthBank,false);
            Flush("Harbour wall");
            Edge(NorthBank,true);
            Flush("Rocky shore");
            foreach(var (x,s,n,w) in Bridges) CanalBridge(x,s,n,w);
            Flush("Timber walk, Bow Bridge and Iron Bridge");
            Patch(Moss,5,(-11,17),(-22,77),(-45,81),(-71,64),(-90,48),(-94,12),(-59,8));
            Oval((-48,48),32,21,Grass,8);
            Oval((-30,24),11,9,Grass,7);
            Oval((71,-38),16,18,Clay,6);
            Oval((32,36),21,18,Stone,6);
            foreach(var road in Streets) Ribbon(road);
            Crossing(Streets[0], 6);  // Lighthouse approach
            Crossing(Streets[1], 18); // Neon Mile
            Crossing(Streets[7], 26); // Cider terraces
            Crossing(Streets[9], 36); // Foundry
            Oval(ClockSquare,12,11,Stone,63,32);
            Oval(ClockSquare,10.9f,9.9f,Chalk,66,32);
            Oval(ClockSquare,10.6f,9.6f,Khaki,68,32);
            Oval(ClockSquare,8.4f,7.4f,Clay,73,32);
            Oval(ClockSquare,8,7,Mortar,76,32);
            Flush("Rail sleepers",false);
        }

        private void FinishPaving()
        {
            _paving!.Draw((surface,a,b,c) => GroundTri(surface,a,b,c));
            _paving=null;
            Flush("Promenades, orchard paths and old rails",false);
        }
    }
}
