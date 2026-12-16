using UnityEngine;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        // The market runs uphill from the auction shed. Its tents face the
        // footpath, leaving the lane clear where it crosses the procession.
        private void Harbour()
        {
            Frame(-45.6f,-54.8f,-3);
            foreach (int s in Sides)
            {
                Box(s*3.65f,2.76f,0,.32f,5.52f,.34f,Teal,true);
                Box(s*3.65f,.54f,0,.62f,1.08f,.62f,Clay,bottom:false);
                Box(s*3.65f,4.92f,0,.53f,.21f,.53f,Gold);
                Drum(s*3.65f,5.45f,0,.36f,.11f,.57f,Gold,8);
                Beam(new Vector3(s*3.65f,2.8f,0),new Vector3(s*2.27f,4.22f,0),.23f,Teal);
                Box(0,4.79f,s*.19f,6.92f,.98f,.13f,Ink);
                Box(0,5.34f,s*.21f,7.68f,.11f,.22f,Mustard);
            }
            Box(0,4.16f,0,7.52f,.23f,.56f,Teal);
            Label(0,4.8f,-.28f,6.46f,.88f,"B E L L H A V E N");
            Label(0,4.8f,.28f,6.57f,.86f,"NETTER'S QUAY",1);
            StringLights(new Vector3(-3.5f,4,0),new Vector3(3.5f,4,0),true);
            LightAt(0,4.36f,-.81f);
            Frame();
            Stall(-51,-55,86,Red,"LATE CATCH");
            Stall(-41,-56,-80,Teal,"FRESH ICE");
            Stall(-48,-43,118,Delft,"SARDINES");
            Stall(-41,-46,-61,Mustard,"ORANGES");
            Stall(-37,-41,-55,Red,"LEMON ICE");
            Stall(-33,-35,-68,Teal,"JACK'S");
            foreach(var p in new Point[]{(-55,-54),(-40,-54),(-49,-44),(-36,-42),(-32,-34),(-41,-31)})
                Lamp(p.x,p.z);
            StringLights(At((-55,-54),4.67f),At((-49,-44),4.67f));
            StringLights(At((-40,-54),4.67f),At((-36,-42),4.67f));
            StringLights(At((-49,-44),4.67f),At((-36,-42),4.67f),true);
            StringLights(At((-36,-42),4.67f),At((-32,-34),4.67f));
            StringLights(At((-32,-34),4.67f),At((-41,-31),4.67f),true);
            Tables(-59,-42,18,Red);
            Tables(-75,-29,30,Teal);
            Bench(-73,-42,132);
            Frame(-97,-40,65);
            Drum(0,0,0,4.8f,4.3f,1.2f,Rock);
            Solid("West light",new Vector3(0,9,0),new Vector3(6.8f,18,6.8f));
            for(int i=0;i<6;i++)
            {
                float radius=3.64f-i*.277f;
                Drum(0,1.2f+i*3,0,radius,radius-.277f,3,i%2==0 ? Chalk:Red,14);
                Box(0,2.6f+i*3,radius-.16f,.76f,1.36f,.25f,Ink);
                Box(0,2.63f+i*3,radius,.51f,1.09f,.12f,i%2==0 ? Glass:Warm);
            }
            Drum(0,19.2f,0,2,3,.82f,Ink,14);
            Drum(0,20,0,1.73f,1.73f,2.6f,Lemon,12);
            Drum(0,22.6f,0,2.32f,.34f,2.36f,Red,12);
            Drum(0,24.9f,0,.23f,.06f,1.57f,Ink,6);
            for(int i=0;i<12;i++)
            {
                float a=Mathf.PI*i/6;
                Box(1.74f*Mathf.Cos(a),21.32f,1.74f*Mathf.Sin(a),.17f,2.74f,.17f,Ink);
                Box(2.72f*Mathf.Cos(a),20.6f,2.72f*Mathf.Sin(a),.09f,1.26f,.09f,Ink);
                Beam(new Vector3(2.72f*Mathf.Cos(a),21.2f,2.72f*Mathf.Sin(a)),
                    new Vector3(2.72f*Mathf.Cos(a+Mathf.PI/6),21.2f,2.72f*Mathf.Sin(a+Mathf.PI/6)),.09f,Ink);
            }
            // The moorings are beyond the rail, below the walkable quay.
            Pier(-80,-46,186,16);
            Pier(-87,-49,204,13);
            Boat(-76,-58,192,Teal);
            Boat(-84,-55,205,Red);
            Boat(-95,-64,233,Blue);
            Boat(-57,-1,85,Mustard);
            Boat(27,-6,273,Red);
            Boat(100,-69,-47,Teal);
            for(int i=0;i<17;i++)
            {
                Frame(-95+Noise(33+i)*49,-64+Noise(17+i)*31,Noise(i)*154,8+Noise(123+i)*14);
                foreach(int s in Sides)
                {
                    Beam(Vector3.zero,new Vector3(s*.38f,.21f,.08f),.107f,Chalk);
                    Beam(new Vector3(s*.38f,.21f,.08f),new Vector3(s*.75f,.13f,.22f),.076f,Chalk);
                }
            }
        }

        private void Pier(float x,float z,float yaw,int length)
        {
            Frame(x,z,yaw);
            for(int i=0;i<length*2;i++) Box(0,-1.29f,i*.5f,2.7f,.22f,.486f,i%5==0 ? Sand:Oak);
            for(int i=0;i<=length;i+=3)
                foreach(int s in Sides) Drum(1.23f*s,-3,i,.18f,.19f,2.51f,Wood,7);
        }

        private void Boat(float x,float z,float yaw,int hull)
        {
            Frame(x,z,yaw,-2.62f);
            Box(0,.43f,-.6f,3.4f,1.14f,6.75f,hull);
            Box(0,1,-.6f,3.52f,.23f,6.85f,Chalk);
            Box(0,1.14f,-1.1f,3.19f,.07f,5.65f,Wood);
            foreach(int s in Sides)
            {
                var a=WorldPoint(s*1.7f,-.14f,2.75f);
                var b=WorldPoint(s*1.7f,1.04f,2.75f);
                var c=WorldPoint(0,1.17f,5.16f);
                var d=WorldPoint(0,-.14f,4.74f);
                Face(hull,a,b,c,d); Face(hull,d,c,b,a);
                var e=WorldPoint(0,1.04f,2.75f);
                Face(Canvas,b,c,e); Face(Canvas,e,c,b);
                Beam(b,c,.21f,Chalk);
            }
            Box(0,1.79f,.84f,2.72f,1.45f,2.42f,Chalk);
            Box(0,2.78f,.84f,2.55f,.69f,2.29f,Glass);
            Box(0,3.2f,.84f,2.97f,.22f,2.57f,hull);
            Drum(0,1,-.72f,.1f,.07f,5.89f,Ink,7);
            Box(.63f,6.44f,-.72f,1.23f,.59f,.05f,Gold);
            foreach(int s in Sides)
            {
                Beam(new Vector3(0,5.72f,-.72f),new Vector3(s*1.55f,1,-3.7f),.047f,Ink);
                Box(s*1.32f,2.8f,.81f,.09f,.81f,.1f,Chalk);
                for(int i=0;i<4;i++)
                    Drum(s*1.82f,.44f,-3+i*1.65f,.16f,.15f,.73f,i%2==0 ? Copper:Chalk,6);
            }
        }

        private void Stall(float x,float z,float yaw,int c,string name)
        {
            Frame(x,z,yaw,Ground(x,z));
            Box(0,.56f,.26f,3.38f,1.08f,1.41f,Wood,true);
            Box(0,1.09f,.25f,3.57f,.12f,1.55f,Sand);
            foreach(int s in Sides)
            {
                Box(s*1.64f,1.53f,-.28f,.09f,3.1f,.09f,Ink);
                for(int i=-4;i<=4;i++)
                    Box(i*.431f,2.88f,s*.71f,.431f,.13f,1.61f,i%2==0?c:Chalk,pitch:s*21);
            }
            for(int i=-4;i<=4;i++)
                Box(i*.431f,2.45f,1.42f,.431f,.38f,.12f,i%2==0?c:Chalk);
            Box(0,2.43f,1.49f,2.13f,.47f,.1f,Ink);
            Label(0,2.43f,1.56f,1.94f,.37f,name,1);
            bool catchOfDay=name=="LATE CATCH" || name=="SARDINES" || name=="FRESH ICE";
            for(int row=-1;row<=1;row++)
            {
                Box(row*1.1f,1.24f,.26f,1,.22f,1.18f,Oak);
                if(catchOfDay)
                {
                    Box(row*1.1f,1.36f,.26f,.89f,.1f,1.08f,Chalk);
                    for(int j=0;j<3;j++)
                    {
                        float u=row*1.1f+(j-1)*.29f;
                        Box(u,1.47f,.32f,.18f,.13f,.59f,j%2==0?Powder:Denim);
                        Box(u,1.44f,-.04f,.22f,.08f,.21f,Sky,yaw:45);
                        Box(u,1.54f,.49f,.064f,.028f,.07f,Ink);
                    }
                }
                else for(int j=0;j<6;j++)
                {
                    float u=row*1.1f-.31f+j%3*.31f,v=j/3*.37f+.08f;
                    int fruit=name=="ORANGES"?Copper:name=="CIDER"?Red:row<0?Gold:row>0?Apple:Red;
                    Drum(u,1.34f,v,.133f,.1f,.18f,fruit,6);
                    if(j%2==0) Box(u,1.54f,v,.143f,.045f,.069f,Leaf,roll:25);
                }
            }
            LightAt(0,2.38f,.8f);
            Frame();
        }

        private void Tables(float x,float z,float yaw,int c)
        {
            Frame(x,z,yaw,Ground(x,z));
            foreach(int side in Sides)
            {
                float a=side*1.93f;
                Drum(a,.04f,0,.17f,.09f,.77f,Slate,7);
                Drum(a,.8f,0,.89f,.89f,.12f,Chalk,10);
                Drum(a,.9f,0,.044f,.044f,1.83f,Wood,6);
                Solid("Cafe table",new Vector3(a,.54f,0),new Vector3(1.32f,1.08f,1.32f));
                for(int j=0;j<12;j++)
                {
                    float u=Mathf.PI*j/6, v=u+Mathf.PI/6;
                    Vector3 p=WorldPoint(a,3.04f,0),
                        b=WorldPoint(a+1.59f*Mathf.Cos(u),2.47f,1.59f*Mathf.Sin(u)),
                        d=WorldPoint(a+1.59f*Mathf.Cos(v),2.47f,1.59f*Mathf.Sin(v));
                    int tile=j%2==0 ? c:Chalk;
                    Face(tile,p,d,b);
                    Face(tile,p,b,d);
                    Face(tile,b,d,d-Vector3.up*.24f,b-Vector3.up*.24f);
                }
                foreach(int s in Sides)
                {
                    Box(a,.49f,s*1.28f,.56f,.1f,.55f,c);
                    Box(a,.84f,s*1.52f,.52f,.84f,.11f,c);
                    Box(a,.25f,s*1.29f,.18f,.52f,.21f,Ink);
                    Drum(a+.25f,.92f,s*.46f,.095f,.11f,.17f,Brick,6);
                }
            }
            Frame();
        }
    }
}
