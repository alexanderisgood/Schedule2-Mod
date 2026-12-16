using UnityEngine;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        // Only the two hubs and cabin hinges move. All colliders remain static.
        private Transform _rim=null!, _sails=null!;
        private MeshRenderer _rimView=null!, _sailView=null!;
        private readonly Transform[] _cabs = new Transform[14];
        private const float WheelRadius=13.3f;
        private static readonly Quaternion WheelFacing=Quaternion.Euler(0,56,0);
        private static readonly Quaternion MillFacing=Quaternion.Euler(0,138,0);
        internal void Animate(float seconds,bool visibleOnly=false)
        {
            if(_rim==null || _sails==null) return;
            if (!visibleOnly || _rimView.isVisible)
            {
                float phase=seconds%120*3;
                _rim.localRotation=WheelFacing*Quaternion.Euler(0,0,phase);
                var upright=Quaternion.Euler(0,0,-phase);
                foreach(var cab in _cabs) cab.localRotation=upright;
            }
            if (!visibleOnly || _sailView.isVisible)
                _sails.localRotation=MillFacing*Quaternion.Euler(0,0,18-seconds%30*12);
        }

        private static Vector3 Rim(int i,float radius,float z=0)
        {
            float a=i*Mathf.PI/28;
            return new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius,z);
        }

        private void Neon()
        {
            // Build the wheel around the origin so rotating its parent keeps
            // every gondola on the track without moving the scenery mesh.
            for(int i=0;i<56;i++)
            {
                foreach(int s in Sides)
                {
                    float z=s*1.35f;
                    Beam(Rim(i,WheelRadius,z),Rim(i+1,WheelRadius,z),.23f,Chalk);
                    Beam(Rim(i,11.97f,z),Rim(i+1,11.97f,z),.15f,Magenta);
                    Beam(Rim(i,(i&1)==0?11.97f:WheelRadius,z),Rim(i+1,(i&1)==0?WheelRadius:11.97f,z),.116f,Gold);
                    var bulb=Rim(i,WheelRadius,s*1.51f);
                    Box(bulb.x,bulb.y,bulb.z,.29f,.29f,.28f,i%2==0 ? Pink:Lemon);
                    if(i%4==0)
                    {
                        Beam(Rim(i,12,z),Rim(i,0,z*.73f),.21f,Teal);
                        Beam(Rim(i,11.9f,z),Rim(i+4,1.4f,z),.08f,Chalk);
                    }
                }
                if(i%4==0) Beam(Rim(i,WheelRadius,-1.47f),Rim(i,WheelRadius,1.47f),.22f,Ink);
            }
            _rim=Flush("Saltwater wheel",moving:true);
            _rimView=_rim.GetComponent<MeshRenderer>();
            _rim.localPosition=At(Wheel,17.48f);
            for(int i=0;i<_cabs.Length;i++)
            {
                int c=Bunting[i%Bunting.Length];
                Box(0,-1.93f,0,1.86f,.87f,1.83f,c);
                Box(0,-1.43f,0,1.92f,.16f,1.89f,Chalk);
                Box(0,-.53f,0,2.09f,.18f,2.18f,c);
                Box(0,-.36f,0,1.62f,.17f,1.71f,Chalk);
                foreach(int s in Sides)
                {
                    Box(0,-.3f,s*.89f,.14f,.56f,.12f,Ink);
                    foreach(int t in Sides) Box(t*.8f,-1,s*.81f,.09f,.97f,.09f,Ink);
                }
                var cab=Flush("Gondola",moving:true);
                cab.SetParent(_rim,false);
                cab.localPosition=Rim(i*4,WheelRadius);
                _cabs[i]=cab;
            }
            Frame(Wheel.x,Wheel.z,56);
            Box(0,.63f,0,14,1.25f,7.6f,Teal,true);
            Box(0,1.28f,0,14.2f,.11f,7.83f,Gold);
            Box(0,1.12f,0,14.18f,.12f,7.79f,Ice);
            Box(0,17.48f,0,2.8f,2.8f,5.71f,Ink);
            foreach(int s in Sides)
            {
                foreach(int t in Sides)
                {
                    Beam(new Vector3(t*5.6f,1,s*3.5f),new Vector3(0,17.48f,s*2.31f),.64f,Red);
                    Beam(new Vector3(t*5.6f,1,s*3.89f),new Vector3(0,17.48f,s*2.7f),.096f,Lemon);
                }
                Box(0,17.48f,s*2.93f,2.67f,2.67f,.26f,Pink,roll:45);
                Box(0,17.48f,s*3.1f,1.42f,1.42f,.18f,Lemon,roll:45);
            }
            Frame();
            Pier(105.5f,-40,105,12);
            Stall(93,-29,-105,Magenta,"TICKETS");
            Stall(79,-56,-44,Red,"SALT TAFFY");
            Stall(61,-67,-6,Blue,"SHAVED ICE");
            Tables(62,-48,68,Magenta);
            Tables(33,-52,5,Teal);
            Tables(29,-20,37,Red);
            foreach(var p in new Point[]{(57,-29),(49,-34),(57,-44),(51,-47),(61,-53),(54,-55),(65,-64),(85,-25),(88,-43)})
                Lamp(p.x,p.z);
            StringLights(At((57,-29),4.68f),At((49,-34),4.68f),true);
            StringLights(At((49,-34),4.68f),At((57,-44),4.68f));
            StringLights(At((57,-44),4.68f),At((51,-47),4.68f),true);
            StringLights(At((51,-47),4.68f),At((61,-53),4.68f));
            StringLights(At((61,-53),4.68f),At((54,-55),4.68f),true);
            // Scallop shell bandstand at the end of the lower lane.
            Frame(19,-80,8);
            Drum(0,0,0,6.4f,6.36f,.96f,Plum,16);
            Drum(0,.91f,0,6.39f,6.41f,.16f,Pink,16);
            Solid("Bandstand",new Vector3(0,.51f,0),new Vector3(10.6f,1.05f,9));
            for(int i=-6;i<=6;i++)
            {
                float a=i*.219f;
                // Folded shell, each strip uses the preceding strip's edge.
                Vector3 Shell(float t,float z,float r) => WorldPoint(Mathf.Sin(t)*r,1+Mathf.Cos(t)*r,z);
                var centre=WorldPoint(0,1,-1.45f);
                var left=Shell(a-.1095f,-2,7.28f);
                var right=Shell(a+.1095f,-2,7.28f);
                var tip=Shell(a,-1.45f,7.68f);
                Face(Blush,centre,tip,left);
                Face(Magenta,centre,right,tip);
                Face(Blush,left,tip,centre);
                Face(Magenta,tip,right,centre);
                Box(Mathf.Sin(a)*7.4f,1+Mathf.Cos(a)*7.4f,-1.45f,.57f,.57f,.43f,Lemon,roll:-a*57.296f);
            }
            Box(0,3.9f,-.9f,6.6f,1.71f,.35f,Ink);
            Label(0,3.9f,-.69f,6.2f,1.37f,"THE SHELL",1);
            foreach(int s in Sides)
            {
                Box(s*4,1.97f,.62f,1.09f,1.91f,1,Ink);
                Box(s*4,1.96f,1.14f,.83f,1.46f,.08f,Slate);
                Drum(s*1.3f,1.07f,1.15f,.14f,.04f,1.53f,Steel,6);
                Box(s*1.3f,2.61f,1.16f,.16f,.15f,.41f,Ink);
            }
            LightAt(0,4.2f,1.1f);
        }

        private void Hill()
        {
            // The old mill on the ridge is visible all the way to the harbour.
            Vector3 hub=At(Mill,11.7f)+MillFacing*Vector3.forward*3.55f;
            for(int i=0;i<4;i++)
            {
                float theta=i*Mathf.PI/2;
                Vector3 arm=new Vector3(Mathf.Sin(theta),Mathf.Cos(theta),0);
                Vector3 side=new Vector3(arm.y,-arm.x,0);
                Beam(Vector3.zero,arm*9.22f,.24f,Wood);
                Beam(arm*2.8f+side*1.48f,arm*9.2f+side*1.48f,.13f,Oak);
                for(int j=0;j<=9;j++)
                {
                    Vector3 start=arm*(2.79f+j*.71f);
                    Beam(start,start+side*1.6f,.117f,Wood);
                    if(j<2 || j==9) continue;
                    Vector3 end=start+side*1.39f;
                    Face(Chalk,start,end,end+arm*.64f,start+arm*.64f);
                    Face(Chalk,start,start+arm*.64f,end+arm*.64f,end);
                }
            }
            Box(0,0,0,1.17f,1.17f,.97f,Red,roll:45);
            _sails=Flush("Mill sails",moving:true);
            _sailView=_sails.GetComponent<MeshRenderer>();
            _sails.localPosition=hub;
            Animate(0);
            Frame(Mill.x,Mill.z,138,Ground(Mill.x,Mill.z));
            Drum(0,-.03f,0,4.1f,2.32f,12.35f,Chalk,12);
            Drum(0,12.27f,0,3.09f,.34f,3.13f,Rust,12);
            Drum(0,15.4f,0,.18f,.14f,1.87f,Teal,6);
            Solid("Windmill",new Vector3(0,6,0),new Vector3(6.25f,12,6.25f));
            Box(0,1.54f,4.02f,1.86f,3.07f,.32f,Wood);
            Box(0,11.68f,2.82f,.67f,.7f,1.76f,Ink);
            for(int i=0;i<6;i++)
            {
                float a=i*Mathf.PI/3;
                Box(Mathf.Sin(a)*3.33f,5,Mathf.Cos(a)*3.33f,.84f,1.83f,.26f,Teal,yaw:i*60);
            }
            Drum(0,7.22f,0,3.21f,3.18f,.43f,Brick,12);
            Frame();
            Stall(-58,49,178,Apple,"CIDER");
            Stall(-34,39,-15,Red,"BAKERY");
            Tables(-69,49,72,Gold);
            Bench(-43,60,4);
            Bench(-31,22,-131);
            Bench(-61,17,-128);
            Lamp(-64,52);
            Lamp(-48,50);
            Lamp(-37,42);
            Lamp(-42,50);
            Lamp(-69,38);
            StringLights(At((-37,42),4.68f),At((-42,50),4.68f),true);
            StringLights(At((-64,52),4.68f),At((-48,50),4.68f));
            for(int j=0;j<4;j++)
            {
                Point corner=(-64+j*1.5f,20+j*2.62f);
                Point end=corner+new Point(19-j,1.26f);
                for(int i=0;i<16;i++)
                {
                    Point p=corner+(end-corner)*(i/16f);
                    Point q=corner+(end-corner)*((i+1)/16f);
                    bool light = Noise(i+j*141)<.45f;
                    Beam(At(p,.25f),At(q,.25f),light ? .49f : .53f,light ? Pebble:Rock);
                    Drum(p.x,Ground(p.x,p.z)+.4f,p.z,.7f,.47f,.53f,(i+j)%3==0 ? Apple:Leaf,7);
                }
            }
        }

        private void Works()
        {
            Frame(43,77,-7);
            Box(0,4,0,21,8,8,Brick,true,finish:Finish.Warehouse,bottom:false);
            for(int i=-2;i<=2;i++)
            {
                Box(4*i,4.31f,-4,3.38f,4.81f,.16f,Ink);
                for(int r=0;r<3;r++) Box(4*i,3.04f+r*1.26f,-4.11f,3.1f,.98f,.09f,r==1?Powder:Glass);
                Box(i*4,8.48f,0,4.11f,.3f,8.5f,Tile,roll:17);
                Box(4*i,8.52f,-4,3.9f,1.01f,.23f,Slate);
            }
            Box(0,7.65f,-4.21f,13.7f,2,.26f,Truffle);
            Label(0,7.65f,-4.37f,12.78f,1.76f,"BELL   IRON   CO.");
            foreach(int s in Sides)
            {
                float x=s*6;
                Drum(x,8,0,2.14f,1.75f,6,Rust,12);
                for(int k=0;k<5;k++)
                    Drum(x,14+k*3,0,1.75f-.11f*k,1.64f-.11f*k,3,k%2==1 ? Chalk:Brick,12);
                Drum(x,29,0,1.44f,1.44f,.56f,Ink,12);
                Drum(x,29.55f,0,.98f,.98f,.06f,Truffle,12);
                Drum(x,29.61f,0,.26f,.22f,.24f,Pink,7);
            }
            // Yellow lattice derrick over the end of the siding.
            Frame(94,27,41);
            Box(0,1.3f,0,5.44f,2.6f,5.44f,Tile,true);
            foreach(int s in Sides)
            {
                foreach(int t in Sides)
                    Beam(new Vector3(s*2,2,t*2),new Vector3(s*.94f,17,t*.94f),.47f,Gold);
                for(int k=0;k<6;k++)
                {
                    int t=k%2==1 ? -1:1;
                    float r=2-k*.17f;
                    Beam(new Vector3(s*r,k*2.5f+2,t*r),new Vector3(s*(r-.17f),k*2.5f+4.5f,-t*(r-.17f)),.23f,Mustard);
                    Beam(new Vector3(t*r,k*2.5f+2,s*r),new Vector3(-t*(r-.17f),k*2.5f+4.5f,s*(r-.17f)),.23f,Gold);
                }
                Beam(new Vector3(0,24,s),new Vector3(-18,17.7f,s),.14f,Ink);
                Beam(new Vector3(0,24,s),new Vector3(7,17.7f,s),.14f,Ink);
                Box(-5,17,s,27,.33f,.27f,Gold);
                Box(-5,18.8f,s,27,.27f,.23f,Gold);
                for(int i=0;i<14;i++) Box(i*1.87f-17.38f,17.9f,s,.19f,2.6f,.2f,Gold,roll:i%2==1 ? 45:-45);
            }
            Box(0,20.5f,0,1.37f,7.2f,1.56f,Gold);
            Box(6.65f,16.1f,0,3.41f,3.08f,2.72f,Slate);
            Box(-2.86f,15.67f,0,2.53f,2.41f,2.77f,Mustard);
            Box(-2.88f,15.82f,-1.41f,2.11f,1.72f,.11f,Glass);
            Box(-14,13.1f,0,.083f,7.8f,.11f,Ink);
            Box(-14,9.11f,0,.64f,.63f,.75f,Gold);
            Frame(0,68,11);
            foreach(int s in Sides)
            foreach(int t in Sides)
            {
                Beam(new Vector3(s*2.93f,0,t*2.93f),new Vector3(s*2.52f,9,t*2.52f),.37f,Rust);
                Beam(new Vector3(-s*2.93f,0,t*2.93f),new Vector3(s*2.52f,9,t*2.52f),.21f,Slate);
            }
            Solid("Water tower",new Vector3(0,5,0),new Vector3(5.75f,10,5.75f));
            Drum(0,8.7f,0,4.52f,4.52f,.58f,Ink,14);
            Drum(0,9.28f,0,4.19f,4.19f,6.58f,Teal,14);
            Drum(0,15.86f,0,4.58f,.14f,2.22f,Tile,14);
            Box(0,12.41f,-4.09f,6.63f,2.36f,.29f,Ink);
            Label(0,12.41f,-4.27f,6.23f,1.88f,"UNION");
            Container(81,23,-28,Teal,false);
            Container(15,11,108,Red,false);
            int[] freight = { Red, Blue, Delft, Mustard, Teal, Red };
            for (int i=0; i<FreightStops.Length; i++)
            {
                var (centre, forward) = FreightCar(i);
                Container(centre.x,centre.z,Bearing(forward),freight[i],true);
            }
            var track = Streets[12].Path;
            Buffers(track[0],track[1]);
            Buffers(track[^1],track[^2]);
            Frame();
            Tables(14,31,8,Gold);
            Tables(43,59,84,Red);
            StringLights(At((9,35),7),At((8,32),6));
            Bench(58,23,131);
            Bench(6,37,-81);
        }

        private void Buffers(Point end,Point next)
        {
            Frame(end.x,end.z,Bearing(next-end));
            Box(0,.91f,.39f,2.43f,.31f,.32f,Red,true);
            foreach(int side in Sides)
            {
                float x=side*.715f;
                Beam(new Vector3(x,.08f,.05f),new Vector3(x,.91f,.39f),.17f,Ink);
                Beam(new Vector3(x,.08f,1.32f),new Vector3(x,.91f,.39f),.17f,Ink);
                Box(x,.91f,.6f,.44f,.26f,.22f,Steel);
                Box(side*.27f,.91f,.557f,.18f,.27f,.027f,Chalk,roll:-19*side);
            }
        }

        private void Container(float x,float z,float angle,int c,bool onTrack)
        {
            Frame(x,z,angle);
            if (onTrack)
            {
                Box(0,.819f,0,3.17f,.233f,8.48f,Ink);
                Solid("Freight car",new Vector3(0,2,0),new Vector3(3.17f,4,8.48f));
                foreach(int s in Sides)
                {
                    Box(0,.553f,s*2.49f,1.34f,.47f,.84f,Slate);
                    foreach(int side in Sides)
                    {
                        Box(side*1.59f,.826f,s*3.58f,.031f,.106f,.58f,Gold);
                        WheelSet(side,s*2.49f);
                    }
                }
                Frame(x,z,angle,.93f);
            }
            Box(0,1.54f,0,3.07f,3.07f,7.91f,c,!onTrack);
            foreach(int s in Sides)
            {
                for(int j=0;j<13;j++) Box(1.56f*s,1.5f,-3.6f+j*.6f,.082f,2.81f,.14f,Ink);
                Box(0,1.5f,3.99f*s,2.82f,2.75f,.08f,Tile);
                Box(0,1.5f,4.07f*s,.19f,2.83f,.09f,Steel);
                foreach (int door in Sides)
                {
                    Box(door*.98f,1.5f,4.055f*s,.065f,2.74f,.09f,Steel);
                    Box(door*.74f,1.06f,4.1f*s,.57f,.086f,.068f,Ink);
                }
                Box(.53f*s,2.28f,4.048f*s,.49f,.49f,.057f,Gold,roll:45);
                Box(.53f*s,2.28f,4.077f*s,.28f,.28f,.032f,Ink,roll:45);
                Box(s*1.607f,2.34f,-2.37f,.039f,.61f,1.39f,Chalk);
                for(int i=0;i<3;i++) Box(s*1.636f,2.34f,-2.72f+i*.36f,.021f,.39f,.22f,c,pitch:22);
            }
            Box(0,3.13f,0,3.13f,.14f,8.02f,Slate);
        }

        private void WheelSet(int side,float z)
        {
            Vector3 hub = WorldPoint(.86f*side,.425f,z), axis = _basis*Vector3.right*(side*.28f);
            Vector3 prev = Vector3.up*.33f;
            for(int j=1;j<=8;j++)
            {
                float a = side*j*Mathf.PI/4;
                Vector3 next = _basis * new Vector3(0,Mathf.Cos(a)*.33f,Mathf.Sin(a)*.33f);
                Face(Slate,hub,hub+prev,hub+next);
                Face(Ink,hub-axis,hub+next-axis,hub+prev-axis);
                Face(Ink,hub+prev,hub+prev-axis,hub+next-axis,hub+next);
                prev=next;
            }
            Box(side*.879f,.425f,z,.091f,.214f,.214f,Steel,pitch:45);
        }
    }
}
