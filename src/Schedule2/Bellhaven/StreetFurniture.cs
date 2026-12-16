using UnityEngine;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        private void StreetFurniture()
        {
            // Read from the west approach, the return over Bow Bridge and
            // the turn for Iron Bridge. Reuse the street lamps as posts.
            Frame(-71,-17,73);
            Guide(-.6f,3.28f,"Orchard Hill",Pine,-1);
            Guide(-.6f,2.61f,"Clock Square",Teal,0);
            Frame(-38,-29,99);
            Guide(.6f,3.02f,"Fish Auction",Teal,1);
            Frame(-17,-7,213);
            Guide(0,3.28f,"Hyland Point",Delft,1);
            Guide(0,2.61f,"Neon Mile",Wine,-1);
            Frame(60,-15,62);
            Guide(-.4f,3.28f,"Foundry Ward",Rust,-1);
            Guide(-.4f,2.61f,"The Wheel",Wine,0);

            // Keep these small clusters outside the traffic lanes and clear
            // of the front doors, contract points and pedestrian crossings.
            NewsBox(-17,-8.8f,97,Teal);
            NewsBox(24,24,163,Mustard);
            NewsBox(56.95f,-28.1f,-77,Berry);
            Mailbox(-89,-34.5f,-24);
            Mailbox(-45.5f,50.37f,181);
            Mailbox(3,50.3f,147);
            Hydrant(-104.25f,-36.1f,0);
            Hydrant(-71,-26,87);
            Hydrant(13,-36,78);
            Hydrant(39.7f,21.5f,-21);
            Hydrant(59,54,3);

            Bicycle(-65.44f,52.3f,12,Red);
            Bicycle(31.25f,-28.5f,-6,Turquoise);
            Bicycle(28,26,-18,Gold);
        }

        // Offset the plate on its clamps to keep its ends out of the lane.
        // Local -Z faces the traveller. A zero turn points straight ahead.
        private void Guide(float offset,float y,string place,int paint,int turn)
        {
            Box(offset,y,-.15f,2.84f,.59f,.09f,Chalk);
            Pane(offset,y,-.2f,2.77f,.52f,paint,-1);
            Pane(offset,y,-.098f,2.77f,.52f,Steel,1);
            int side=turn==0 ? -1:turn;
            float x=offset+1.12f*side;
            if(turn==0) Pane(x,y-.07f,-.21f,.09f,.21f,Lemon,-1);
            else Pane(x-.07f*side,y,-.21f,.21f,.09f,Lemon,-1);
            Vector3 Arrow(float along,float across) => turn==0
                ? WorldPoint(x-across,y+along,-.21f)
                : WorldPoint(x+along*side,y+across*side,-.21f);
            Face(Lemon,Arrow(.035f,.153f),Arrow(.21f,0),Arrow(.035f,-.153f));
            Label(offset-side*.245f,y,-.207f,2.15f,.49f,place);
            foreach(int s in Sides) Box(0,y+s*.16f,-.01f,.22f,.07f,.23f,Slate);
        }

        private void NewsBox(float x,float z,float yaw,int paint)
        {
            Frame(x,z,yaw,Ground(x,z));
            Box(0,.046f,0,.59f,.092f,.48f,Ink,bottom:false);
            Box(0,.32f,0,.42f,.49f,.35f,paint);
            Box(0,.88f,0,.7f,.68f,.54f,paint);
            Box(0,1.21f,0,.73f,.055f,.59f,Ink);
            Box(-.19f,1.303f,.075f,.22f,.15f,.23f,Steel);
            Pane(-.19f,1.308f,.194f,.13f,.036f,Ink,1);
            Box(0,1.16f,.307f,.35f,.042f,.09f,Steel);

            // A broadsheet behind the glass, with a two-column front page
            // and a picture of the striped West Light above the water.
            Pane(0,.854f,.278f,.6f,.51f,Glass,1);
            Pane(0,.85f,.287f,.49f,.422f,Chalk,1);
            Pane(0,.998f,.295f,.42f,.062f,Ink,1);
            Pane(.101f,.827f,.295f,.228f,.21f,Sky,1);
            Pane(.101f,.753f,.304f,.228f,.062f,Teal,1);
            for(int i=0;i<3;i++)
                Pane(.1f,.804f+i*.041f,.308f,.089f-.012f*i,.041f,i==1 ? Chalk:Red,1);
            Pane(.1f,.918f,.308f,.08f,.023f,Ink,1);
            for(int i=0;i<4;i++) Pane(-.127f,.922f-.058f*i,.296f,.17f,.025f,Slate,1);
            Pane(0,.68f,.295f,.425f,.024f,Slate,1);
        }

        private void Mailbox(float x,float z,float yaw)
        {
            Frame(x,z,yaw,Ground(x,z));
            foreach(int s in Sides) Box(s*.24f,.17f,0,.09f,.36f,.42f,Ink,bottom:false);
            Box(0,.652f,0,.65f,.69f,.51f,Delft);
            // Roll a single sheet over the slot and cap both open ends.
            Vector3 Hood(int s,int i) => WorldPoint(.325f*s,.997f+.255f*Mathf.Sin(i*Mathf.PI/5),
                .255f*Mathf.Cos(i*Mathf.PI/5));
            for(int i=0;i<5;i++)
            {
                Face(Blue,Hood(-1,i),Hood(1,i),Hood(1,i+1),Hood(-1,i+1));
                if(i==0 || i==4) continue;
                Face(Delft,Hood(1,0),Hood(1,i+1),Hood(1,i));
                Face(Delft,Hood(-1,0),Hood(-1,i),Hood(-1,i+1));
            }
            Pane(0,.913f,.263f,.48f,.115f,Ink,1);
            Box(0,.978f,.288f,.52f,.042f,.112f,Steel,pitch:12);
            Pane(0,.62f,.263f,.348f,.222f,Chalk,1);
            Face(Delft,WorldPoint(-.176f,.728f,.27f),WorldPoint(0,.583f,.27f),WorldPoint(.176f,.728f,.27f));
            Face(Chalk,WorldPoint(-.155f,.73f,.277f),WorldPoint(0,.62f,.277f),WorldPoint(.155f,.73f,.277f));
        }

        private void Hydrant(float x,float z,float yaw)
        {
            Frame(x,z,yaw,Ground(x,z));
            Drum(0,0,0,.235f,.207f,.103f,Slate,8,bottom:false);
            Drum(0,.087f,0,.161f,.15f,.61f,Red,8,bottom:false);
            Drum(0,.629f,0,.194f,.19f,.062f,Ink,8);
            Drum(0,.691f,0,.193f,.096f,.146f,Red,8,bottom:false);
            Drum(0,.837f,0,.059f,.059f,.064f,Gold,6,bottom:false);
            Box(0,.492f,0,.52f,.132f,.132f,Red,pitch:45);
            foreach(int s in Sides) Box(s*.238f,.492f,0,.069f,.163f,.163f,Mustard,pitch:45);
            Box(0,.38f,.162f,.189f,.189f,.148f,Rust,roll:45);
            Box(0,.38f,.252f,.117f,.117f,.054f,Gold);
        }

        private void Bicycle(float x,float z,float yaw,int paint)
        {
            Frame(x,z,yaw,Ground(x,z));
            // Inverted U stand and a small lock around the top tube.
            foreach(int s in Sides)
            {
                Box(.36f*s,.348f,.156f,.068f,.71f,.068f,Steel,bottom:false);
                Beam(new Vector3(.36f*s,.69f,.156f),new Vector3(.266f*s,.782f,.156f),.063f,Steel);
                Box(.36f*s,.03f,.156f,.162f,.06f,.15f,Slate,bottom:false);
                BikeWheel(.56f*s);
            }
            Box(0,.782f,.156f,.57f,.068f,.068f,Steel);
            Box(.122f,.78f,.074f,.058f,.133f,.264f,Ink);

            var seat=new Vector3(-.23f,.841f,0);
            var stem=new Vector3(.37f,.835f,0);
            var crank=new Vector3(-.075f,.32f,0);
            Beam(crank,seat,.071f,paint);
            Beam(crank,stem,.067f,paint);
            Beam(seat,stem,.061f,paint);
            foreach(int s in Sides)
            {
                var hub=new Vector3(-.56f,.35f,.074f*s);
                Beam(hub,seat,.047f,paint);
                Beam(hub,crank,.043f,Slate);
                Beam(new Vector3(.56f,.35f,.074f*s),stem,.045f,paint);
                Box(-.075f,.32f+s*.107f,s*.119f,.12f,.049f,.13f,Ink);
            }
            Box(-.075f,.32f,0,.102f,.255f,.136f,Slate);
            Box(-.26f,.91f,0,.054f,.17f,.057f,Steel,roll:15);
            Box(-.274f,.996f,0,.287f,.081f,.169f,Wood);
            Beam(stem,new Vector3(.344f,1.038f,0),.053f,Steel);
            Box(.344f,1.038f,0,.049f,.05f,.49f,Steel);
            foreach(int s in Sides) Box(.344f,1.038f,s*.252f,.065f,.072f,.132f,Ink);
        }

        private void BikeWheel(float x)
        {
            Vector3 RimPoint(int i,float r,float z)
            {
                float a=(i%12)*Mathf.PI/6;
                return WorldPoint(x+Mathf.Cos(a)*r,.35f+Mathf.Sin(a)*r,z);
            }
            for(int i=0;i<12;i++)
            {
                var a=RimPoint(i,.35f,-.036f);
                var b=RimPoint(i+1,.35f,-.036f);
                var c=RimPoint(i+1,.35f,.036f);
                var d=RimPoint(i,.35f,.036f);
                var e=RimPoint(i,.295f,-.026f);
                var f=RimPoint(i+1,.295f,-.026f);
                var g=RimPoint(i+1,.295f,.026f);
                var h=RimPoint(i,.295f,.026f);
                Face(Ink,a,b,c,d);
                Face(Ink,a,e,f,b);
                Face(Ink,d,c,g,h);
                Face(Steel,e,h,g,f);
            }
            Box(x,.35f,0,.083f,.083f,.177f,Ink);
            for(int i=0;i<3;i++) Box(x,.35f,0,.611f,.022f,.02f+i*.003f,Steel,roll:i*60);
        }
    }
}
