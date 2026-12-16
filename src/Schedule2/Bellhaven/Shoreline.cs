using System;
using System.Collections.Generic;
using UnityEngine;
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

        private void GroundTri(Point a,Point b,Point c,int color,float lift,int cut=0)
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
                    GroundTri(a,m,n,color,lift,i+1);
                    GroundTri(m,b,c,color,lift,i+1);
                    GroundTri(m,c,n,color,lift,i+1);
                    return;
                }
            }
            if(signed>0) (b,c)=(c,b);
            Face(color,At(a,lift),At(b,lift),At(c,lift));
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
                    GroundTri(a,b,c,north?Mortar:Paving,0);
                    loop.RemoveAt(i);
                    break;
                }
                if(loop.Count==size) throw new InvalidOperationException("Invalid Bellhaven coastline");
            }
            Flush(north ? "North bank" : "Old harbour",false,true);
        }

        private void Patch(int color, float lift, params Point[] ring)
        {
            for(int i=1;i<ring.Length-1;i++) GroundTri(ring[0],ring[i],ring[i+1],color,lift);
        }

        private void Oval(Point center,float rx,float rz,int color,float lift,int edges=18)
        {
            var prev = center+new Point(rx,0);
            for(int i=1;i<=edges;i++)
            {
                var a=i*2*Mathf.PI/edges;
                var next=center+new Point(rx*Mathf.Cos(a),rz*Mathf.Sin(a));
                GroundTri(center,prev,next,color,lift);
                prev=next;
            }
        }

        private void Edge(Point[] bank,bool north)
        {
            for(int i=0;i<bank.Length;i++)
            {
                Point a=bank[i], b=bank[(i+1)%bank.Length], diff=b-a;
                Point outward=diff.Unit.Right * (north?1:-1);
                float len=diff.Length;
                bool gate=!north && a.x==QuayX-X && b.x==a.x;
                if(gate)
                {
                    Parapet(a,(a.x,QuayZ-Z-RoadHalfWidth),outward,false);
                    Parapet((a.x,QuayZ-Z+RoadHalfWidth),b,outward,false);
                }
                foreach(var bridge in Bridges)
                {
                    if(Math.Abs((a.x+b.x)*.5f-bridge.x)>.01f || a.z!=b.z ||
                       a.z!=(north?bridge.north:bridge.south)) continue;
                    float gap=(len-bridge.width)*.5f;
                    Parapet(a,a+diff.Unit*gap,outward,false);
                    Parapet(b-diff.Unit*gap,b,outward,false);
                    gate=true;
                }
                if(!gate) Parapet(a,b,outward,north && (a.x<-16 || a.z>65));
                int sections=Mathf.CeilToInt(len/1.8f);
                for(int j=0;j<sections;j++)
                {
                    Point p=a+diff*(j/(float)sections),q=a+diff*((j+1f)/sections);
                    Vector3 u=At(p), v=At(q);
                    var low=new Vector3(p.x,-8,p.z);
                    var bottom=new Vector3(q.x,-8,q.z);
                    int wall=(north && p.x<0)?Rock:Stone;
                    Face(wall,u,v,bottom,low);
                    Face(wall,low,bottom,v,u);
                    if(gate) continue;
                    float height=(u.y+v.y)*.5f;
                    var foot=(p+q)*.5f+outward*.18f;
                    if(j%3==1) Drum(foot.x,-3.1f,foot.z,.32f,.26f,height+3.18f,Wood,7);
                    float f=Noise(i*73+j);
                    if(f < (north && p.x<0 ? .28f : .63f)) continue;
                    var rock=foot+outward*(1+3*f);
                    Drum(rock.x,-3.2f,rock.z,.8f+f,.24f+f*Noise(j+4),.83f+Noise(i*34+j)*.86f,f>.78f ? Rock:Slate,6);
                    Box(rock.x,-2.56f,rock.z,2+2*f,.035f,.18f,Wave,yaw:-Bearing(diff.Right));
                }
            }
        }

        private void Parapet(Point a,Point b,Point outside,bool wild)
        {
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
                    Drum(cliff.x,center.y-3.2f,cliff.z,3.26f+r*.88f,1.45f+r*.9f,height+3.2f,i%2==0 ? Rock:Truffle,7);
                    if(r>.34f) Drum(cliff.x,center.y+height,cliff.z,1.5f+r*.9f,.72f+r,.34f,r>.7f?Moss:Leaf,7);
                    continue;
                }
                Beam(start+up*.14f,end+up*.14f,.32f,Stone);
                Beam(start+up*1.08f,end+up*1.08f,.11f,Oak);
                Beam(start+up*.62f,end+up*.62f,.055f,Slate);
                foreach(var post in new[]{ start,end })
                    Beam(post,post+up*1.17f,.18f,Slate);
            }
        }

        private void CanalBridge(float x,float start,float end,float width)
        {
            float middle=(start+end)/2, span=end-start;
            bool wood=x< -15, mill=x>0;
            int paint=mill?Red:wood?Wood:Teal;
            Box(x,-.47f,middle,width,.94f,span+.05f,wood?Oak:Stone,true);
            if(wood)
                for(int j=0;j<30;j++) Box(x,.025f,start+.2f+j*.4f,width,.045f,.36f,j%4==0?Wood:Oak);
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
                        Drum(u,-3.2f,v,.93f,.46f,4.45f,Stone,8);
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
                void Strip(float inner,float outer,int color,float h)
                {
                    GroundTri(a+u*inner,b+v*inner,b+v*outer,color,h);
                    GroundTri(a+u*inner,b+v*outer,a+u*outer,color,h);
                }
                if(road.Kind==Way.Rail)
                {
                    Strip(-half,half,Pebble,.028f);
                    Strip(-.78f,-.65f,Ink,.053f);
                    Strip(.65f,.78f,Ink,.053f);
                    int count=Mathf.CeilToInt(span);
                    for(int j=0;j<count;j++)
                    {
                        var pt=a+(b-a)*(j/(float)count);
                        Box(pt.x,.045f,pt.z,2.13f,.025f,.19f,Wood,yaw:Bearing(b-a));
                    }
                }
                else if(road.Kind==Way.Trail)
                {
                    Strip(-half-.36f,half+.36f,Khaki,.014f);
                    Strip(-half,half,Canvas,.019f);
                }
                else
                {
                    bool ave=road.Kind==Way.Avenue;
                    Strip(-half-1.3f,half+1.3f,Stone,.013f);
                    Strip(-half-.21f,half+.21f,Chalk,.024f);
                    Strip(-half,half,ave ? Road:Pebble,ave ? .045f : .035f);
                    if(ave && length%5<span && Math.Abs(a.z)>4 && (a-ClockSquare).Length>10)
                    {
                        var mid=(a+b)*.5f;
                        var step=(b-a).Unit*Mathf.Min(.93f,span*.49f);
                        Patch(Cream,.058f,mid-step-u*.057f,mid-step+u*.057f,mid+step+v*.057f,mid+step-v*.057f);
                    }
                }
                length+=span;
            }
        }

        private void Terrain()
        {
            Land(NorthBank,true);
            Land(SouthBank,false);
            // Continue the water past the sightline, stopping inside the ridge.
            Box(204,-2.73f,0,660,.16f,890,Sea);
            for(int i=0;i<1100;i++)
            {
                float x=Noise(i+130)*269-118,z=Noise(i+5721)*238-119;
                if(Mathf.Abs(x)<75 && Mathf.Abs(z)<45 && Mathf.Abs(z)>8) continue;
                Box(x,-2.63f,z,.46f+Noise(i+35)*2.93f,.02f,.063f,i%8==0?Wave:Shallows,yaw:10);
            }
            // Share the end points of adjoining shoals so sharp turns
            // don't leave square gaps in the shallows.
            foreach(var bank in new[]{NorthBank,SouthBank})
            {
                int n=bank.Length;
                Point EdgeAt(int i) => (bank[(i+1)%n]-bank[(i+n-1)%n]).Unit.Right *
                    ((bank==NorthBank ? 1:-1)*(3.2f+Noise(i+14)*3.8f));
                Vector3 Surf(Point a) => new Vector3(a.x,-2.621f,a.z);
                for (int i=0;i<n;i++)
                {
                    int j=(i+1)%n;
                    Point p=bank[i],q=bank[j],r=EdgeAt(i),s=EdgeAt(j);
                    Vector3 u=Surf(p-r*.1f),v=Surf(q-s*.1f),a=Surf(p+r),b=Surf(q+s);
                    Face(Shallows,u,v,b,a);
                    Face(Shallows,a,b,v,u);
                }
            }
            Flush("Bell sound",false);
            Edge(SouthBank,false);
            Flush("Harbour wall");
            Edge(NorthBank,true);
            Flush("Rocky shore");
            foreach(var (x,s,n,w) in Bridges) CanalBridge(x,s,n,w);
            Flush("Timber walk, Bow Bridge and Iron Bridge");
            Patch(Moss,.005f,(-11,17),(-22,77),(-45,81),(-71,64),(-90,48),(-94,12),(-59,8));
            Oval((-48,48),32,21,Grass,.008f);
            Oval((-30,24),11,9,Grass,.007f);
            Oval((71,-38),16,18,Clay,.006f);
            Oval((32,36),21,18,Stone,.006f);
            foreach(var road in Streets) Ribbon(road);
            Oval(ClockSquare,12,11,Stone,.063f,32);
            Oval(ClockSquare,10.9f,9.9f,Chalk,.066f,32);
            Oval(ClockSquare,10.6f,9.6f,Khaki,.068f,32);
            Oval(ClockSquare,8.4f,7.4f,Clay,.073f,32);
            Oval(ClockSquare,8,7,Mortar,.076f,32);
            Flush("Promenades, orchard paths and old rails",false);
        }
    }
}
