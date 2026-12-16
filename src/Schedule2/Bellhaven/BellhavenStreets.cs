using System;
using UnityEngine;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        private static readonly int[] Sides = { -1,1 };
        private static readonly int[] Bunting = { Gold, Chalk, Coral, Aqua, Red, Sky };
        private const int Coral = Blush;

        // Stable variation in scenery without touching Unity's gameplay RNG.
        private static float Noise(int i)
        {
            uint value=unchecked((uint)i*747796405u+2891336453u);
            value=unchecked(((value >> (int)((value>>28)+4))^value)*277803737u);
            return ((value>>22)^value)%65536u/65536f;
        }

        internal void Build()
        {
            Terrain();
            Clock();
            Frame();
            Flush("Fountain court");
            for(int zone=0;zone<Wards.Length;zone++)
            {
                for(int j=0;j<PeoplePerWard;j++)
                {
                    var p=People[zone*PeoplePerWard+j];
                    Shop(p);
                    if(j==5 || j==CustomersPerWard) Flush(p.District.Name+" • "+p.MeetingName);
                }
                Frame();
            }
            Harbour();
            Frame();
            Flush("Fish auction and the lower pier");
            Neon();
            Frame();
            Flush("The old amusement pier");
            Hill();
            Frame();
            Flush("Cider terraces");
            Works();
            Frame();
            Flush("Railhead and shipyard");
            Gardens();
            Frame();
            Flush("Verge planting");
            Frame(-29,19);
            Tram();
            Platform=Stop(-16,.04f,-82.8f,1,"HYLAND");
            Frame();
            Flush("Terminal 03");
            for(int i=0;i<_nearest.Length;i++)
            {
                var lamp=Node("Street lighting",Vector3.zero).gameObject.AddComponent<Light>();
                lamp.type=LightType.Point;
                lamp.color=new Color(1,.82f,.62f);
                lamp.range=16;
                lamp.intensity=2.45f;
                lamp.shadows=LightShadows.None;
                lamp.enabled=false;
                _lights.Add(lamp);
            }
        }

        // This gets added after collecting the island navmesh.
        internal void BuildMainland()
        {
            Mainland=Stop(144.6f-X,4.2f-Y,-100.3f-Z,-1,"BELLHAVEN");
            Flush("Hyland station");
        }

        private Transform Stop(float x,float y,float z,int front,string destination)
        {
            Box(x,y+1.6f,z,.14f,3.2f,.14f,Teal);
            Box(x,y+2.86f,z,2.65f,.67f,.19f,Ink);
            Box(x,y+3.22f,z,2.7f,.075f,.23f,Ice);
            Box(x,y+1.28f,z,.77f,1.15f,.28f,Mustard);
            Box(x,y+1.37f,z+front*.15f,.62f,.72f,.04f,Ink);
            Box(x,y+.86f,z+front*.16f,.26f,.07f,.05f,Ice);
            Label(x,y+2.86f,z+front*.109f,2.52f,.54f,destination,front);
            Label(x,y+1.37f,z+front*.18f,.57f,.55f,"TRAM\nFREE",front);
            LightAt(x,y+2.5f,z+front);
            return Solid("Bellhaven tram to "+destination,new Vector3(x,y+1.26f,z),new Vector3(.82f,2.52f,.39f));
        }

        private void Beam(Vector3 a,Vector3 b,float thickness,int color)
        {
            Vector3 along=b-a;
            if(along.sqrMagnitude<.000001f) return;
            var center=(a+b)*.5f;
            float pitch=-Mathf.Asin(Mathf.Clamp(along.y/along.magnitude,-1,1))*Mathf.Rad2Deg;
            Box(center.x,center.y,center.z,thickness,thickness,along.magnitude+.015f,color,
                yaw:Mathf.Atan2(along.x,along.z)*Mathf.Rad2Deg,pitch:pitch);
        }

        private void StringLights(Vector3 from,Vector3 to,bool flags=false)
        {
            float length=(to-from).magnitude;
            int n=Mathf.Clamp(Mathf.RoundToInt(length/(flags ? .73f : 1.18f)),4,26);
            Vector3 last=from;
            for(int i=1;i<=n;i++)
            {
                float t=i/(float)n;
                Vector3 p=Vector3.Lerp(from,to,t)-Vector3.up*(4*t*(1-t)*Mathf.Min(length*.083f,1.7f));
                Beam(last,p,.032f,Truffle);
                Vector3 m=(last+p)*.5f;
                if(flags)
                {
                    int color=Bunting[i%Bunting.Length];
                    var a=_pivot+_basis*Vector3.Lerp(last,p,.08f);
                    var b=_pivot+_basis*Vector3.Lerp(last,p,.92f);
                    var c=_pivot+_basis*(m-new Vector3(-.055f,.63f,.17f));
                    Face(color,a,b,c);
                    Face(color,c,b,a);
                }
                else
                {
                    Box(m.x,m.y-.075f,m.z,.08f,.17f,.08f,Ink);
                    Drum(m.x,m.y-.31f,m.z,.104f,.077f,.19f,i%4==0 ? Ice:Warm,6);
                }
                last=p;
            }
        }

        private void Lamp(float x,float z)
        {
            float y=Ground(x,z);
            Drum(x,y-.12f,z,.24f,.16f,.66f,Ink,8);
            Drum(x,y+.52f,z,.119f,.069f,3.43f,Ink,8);
            Drum(x,y+3.88f,z,.15f,.36f,.16f,Gold,8);
            Drum(x,y+4.03f,z,.31f,.37f,.67f,Warm,8);
            Drum(x,y+4.7f,z,.48f,.11f,.34f,Teal,8);
            LightAt(x,y+4.1f,z);
        }

        private void Bench(float x,float z,float yaw)
        {
            Frame(x,z,yaw,Ground(x,z));
            foreach(int s in Sides)
            {
                Box(s*.84f,.23f,0,.11f,.44f,.65f,Ink);
                Box(s*.84f,.64f,-.31f,.1f,.98f,.11f,Ink,pitch:-10);
            }
            for(int i=0;i<3;i++) Box(0,.49f,-.2f+i*.205f,2.12f,.11f,.18f,Oak);
            for(int i=0;i<2;i++) Box(0,.82f+i*.23f,-.35f-.045f*i,2.12f,.19f,.105f,Wood,pitch:-10);
            Solid("Seat",new Vector3(0,.43f,0),new Vector3(2.1f,.86f,.65f));
            Frame();
        }

        private void Clock()
        {
            Frame(ClockSquare.x,ClockSquare.z,12);
            Drum(0,.085f,0,3.25f,3.2f,.21f,Stone,20);
            Drum(0,.29f,0,3,2.94f,.44f,Chalk,20);
            Drum(0,.734f,0,2.72f,2.72f,.02f,Aqua,20);
            Drum(0,.73f,0,1.61f,1.24f,1.1f,Teal,8);
            Box(0,5.01f,0,2.18f,7.26f,2.18f,Brick,true);
            Box(0,7.61f,0,3.42f,.27f,3.42f,Chalk);
            Box(0,9.2f,0,3.3f,3.14f,3.3f,Ink);
            foreach(int s in Sides)
            {
                Box(0,9.2f,s*1.67f,2.65f,2.65f,.09f,Lemon);
                Box(s*1.67f,9.2f,0,.09f,2.65f,2.65f,Lemon);
                Box(.34f,9.2f,s*1.74f,.82f,.15f,.09f,Ink);
                Box(0,9.66f,s*1.74f,.15f,1.04f,.09f,Ink);
                Box(s*1.74f,9.2f,.34f,.09f,.15f,.82f,Ink);
                Box(s*1.74f,9.66f,0,.09f,1.04f,.15f,Ink);
                foreach(int d in Sides) Box(s,4.65f,d,.31f,6.03f,.31f,Sand);
            }
            for(int i=0;i<4;i++) Box(0,2+i*1.36f,0,2.41f,.13f,2.41f,Terracotta);
            Box(0,10.82f,0,3.97f,.31f,3.97f,Gold);
            Drum(0,10.96f,0,2.86f,1.11f,2.95f,Teal,8);
            Drum(0,13.91f,0,1.15f,.93f,1.25f,Warm,8);
            Drum(0,15.16f,0,1.39f,.03f,1.34f,Jade,8);
            Drum(0,16.31f,0,.07f,.07f,1.51f,Ink,6);
            Box(.74f,17.36f,0,1.48f,.81f,.05f,Red);
            LightAt(0,6,0);
            Frame();
            foreach(var p in new Point[]{(-18,-17),(-3,-6),(-14,-21),(0,-14),(-17,-7),(-5,-22)})
            {
                Lamp(p.x,p.z);
                StringLights(At(p,4.7f),At(ClockSquare,7.5f),true);
            }
            Bench(-16,-12,92);
            Bench(-8,-20,-8);
        }
    }
}
