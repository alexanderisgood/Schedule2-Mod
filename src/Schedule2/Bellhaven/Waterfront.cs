using UnityEngine;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        // Keep the cross street and the landing clear between the stalls and shed.
        private void FishMarket()
        {
            Frame(-45,-66,3);
            foreach (int s in Sides)
            {
                Box(0,4.02f,s*1.51f,13.4f,.22f,3.28f,Teal,pitch:s*17);
                Box(0,3.53f,s*3.08f,13.56f,.25f,.19f,Mint);
                for (int i=-6;i<=6;i++)
                    Box(i,4.17f,s*1.51f,.083f,.075f,3.31f,Tile,pitch:s*17);
                for (int i=-1;i<=1;i++)
                {
                    float x=i*5.91f;
                    Box(x,1.78f,s*2.44f,.22f,3.56f,.22f,Wood,true);
                    Box(x,.27f,s*2.44f,.37f,.52f,.37f,Teal);
                    Beam(new Vector3(x,2.61f,s*2.44f),new Vector3(x,3.56f,s*1.31f),.15f,Oak);
                }
                for (int i=0;i<4;i++)
                {
                    float x=s*(1.72f+i*.98f);
                    Box(x,.49f,.44f,.94f,.92f,1.52f,Delft);
                    Box(x,.97f,.44f,.92f,.1f,1.54f,Chalk);
                    FishCrate(x,1.02f,.42f,i);
                }
                Solid("Auction counter",new Vector3(3.19f*s,.62f,.44f),new Vector3(3.91f,1.24f,1.5f));
                Box(s*3.19f,.53f,1.21f,3.91f,.15f,.055f,Mint);
                Box(s*3.19f,.5f,1.27f,2.25f,.61f,.08f,Ink);
                Label(s*3.19f,.51f,1.32f,2.03f,.41f,s>0 ? "RED MULLET" : "SILVER BREAM",1);
                // Hanging brass pans and the pulley over each end of the counter.
                float hook=4.48f*s;
                Box(hook,3.61f,.77f,.12f,.74f,.14f,Wood);
                Box(hook,2.89f,.77f,.046f,.96f,.055f,Ink);
                foreach(int k in Sides)
                    Beam(new Vector3(hook,2.48f,.77f),new Vector3(hook+k*.4f,1.99f,.77f),.034f,Gold);
                Drum(hook,1.87f,.77f,.24f,.46f,.13f,Mustard,9);
                StringLights(new Vector3(s*5.86f,3.55f,2.57f),new Vector3(0,3.55f,2.57f));
                LightAt(s*3,2.94f,.66f);
            }
            Box(0,4.59f,0,13.53f,.14f,.33f,Rust);
            Box(0,3.78f,3.14f,5.9f,1.08f,.14f,Ink);
            Box(0,4.36f,3.14f,6.08f,.1f,.21f,Gold);
            Label(0,3.79f,3.23f,5.49f,.84f,"QUAY  •  FISH AUCTION",1);
            // Sacks, painted cork floats and coils of netting beside the quay.
            for (int i=0;i<8;i++)
            {
                float x=6.83f+(i%3)*.89f;
                float z=-2.05f+(i/3)*1.05f;
                float h=.68f+.58f*Noise(i);
                Drum(x,.01f,z,.39f,.43f,h,Wood,10);
                for (int j=0;j<4;j++) Drum(x,h-.31f+j*.1f,z,.47f,.47f,.084f,j==1 ? Chalk : Oak,10);
                Drum(x,h,z,.22f,.11f,.28f,i%2==0 ? Red : Mustard,8);
            }
            Frame();
            Boat(-47,-76,84,Teal);
            Boat(-31,-76,119,Red);
        }

        private void FishCrate(float x,float y,float z,int seed)
        {
            Box(x,y+.12f,z,.88f,.22f,1.28f,Oak);
            Box(x,y+.24f,z,.83f,.052f,1.22f,Powder);
            foreach (int s in Sides)
            {
                Box(x+s*.42f,y+.24f,z,.047f,.19f,1.28f,Sand);
                Box(x,y+.24f,z+s*.62f,.88f,.19f,.048f,Sand);
            }
            for (int j=0;j<4;j++)
            {
                float row=z-.43f+j*.27f;
                int body=(j+seed)%3==0 ? Blush : Steel;
                Box(x,y+.33f,row,.39f,.12f,.17f,body);
                Box(x+.19f,y+.33f,row,.12f,.09f,.13f,body,yaw:45);
                foreach(int side in Sides)
                    Box(x-.26f,y+.32f,row+side*.042f,.18f,.052f,.084f,body,yaw:side*27);
                Box(x+.17f,y+.4f,row,.04f,.03f,.04f,Ink);
            }
        }
    }
}
