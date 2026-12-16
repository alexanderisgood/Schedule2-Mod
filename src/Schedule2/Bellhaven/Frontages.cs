using UnityEngine;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        // Hand-selected paint, trim and roofs, in the order of the street addresses.
        private static readonly (int wall,int trim,int roof)[] Paint = {
            (Powder,Gold,Tile),(Terracotta,Mint,Tar),(Chalk,Red,Blue),(Delft,Gold,Tile),
            (Sky,Chalk,Ink),(Oak,Red,Rust),(Red,Cream,Tar),(Teal,Canvas,Slate),
            (Blush,Teal,Brick),(Sand,Mint,Tile),(Wine,Mustard,Teal),
            (Plum,Pink,Ink),(Teal,Lemon,Delft),(Wine,Ice,Rust),(Delft,Pink,Slate),
            (Red,Gold,Ink),(Lilac,Ice,Plum),(Powder,Magenta,Tile),(Plum,Sky,Ink),
            (Terracotta,Ice,Tar),(Blush,Warm,Wine),(Ink,Pink,Plum),
            (Sand,Jade,Brick),(Chalk,Gold,Teal),(Mint,Wood,Tile),(Red,Chalk,Truffle),
            (Powder,Mustard,Rust),(Blush,Chalk,Terracotta),(Sand,Jade,Teal),(Mauve,Cream,Slate),
            (Oak,Lime,Tar),(Jade,Cream,Tile),(Chalk,Red,Rust),
            (Clay,Teal,Tar),(Steel,Red,Tile),(Rust,Gold,Slate),(Brick,Ink,Rust),
            (Delft,Copper,Tar),(Clay,Teal,Rust),(Red,Chalk,Steel),(Powder,Gold,Tile),
            (Brick,Teal,Tar),(Rust,Cream,Tile),(Truffle,Mustard,Copper)
        };

        // Glass and painted strips sit on a solid frame. Build just the
        // exposed face, oriented outwards even on rear and side elevations.
        private void Pane(float x,float y,float z,float width,float height,int color,int face,bool side=false)
        {
            var mid = WorldPoint(x,y,z);
            var across = _basis * (side ? Vector3.back : Vector3.right) * (face * width/2);
            var up = Vector3.up * (height/2);
            Face(color,mid+across-up,mid+across+up,mid-across+up,mid-across-up);
        }

        private void Window(float x,float y,float z,int face,float width,bool lit)
        {
            Box(x,y,z+face*.05f,width+.18f,1.68f,.13f,Ink);
            Pane(x,y,z+face*.135f,width,1.52f,lit ? Warm:Glass,face);
            // A darker transom and offset mullions give the window depth.
            Pane(x,y+.55f,z+face*.15f,width,.37f,lit ? Cream : Denim,face);
            Pane(x,y,z+face*.169f,.075f,1.55f,Slate,face);
            Pane(x,y+.33f,z+face*.188f,width,.08f,Slate,face);
            Box(x,y-.85f,z+face*.16f,width+.29f,.12f,.3f,Chalk);
        }

        private void Shop(Resident p)
        {
            var lot=p.Address;
            int zone=p.WardIndex,i=p.Slot;
            var (wall,trim,roof)=Paint[p.Index];
            float w=lot.Width,d=lot.Depth,h=4.46f+2.85f*(lot.Floors-1);
            Frame(lot.Front.x,lot.Front.z,lot.Yaw,Ground(lot.Front.x,lot.Front.z));
            var finish = wall switch
            {
                Brick or Rust or Truffle => Finish.Warehouse,
                Clay or Terracotta or Red => Finish.Brickwork,
                _ => Finish.Paint
            };
            Box(0,h*.5f,-d*.5f,w,h,d,wall,true,finish:finish,bottom:false);
            Box(0,.28f,-d*.5f,w+.1f,.56f,d+.1f,zone==2 ? Wood:Slate, finish:zone==2 ? Finish.Paint : Finish.Quay,bottom:false);
            Box(0,h,-d*.5f,w+.28f,.28f,d+.32f,roof);
            Box(0,1.28f,.05f,1.8f,2.58f,.11f,Truffle,bottom:false);
            Box(0,1.21f,.13f,1.53f,2.42f,.12f,zone==1?Teal:Wood);
            Box(0,1.76f,.22f,1.24f,1.1f,.09f,Glass);
            Box(-.52f,1,.27f,.16f,.27f,.1f,Gold);
            Box(0,.11f,.37f,2.13f,.17f,.71f,Stone);
            Pane(0,2.12f,.281f,1.23f,.05f,trim,1);
            Pane(0,.52f,.215f,1.35f,.12f,zone==3 ? Steel : Mustard,1);
            if (p.Dealer)
            {
                Box(.57f,1.86f,.31f,.43f,.42f,.13f,Ink);
                Pane(.57f,1.86f,.394f,.27f,.27f,Warm,1);
            }
            Box(0,1.22f,-d-.04f,1.52f,2.44f,.14f,Tile);
            Box(0,2.55f,-d-.23f,1.92f,.13f,.5f,Ink);

            foreach(int s in Sides)
            {
                float edge=s*(w*.5f-.19f);
                Box(edge,h/2,.09f,.29f,h+.08f,.25f,zone==3?Truffle:Canvas,bottom:false);
                Box(edge,h/2,-d-.12f,.14f,h-.08f,.18f,Steel);
                float center=s*(w*.25f+.33f);
                Window(center,1.54f,0,1,w*.5f-1.86f,(p.Index+s)%4==0);
                if(zone==2 || (zone==0 && i%3==0))
                {
                    Box(center,.67f,.33f,w*.5f-1.46f,.36f,.51f,Wood);
                    for(int plant=0;plant<6;plant++)
                    {
                        float u=center+(plant-2.5f)*(w*.5f-1.94f)/5;
                        Drum(u,.82f+.04f*(plant%2),.36f,.2f,.23f,.25f,plant%2==0 ? Leaf:Jade,5,bottom:false);
                        Drum(u,1.04f,.38f,.11f,.1f,.16f,(plant+i)%2==0?Gold:Magenta,5);
                    }
                }
                // Street side windows and recessed rear service entrances.
                for(int floor=0;floor<lot.Floors;floor++)
                {
                    float y=floor*2.85f+1.78f;
                    if(floor==0 || (p.Index!=1 && p.Index!=2 && p.Index!=36))
                        Window(s*w*.28f,y,-d,-1,1.29f,(p.Index+floor+s)%5==0);
                    for(int bay=0;bay<2 && !(p.Index==18 && s>0);bay++)
                    {
                        float sx=s*w*.5f,z=-d*(.25f+.5f*bay);
                        Box(sx+s*.04f,y,z,.12f,1.77f,d*.3f,Ink);
                        Pane(sx+s*.12f,y,z,d*.3f-.18f,1.55f,(i+bay+floor)%6==0?Warm:Glass,s,true);
                        Pane(sx+s*.14f,y+.36f,z,d*.3f,.09f,Tile,s,true);
                    }
                    if(floor==0) continue;
                    float upper=2.75f+floor*2.85f;
                    Window(s*w*.26f,upper,0,1,w*.225f,(p.Index+floor+s)%4==0);
                    if(zone==2)
                        Box(s*w*.4f,upper,.1f,.32f,1.75f,.14f,trim);
                }
                if(zone==1)
                {
                    Box(edge,h*.53f,.24f,.1f,h*.89f,.08f,i%2==0 ? Pink:Ice);
                    Box(s*w*.26f,1.54f,.21f,.08f,1.51f,.08f,trim);
                }
            }
            if(lot.Floors>1 && (zone==0 || zone==2) && i%2==0)
            {
                Box(0,4.67f,.57f,w-.35f,.19f,1.31f,Wood);
                Box(0,5.53f,1.19f,w-.35f,.12f,.13f,Oak);
                for(float x=-w/2+.26f;x<w/2-.14f;x+=.54f) Box(x,5.04f,1.18f,.06f,.85f,.08f,Teal);
            }
            float signWidth=i%3==0?w-.47f:w*.8f;
            Box(0,3.6f,.2f,signWidth,1.23f,.3f,zone==2?Truffle:Ink);
            Box(0,4.22f,.23f,signWidth+.18f,.093f,.32f,trim);
            Label(0,3.6f,.38f,signWidth-.29f,1.02f,p.Dealer?p.District.House:Shops[zone,i],1);
            if(zone==2 || (zone==0 && i%2==0) || (zone==1 && i==4))
            {
                float stripe=(w-.48f)/11;
                for(int j=-5;j<=5;j++)
                {
                    int c=j%2==0?trim:Chalk;
                    Box(j*stripe,2.8f,.87f,stripe,.105f,1.81f,c,pitch:12);
                    Box(j*stripe,2.52f,1.74f,stripe,.21f,.09f,c);
                }
            }
            else
            {
                Box(0,2.84f,.86f,w-.24f,.21f,1.81f,Slate);
                Box(0,2.86f,1.8f,w-.18f,.14f,.11f,trim);
                if(zone==1) for(int j=-4;j<=4;j++) Box(j*w*.1f,2.67f,1.77f,.12f,.12f,.16f,Lemon);
            }
            if(zone==3 && i%2==0)
            {
                for(int k=0;k<3;k++)
                {
                    float dz=d/3;
                    Box(0,h+.71f,-(k+.5f)*dz,w+.16f,.17f,dz*1.11f,roof,pitch:-25);
                    Box(0,h+.68f,-k*dz,w-.12f,1.27f,.12f,Glass);
                }
            }
            else if(zone==2 || (zone==0 && i%3!=1) || (zone==3 && i==3))
            {
                float rise=d*.29f;
                foreach(int side in Sides)
                {
                    Box(0,h+rise*.51f,-d*.5f+side*d*.25f,w+.47f,.23f,d*.61f,roof,pitch:side*30);
                    Vector3 e=WorldPoint(side*w/2,h,0);
                    Vector3 f=WorldPoint(side*w/2,h,-d);
                    Vector3 g=WorldPoint(side*w/2,h+rise,-d/2);
                    if(side>0) Face(wall,e,f,g,finish:finish);
                    else Face(wall,g,f,e,finish:finish);
                }
                Box(0,h+rise,-d*.5f,w+.52f,.2f,.28f,Truffle);
                Box(w*.27f,h+rise*.6f,-d*.56f,.62f,rise+1.6f,.71f,Brick,finish:Finish.Warehouse);
                Box(w*.27f,h+rise*1.1f+.76f,-d*.56f,.79f,.19f,.83f,Tar);
                if(zone==2 && lot.Floors>1)
                {
                    Box(-1,h+.66f,-1.57f,1.83f,1.35f,1.72f,Canvas);
                    Box(-1,h+1.39f,-1.57f,2.16f,.16f,1.96f,roof);
                    Box(-1,h+.69f,-.69f,1.18f,.94f,.17f,Glass);
                }
            }
            else
            {
                Box(0,h+.24f,-d*.5f,w-.18f,.24f,d-.15f,Slate);
                Box(-1.4f,h+.87f,-d*.52f,2.25f,1.32f,2.73f,Tile);
                Box(-1.4f,h+1.55f,-d*.52f,2.39f,.12f,2.84f,Steel);
                Drum(w*.24f,h,-d*.7f,.39f,.39f,2,Ink,8);
            }
            if(p.Dealer || (i%3==0 && zone!=2)) LightAt(0,3.86f,2.41f);
            if(p.Dealer && zone==1) Cinema(h);
            if(zone==1 && i==6)
            {
                Box(-3,9,.97f,1.94f,8.9f,.6f,Ink);
                Box(-3,9,1.29f,1.85f,8.82f,.05f,Pink);
                Box(-3,9,1.34f,1.62f,8.51f,.06f,Wine);
                Label(-3,9,1.38f,1.55f,7.88f,"H\nO\nT\nE\nL",1);
            }
            if(p.Index==1 || p.Index==2 || p.Index==36) HarbourMural(d,w,h,p.Index);
            if(p.Index==18) Record(w,d);
        }

        // The backs of the inn and the ice house face the auction shed.
        // Give their old painted adverts the full width of each gable.
        private void HarbourMural(float depth,float width,float height,int index)
        {
            float y=(height+3)*.5f, z=-depth-.07f, span=width*.82f;
            Box(0,y,z,span+.22f,height-3,.06f,Canvas);
            Box(0,y,z-.058f,span,height-3.22f,.07f,index==36?Truffle:Teal);
            if(index==36)
            {
                Box(0,y+.65f,z-.12f,span-.09f,.13f,.04f,Gold);
                Box(0,y-.6f,z-.12f,span-.09f,.13f,.04f,Gold);
                Label(0,y,z-.16f,span-.5f,1.08f,"BELL   IRON");
                return;
            }
            float r=Mathf.Min(2.17f,span*.34f);
            for(int k=-6;k<=6;k++)
            {
                float t=k/6.5f;
                float size=2*r*Mathf.Sqrt(1-t*t);
                int color=k>2 ? Gold:k>=0 ? Copper:k>-4 ? Turquoise:Sky;
                Box(0,y+.48f+r*t,z-.12f,size,r*.137f,.04f,color);
            }
            if(index==1)
            {
                var a=WorldPoint(-.11f,y+2.3f,z-.17f);
                var b=WorldPoint(-1.68f,y+.37f,z-.17f);
                var c=WorldPoint(-.11f,y+.37f,z-.17f);
                Face(Chalk,a,b,c); Face(Chalk,c,b,a);
                a=WorldPoint(.08f,y+1.83f,z-.17f);
                b=WorldPoint(1.38f,y+.37f,z-.17f);
                c=WorldPoint(.08f,y+.37f,z-.17f);
                Face(Sand,a,b,c); Face(Sand,c,b,a);
                Box(0,y+.11f,z-.19f,3.18f,.31f,.05f,Ink);
                Box(0,y-.13f,z-.19f,2.61f,.26f,.05f,Ink);
            }
            else
            {
                foreach(int sign in Sides)
                {
                    Beam(new Vector3(0,y+.31f,z-.23f),new Vector3(1.17f*sign,y+1.14f,z-.23f),.29f,Chalk);
                    Beam(new Vector3(1.17f*sign,y+1.14f,z-.23f),new Vector3(2.82f*sign,y+.87f,z-.23f),.27f,Chalk);
                }
            }
            Label(0,y-2.19f,z-.18f,span-.55f,.94f,index==1 ? "LOW   TIDE":"THE   GULL   INN");
        }

        private void Record(float width,float depth)
        {
            float x=width*.5f;
            for(int band=0;band<6;band++)
                Box(x+.04f,1.2f+band*.88f,-depth/2,.081f,.8f,depth-.52f,Bunting[band]);
            // Joined annuli replace overlapping rectangular spokes. Grooves,
            // the coloured label and the rim share their exact boundaries.
            Vector3 Ring(int i,float radius,float front)
            {
                float a=i%32*Mathf.PI/16;
                return WorldPoint(x+front,3.6f+Mathf.Cos(a)*radius,-depth/2+Mathf.Sin(a)*radius);
            }
            for(int i=0;i<32;i++)
            {
                void Band(float inner,float outer,int color) => Face(color,Ring(i,inner,.27f),
                    Ring(i,outer,.27f),Ring(i+1,outer,.27f),Ring(i+1,inner,.27f));
                Face(Magenta,Ring(i,0,.27f),Ring(i,1,.27f),Ring(i+1,1,.27f));
                Band(1,1.9f,Ink);
                Band(1.9f,1.97f,Slate);
                Band(1.97f,2.5f,Ink);
                Face(Ink,Ring(i,2.5f,.27f),Ring(i,2.5f,.066f),Ring(i+1,2.5f,.066f),Ring(i+1,2.5f,.27f));
            }
            Box(x+.38f,3.6f,-depth/2,.17f,.33f,.33f,Chalk,roll:0,pitch:45);
        }

        private void Cinema(float height)
        {
            for(int i=0;i<3;i++)
            {
                Box(0,height+.61f+i,-3.4f,12-i*3,1,5,Plum,bottom:false);
                Box(0,height+1+i,-3.4f,12.15f-i*3,.13f,5.06f,i%2==0?Pink:Ice);
            }
            Box(0,height-.15f,.54f,3.4f,9.14f,1.28f,Ink);
            Box(0,height-.15f,1.24f,3.15f,8.93f,.11f,Gold);
            Box(0,height-.15f,1.33f,2.85f,8.63f,.12f,Wine);
            Label(0,height-.11f,1.42f,2.46f,8.5f,"L\nY\nR\nI\nC",1);
            for(int j=-12;j<=12;j++)
            {
                Box(j*.52f,4.28f,.42f,.16f,.14f,.13f,Lemon);
                Box(j*.52f,3.08f,.42f,.16f,.14f,.13f,Lemon);
            }
        }
    }
}
