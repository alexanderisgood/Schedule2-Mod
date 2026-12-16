using UnityEngine;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        internal GameObject? CornerCounter { get; private set; }
        private static readonly int[] Packs = { Ice, Magenta, Lilac, Lemon, Pink, Mint, Blush, Sky };

        // Illuminated discs in the plane of a shop sign.
        private void Roundel(float x,float y,float z,float radius,int color)
        {
            var c = WorldPoint(x,y,z);
            var first = _basis*Vector3.right*radius;
            var prev = first;
            for (int i=1; i<=12; i++)
            {
                float angle = i*Mathf.PI/6;
                var next = i==12 ? first : _basis*new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0)*radius;
                Face(color,c,c+prev,c+next);
                prev = next;
            }
        }

        private void PuffsFront()
        {
            ReserveBusiness(Puffs, PuffsName);
            // Wrap the native shop's upper band. Leave the sale sign, steps,
            // doors and the entire back office to the property controller.
            void Band(float y,float height,float depth,int color)
            {
                foreach (int side in Sides)
                {
                    Box(0,y,-4+side*(4+depth/2),6+depth*2,height,depth,color);
                    Box(side*(3+depth/2),y,-4,depth,height,8,color);
                }
            }
            Band(4.08f,1.44f,.19f,Plum);
            Box(0,4.86f,-4,6.49f,.14f,8.53f,Ink);
            Box(0,4.72f,-4,6.39f,.07f,8.47f,Pink);
            Band(3.32f,.08f,.225f,Ice);
            Box(0,4,.23f,5.96f,1.13f,.14f,Ink);
            Label(-.63f,4.04f,.333f,4.19f,.9f,"BRYNMORE PUFFS",1);
            // The same rising cloud marks this shop on the phone map.
            Roundel(1.86f,3.99f,.315f,.22f,Pink);
            Roundel(2.13f,4.09f,.321f,.32f,Pink);
            Roundel(2.43f,4.01f,.327f,.24f,Pink);
            Pane(2.15f,3.86f,.338f,.58f,.16f,Pink,1);
            Roundel(1.74f,4.36f,.328f,.074f,Ice);
            foreach (int s in Sides)
            {
                Label(s*3.22f,4.03f,-4,5,.88f,"BRYNMORE PUFFS",s,true);
                Box(s*2.84f,1.81f,.08f,.26f,2.92f,.25f,Plum);
                Box(s*2.84f,1.93f,.225f,.065f,2.55f,.055f,Pink);
                // Display cabinets line the aisle. Show a second set of
                // samples through the glass on the end of each cabinet.
                Box(s*2.2f,1.84f,-2.62f,.99f,2.57f,3.14f,Plum,true);
                Box(s*1.665f,1.85f,-2.62f,.1f,2.54f,3.11f,Ink);
                Pane(s*2.147f,1.94f,-1.036f,.954f,1.7f,Ink,1);
                for (int j=0; j<3; j++)
                {
                    float x=s*(1.88f+j*.26f);
                    int accent=Packs[(j+3+s)%Packs.Length];
                    float h=j==1 ? .65f : .48f;
                    Box(x,1.74f+h/2,-.94f,.164f,h,.16f,accent);
                    Box(x,1.79f+h,-.94f,.116f,.1f,.11f,Slate);
                    Pane(x,1.96f,-.856f,.093f,.074f,Ice,1);
                }
                Box(s*2.14f,1.705f,-.95f,.929f,.065f,.27f,Pink);
                Label(s*2.14f,1.421f,-1.01f,.72f,.26f,"VAPES",1);
                for (int row=0; row<4; row++)
                {
                    float y = 1.14f+row*.456f;
                    Box(s*1.55f,y,-2.62f,.22f,.064f,3.16f,row==3 ? Ice : Lilac);
                    if (row==3) break;
                    for (int col=0; col<12; col++)
                    {
                        float z=-1.3f-col*.24f;
                        int c=Packs[(col/3+row*2+(s+1))%Packs.Length];
                        float h=.25f+.047f*(col/3%3);
                        Box(s*1.536f,y+.035f+h/2,z,.126f,h,.19f,c);
                        Pane(s*1.47f,y+.164f,z,.166f,.084f,Ink,-s,true);
                    }
                }
            }
            LightAt(0,3.08f,2.47f);
        }

        // A walk-up shop on the narrow strip between the road and the quay.
        // No NPC, dialogue tree or parked delivery vehicle is needed to buy.
        private void CornerFront()
        {
            var lot=Corner;
            Frame(lot.Front.x,lot.Front.z,lot.Yaw);
            Box(0,2,-lot.Depth/2,lot.Width,4,lot.Depth,Jade,true,bottom:false);
            Box(0,4.02f,-2.5f,7.32f,.24f,5.32f,Truffle);
            Box(0,4.17f,-2.5f,7.2f,.09f,5.2f,Gold);
            Box(0,3.49f,.08f,6.84f,.99f,.23f,Pine);
            Label(-.54f,3.51f,.244f,4.33f,.85f,"KINGS CORNER",1);
            Box(2.31f,3.24f,.23f,.82f,.075f,.04f,Gold);
            Box(2.31f,3.39f,.23f,.77f,.14f,.04f,Gold);
            for (int i=-1;i<=1;i++)
            {
                Box(2.31f+.313f*i,3.525f,.24f,.205f,.35f,.045f,Gold,roll:-i*26);
                Roundel(2.31f+.39f*i,3.72f,.265f,.065f,Lemon);
            }
            CanvasAwning(6.78f,1.04f,Red,true);
            Box(0,1.68f,.04f,6.63f,2.01f,.09f,Ink);
            Box(0,.49f,.087f,6.58f,.64f,.11f,Oak);
            for(int i=-9;i<=9;i++) Pane(i*.345f,.5f,.146f,.031f,.571f,Wood,1);
            foreach(int s in Sides)
            {
                Window(s*3.5f,1.87f,-2.56f,s,2.37f,true,side:true);
                Label(s*3.51f,3.53f,-2.5f,3.8f,.61f,"KINGS CORNER",s,true);
                Box(s*1.44f,1.66f,.136f,.12f,1.88f,.19f,Chalk);
                Box(s*3.275f,1.72f,.14f,.11f,2,.19f,Chalk);
                Pane(s*2.35f,1.74f,.095f,1.69f,1.81f,Glass,1);
                for (int row=0;row<3;row++)
                {
                    float y=1.04f+row*.415f;
                    Box(s*2.35f,y,.154f,1.68f,.047f,.158f,Canvas);
                    for(int j=0;j<7;j++)
                    {
                        float x=s*(1.67f+j*.222f);
                        Box(x,y+.17f,.149f,.175f,.27f,.104f,Bunting[(row+j/3+(s+1))%6]);
                        Pane(x,y+.195f,.205f,.146f,.072f,Cream,1);
                    }
                }
                // Fruit crates below the display glass, clear of the till.
                Box(s*2.34f,.38f,.34f,1.52f,.63f,.443f,Wood,true);
                for(int j=0;j<3;j++) Box(s*2.34f,.183f+.212f*j,.584f,1.56f,.15f,.062f,Oak);
                for(int j=0;j<6;j++)
                    Drum(s*(1.76f+.235f*j),.691f,.372f,.114f,.073f,.143f,s>0 ? Apple : Copper,6,false);
            }
            Pane(0,1.85f,.1f,2.72f,1.54f,Truffle,1);
            Pane(.09f,1.99f,.11f,2.17f,.7f,Pine,1);
            Label(.09f,2,.143f,1.86f,.54f,"OPEN 24 HRS",1);
            Box(0,.954f,.322f,2.79f,.146f,.605f,Chalk);
            Box(-.74f,1.139f,.344f,.6f,.231f,.362f,Slate);
            Box(-.74f,1.36f,.332f,.48f,.244f,.118f,Ink,pitch:-12);
            Pane(-.74f,1.38f,.43f,.351f,.087f,Ice,1);
            CornerCounter=Solid(CornerName,new Vector3(0,1.28f,.334f),new Vector3(2.78f,2.17f,.62f)).gameObject;
            LightAt(.1f,2.61f,2.43f);
        }
    }
}
