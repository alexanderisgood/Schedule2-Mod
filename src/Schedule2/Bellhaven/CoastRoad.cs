using System;
using UnityEngine;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        private static Vector3 Lane(float x, float across = 0, float above = 0) =>
            new(x-X, RoadHeight(x)-Y+above, RoadZ(x)-Z+across);

        // Shared edges at every station keep the tyres and feet on one continuous
        // surface. Markings, light housings and coping never enter the collision mesh.
        private void CoastRoad(Func<float,float> ridgeHeight)
        {
            const float edge = RoadHalfWidth;
            Frame();
            for (float a=RoadStart; a<QuayX;)
            {
                float b=Mathf.Floor(a)+1;
                // The native asphalt ends at V=0 with U increasing north.
                // Keep its phase over the dip and right out to the quay.
                float va=AsphaltV(a-RoadStart), vb=AsphaltV(b-RoadStart);
                Quad(Road,Finish.Asphalt,Lane(a,-LaneEdge),Lane(a,LaneEdge),Lane(b,LaneEdge),Lane(b,-LaneEdge),
                    new Vector2(0,va),new Vector2(1,va),new Vector2(1,vb),new Vector2(0,vb));
                foreach (int side in Sides)
                {
                    float z=side*LaneEdge;
                    float i=side<0 ? -edge : LaneEdge, o=side<0 ? -LaneEdge : edge;
                    float h=Kerb(a), k=Kerb(b);
                    // Choose individual squares from the pavement atlas, without
                    // letting interpolation bleed into the adjacent rectangles.
                    float u=(int)a%2==0 ? .0054f : .3388f;
                    float v=(int)a%4<2 ? .3515f : .6721f;
                    float end=u+.3098f*(b-a), top=v+.3098f;
                    Quad(Paving,Finish.Pavement,Lane(a,i,h),Lane(a,o,h),Lane(b,o,k),Lane(b,i,k),
                        new Vector2(u,v),new Vector2(u,top),new Vector2(end,top),new Vector2(end,v));
                    var p=Lane(a,z); var q=Lane(b,z);
                    var left=Lane(a,z,h); var right=Lane(b,z,k);
                    if (side<0) Face(Stone,p,q,left);
                    else Face(Stone,p,left,q);
                    if (k>0)
                    {
                        if (side<0) Face(Stone,left,q,right);
                        else Face(Stone,left,right,q);
                    }
                }
                a=b;
            }
            _deck!.Collect(_batches);
            Flush("Manor road • carriageway",false);

            for (float a=RoadStart; a<QuayX;)
            {
                float b=Mathf.Floor(a)+1;
                float Wall(float x) => a<Portal ? 5.65f-RoadHeight(x) : a<BridgeStart ? Headroom : 1.25f;
                foreach (int side in Sides)
                {
                    float z=side*edge;
                    var p=Lane(a,z); var q=Lane(b,z);
                    var u=p+Vector3.up*Wall(a); var v=q+Vector3.up*Wall(b);
                    int wall=a<Portal ? Stone : a<BridgeStart ? Tile : Teal;
                    var finish=a<BridgeStart ? Finish.Tunnel : Finish.Paint;
                    if (side<0) Face(wall,p,q,v,u,finish);
                    else Face(wall,p,u,v,q,finish);
                }
                if (a>=Portal && a<BridgeStart) Face(Tar,Lane(a,edge,Headroom),Lane(a,-edge,Headroom),
                    Lane(b,-edge,Headroom),Lane(b,edge,Headroom),Finish.Tunnel);
                a=b;
            }
            Flush("Manor road • tunnel lining",false,true);

            for (float a=RoadStart; a<QuayX;)
            {
                float b=Mathf.Min(Mathf.Floor(a)+1,QuayX);
                void Stripe(float z,float h,float dz,float dh,int c)
                {
                    Face(c,Lane(a,z,h),Lane(a,z+dz,h+dh),Lane(b,z+dz,h+dh),Lane(b,z,h));
                }
                if (!Available(Finish.Asphalt) && (int)a%5<2) Stripe(-.062f,.016f,.124f,0,Cream);
                foreach (int s in Sides)
                {
                    if (!Available(Finish.Asphalt)) Stripe(2.87f*s-.06f,.014f,.12f,0,Chalk);
                    // Low reflectors on the kerb, away from the vehicle lanes.
                    if (a>=Portal && a<BridgeStart && (int)a%6==0)
                    {
                        var light=Lane(a,3.1f*s,Kerb(a)+.014f);
                        Box(light.x,light.y,light.z,.22f,.034f,.09f,Warm);
                    }
                    if (a<BridgeStart)
                    {
                        float side=s*(edge-.018f);
                        Stripe(side,s==1 ? .42f:.88f,0,s*.46f,Teal);
                        Stripe(side,s==1 ? .91f:1f,0,s*.09f,(int)a%6==0 ? Ice : Mint);
                        Stripe(side,s==1 ? 0:.24f,0,s*.24f,Slate);
                    }
                }
                a=b;
            }

            // Keep the open cut fenced to grade on both sides of the manor road.
            foreach (int s in Sides)
            {
                float z=StartZ-Z+s*(edge+.15f);
                Box(153.25f-X,.77f,z,13.5f,1.58f,.26f,Stone,true);
                Box(153.25f-X,1.58f,z,13.54f,.15f,.31f,Teal);
                for (float x=147;x<160;x+=3)
                    Box(x-X,1.61f,z,.19f,.12f,.35f,Warm);
            }

            for (int x=(int)Portal+3;x<BridgeStart;x+=7)
            {
                var p=Lane(x);
                float yaw=90-Mathf.Atan2(RoadZ(x+1)-RoadZ(x-1),2)*Mathf.Rad2Deg;
                Frame(p.x,p.z,yaw,p.y);
                foreach (int s in Sides)
                {
                    Box(s*4.18f,2.04f,0,.17f,4.13f,.2f,Steel);
                    Box(s*3.86f,3.76f,0,.16f,1.03f,.24f,Steel,roll:s*43);
                    Box(s*3.72f,3.87f,0,.15f,.19f,1.64f,Ice);
                    Box(s*4.07f,.63f,0,.08f,.41f,.13f,Warm);
                }
                if ((x-163)%28==14)
                {
                    foreach (int s in Sides)
                    {
                        // Each side faces oncoming traffic in its own lane.
                        Box(3.61f*s,2.64f,0,.94f,1.09f,.1f,Teal);
                        Box(3.61f*s,3.19f,0,1,.08f,.15f,Gold);
                        int metres=s==1 ? (int)BridgeStart-x : x-(int)Portal;
                        Label(3.61f*s,2.64f,-s*.062f,.84f,.83f,
                            (s==1 ? "QUAY" : "MANOR")+"\n"+metres+" m",-s);
                    }
                }
                Box(0,4.12f,0,8.42f,.16f,.22f,Steel);
                Box(0,3.99f,0,2.16f,.09f,.24f,Warm);
                LightAt(0,3.61f,0);
            }
            Frame();
            // Grade-level markers are visible before the driver reaches the dip.
            foreach(int s in Sides)
            {
                Frame(149-X,StartZ-Z+s*(edge+.15f),90);
                Box(0,2.18f,0,.14f,1.63f,.16f,Teal);
                Box(0,3.16f,0,.86f,.86f,.13f,Gold,roll:45);
                Box(0,3.16f,-.08f,.73f,.73f,.09f,Ink,roll:45);
                Box(0,3.16f,-.14f,.13f,.53f,.05f,Lemon);
                foreach(int k in Sides)
                    Box(k*.106f,3.31f,-.14f,.12f,.34f,.05f,Lemon,roll:k*44);
            }
            Flush("Manor road • guide lights");
            Mouth(Portal,-1,"BELLHAVEN");
            Mouth(BridgeStart,1,"HYLAND POINT");
            Frame();
            float middle=(BridgeStart+QuayX)*.5f-X;
            float span=QuayX-BridgeStart;
            Box(middle,-.39f,QuayZ-Z,span,.76f,9.08f,Slate);
            foreach (int s in Sides)
            {
                float z=QuayZ-Z+s*(edge+.15f);
                Box(middle,.63f,z,span,1.26f,.26f,Teal);
                Box(middle,1.25f,z,span+.06f,.13f,.35f,Chalk);
                Box(middle,.93f,z+s*.16f,span,.11f,.06f,Gold);
                for (int n=0;n<=4;n++)
                {
                    float x=BridgeStart-X+n*span/4;
                    Box(x,.55f,z,.38f,2,.47f,Stone);
                    Box(x,1.59f,z,.46f,.14f,.54f,Gold);
                    if (n%2==1) Drum(x,-3.2f,z,.54f,.43f,2.93f,Rock,8);
                    if (n!=4) continue;
                    Box(x,2.15f,z,.26f,1.08f,.26f,Ink);
                    Box(x,2.93f,z,.43f,.69f,.43f,Warm);
                    Box(x,3.31f,z,.62f,.13f,.62f,Teal);
                    LightAt(x,3.02f,z);
                }
            }
            StringLights(new Vector3(QuayX-X,6.97f,QuayZ-Z-edge),
                new Vector3(QuayX-X,6.97f,QuayZ-Z+edge),true);
            foreach (int s in Sides)
                Box(QuayX-X,5.16f,QuayZ-Z+s*edge,.09f,3.64f,.09f,Teal);
            Flush("West light bridge");
            Cliffs(ridgeHeight);
            Frame();
        }

        private void Mouth(float x,int front,string name)
        {
            var p=Lane(x);
            Frame(p.x,p.z,90,p.y);
            // A level lintel closes the cut where the sloping liner meets the hillside.
            float top=front<0 ? 6-RoadHeight(x) : 6.6f;
            foreach (int s in Sides)
            {
                Box(s*4.89f,top*.5f,0,1.16f,top+.14f,1.24f,Stone);
                Box(s*4.61f,2.17f,front*.66f,.48f,4.33f,.15f,Teal);
                for (int i=0;i<5;i++) Box(s*4.61f,.49f+i*.75f,front*.75f,.33f,.21f,.06f,Ice);
            }
            Box(0,(Headroom+top)*.5f,0,10.8f,top-Headroom+.04f,1.22f,Stone,true);
            Box(0,top,0,11.24f,.26f,1.42f,Chalk);
            Box(0,5.34f,front*.65f,8.88f,1.55f,.21f,Teal);
            Box(0,6.12f,front*.68f,8.98f,.11f,.28f,Gold);
            Label(0,5.34f,front*.78f,8.27f,1.05f,name,front);
            LightAt(0,3.7f,front*1.57f);
            if (front<0)
            {
                // Seal the short gap behind the portal up to the first intact terrain cell.
                Box(0,top-.37f,1.2f,10.5f,.54f,2.52f,Moss,true);
                Box(0,top-1.39f,2.44f,9.8f,2.54f,.12f,Stone);
            }
        }
    }
}
