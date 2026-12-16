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
            if (width*height<.22f)
            {
                int end = _batches[0].Vertices.Count;
                _batches[0].Detail.Add((end-4,end));
            }
        }

        // Rotate a whole casement onto a side wall without changing the shop's
        // local frame. The back-lane cottages share the smaller timber version.
        private void Window(float x,float y,float z,int face,float width,bool lit,
            int ward=0,int key=0,bool side=false)
        {
            void Strip(float u,float v,float depth,float w,float h,int color) =>
                Pane(x+(side ? depth*face:u),y+v,z+(side ? u:depth*face),w,h,color,face,side);
            int sash=ward==2 ? Wood:ward==3 ? Ink:Slate;
            int sill=ward==3 ? Steel:ward==1 ? Tile:Chalk;
            if(side)
            {
                Box(x+face*.05f,y,z,.13f,1.68f,width+.18f,Ink);
                Box(x+face*.1f,y-.85f,z,.22f,.12f,width+.29f,sill);
            }
            else
            {
                Box(x,y,z+face*.05f,width+.18f,1.68f,.13f,Ink);
                Box(x,y-.85f,z+face*.16f,width+.29f,.12f,.3f,sill);
            }
            Strip(0,0,.13f,width,1.52f,lit ? Warm:Glass);
            if(ward==3)
            {
                // Daylight strips in the old works, divided into small steel lights.
                int bays=Mathf.Max(2,Mathf.RoundToInt(width/.82f));
                Strip(0,.52f,.145f,width,.48f,lit ? Cream:Denim);
                for(int k=1;k<bays;k++) Strip((k/(float)bays-.5f)*width,0,.16f,.07f,1.56f,sash);
                Strip(0,.28f,.175f,width,.075f,sash);
                Strip(0,-.26f,.175f,width,.075f,sash);
            }
            else
            {
                // Blinds drawn to different heights, with a narrow weighted hem.
                bool blind=key%5==1 || key%5==3;
                float drop=blind ? .56f+.2f*(key%3):.33f;
                Strip(0,.76f-drop/2,.145f,width,drop,blind ? (lit ? Sand:Steel):lit ? Cream:Denim);
                if(blind) Strip(0,.76f-drop,.155f,width,.05f,Tile);
                if(ward!=1 || width>2) Strip(0,0,.17f,.075f,1.55f,sash);
                Strip(0,.4f,.185f,width,.08f,sash);
            }
        }

        private void LoadingBay(int side,float x,float d,int trim)
        {
            float span=d*.63f, z=-d*.48f;
            Box(x+side*.06f,1.59f,z,.16f,3.18f,span+.32f,Ink,bottom:false);
            Pane(x+side*.16f,1.5f,z,span,2.88f,Tile,side,true);
            for(int j=0;j<7;j++) Pane(x+side*.175f,.35f+j*.39f,z,span,.065f,Slate,side,true);
            for(int j=-1;j<=1;j++)
            {
                float bay=z+j*span*.29f;
                Pane(x+side*.19f,1.715f,bay,span*.246f,.31f,Ink,side,true);
                Pane(x+side*.205f,1.715f,bay,span*.215f,.2f,Denim,side,true);
            }
            Box(x+side*.15f,3.14f,z,.33f,.27f,span+.46f,Steel);
            Pane(x+side*.19f,.18f,z,span,.1f,trim,side,true);
        }

        private void Elevations(Resident p,float w,float d,int trim,bool mural)
        {
            int ward=p.WardIndex;
            foreach(int s in Sides)
            {
                for(int floor=0;floor<p.Address.Floors;floor++)
                {
                    float y=floor==0 ? 1.78f:2.75f+floor*2.85f;
                    int key=p.Index*7+floor*3+s+1;
                    if(floor==0 || !mural)
                        Window(s*w*.28f,y,-d,-1,1.29f,key%5==1,ward,key);
                    if(floor>0 && !(p.Index==17 && s<0)) // Mirage's vertical hotel sign
                    {
                        float center=s*w*.26f, width=w*(ward==2 ? .19f:.225f);
                        Window(center,y,0,1,width,key%4==0,ward,key+1);
                        if(ward==2)
                            foreach(int edge in Sides)
                            {
                                float shutter=center+edge*(width/2+.34f);
                                Box(shutter,y,.075f,.39f,1.7f,.18f,trim);
                                foreach(int end in Sides) Pane(shutter,y+end*.54f,.18f,.39f,.085f,Wood,1);
                            }
                    }
                    if(p.Index==18 && s>0) continue; // Vinyl Works mural
                    float x=s*w*.5f;
                    if(ward==3)
                    {
                        if(floor==0 && s==(p.Slot%2==0 ? 1:-1) && p.Slot!=7)
                            LoadingBay(s,x,d,trim);
                        else
                            Window(x,y,-d*.5f,s,d-1.23f,key%7==1,ward,key,true);
                    }
                    else
                        for(int bay=0;bay<2;bay++)
                            Window(x,y,-d*(.25f+.5f*bay),s,d*.3f-.18f,
                                (key+bay)%6==0,ward,key+bay,true);
                }
            }
        }

        // Painted trade marks on the glass. Keep a clear pane around each
        // silhouette so it can be read from across the street without more text.
        private void TradeMark(float x,float y,int index,int trim)
        {
            Vector3 P(float u,float v,float depth=.225f) => WorldPoint(x+u,y+v,depth);
            void Disc(float u,float v,float r,float depth,int color,int n=12)
            {
                Vector3 At(int k)
                {
                    float angle=k*Mathf.PI*2/n;
                    return P(u+r*Mathf.Cos(angle),v+r*Mathf.Sin(angle),depth);
                }
                for(int k=1;k<n-1;k++) Face(color,At(0),At(k),At(k+1));
            }
            if(index is 0 or 7 or 8 or 10) // fish
            {
                Face(Chalk,P(-.47f,0),P(-.08f,-.23f),P(.29f,0),P(-.08f,.23f));
                Face(Chalk,P(.29f,0),P(.54f,-.2f),P(.54f,.2f));
                Disc(-.25f,.035f,.052f,.242f,Ink,6);
                Face(trim,P(-.03f,.21f,.24f),P(.15f,.09f,.24f),P(.15f,.32f,.24f));
            }
            else if(index is 6 or 27 or 34 or 40) // counter service
            {
                Disc(-.29f,0,.17f,.215f,Chalk,8);
                Disc(-.29f,0,.096f,.23f,Glass,8);
                Face(Chalk,P(-.31f,.17f,.245f),P(-.19f,-.2f,.245f),P(.19f,-.2f,.245f),P(.31f,.17f,.245f));
                Pane(x,y-.26f,.225f,.78f,.07f,Chalk,1);
                for(int k=-1;k<=1;k++) Pane(x+k*.154f,y+.295f,.225f,.05f,.15f,trim,1);
            }
            else if(index<11) // striped life ring
            {
                Disc(0,0,.38f,.215f,Chalk);
                Pane(x,y,.23f,.176f,.736f,Red,1);
                Pane(x,y,.236f,.736f,.176f,Red,1);
                Disc(0,0,.217f,.245f,Glass);
            }
            else if(index is 12 or 18 or 20) // records
            {
                Disc(0,0,.39f,.215f,Ink);
                Disc(0,0,.166f,.23f,trim);
                Disc(0,0,.052f,.245f,Chalk,6);
            }
            else if(index is 13 or 19) // billiards
            {
                Disc(0,0,.395f,.215f,Ink);
                Disc(0,0,.266f,.23f,Chalk);
                foreach(int s in Sides)
                {
                    Disc(0,s*.101f,.101f,.245f,Ink,8);
                    Disc(0,s*.101f,.047f,.26f,Chalk,6);
                }
            }
            else if(index==15) // slice
            {
                Face(Mustard,P(-.39f,.23f),P(0,-.38f),P(.39f,.23f));
                Pane(x,y+.27f,.245f,.84f,.115f,Oak,1);
                foreach(int s in Sides) Disc(s*.15f,.102f,.072f,.24f,Red,8);
                Disc(0,-.098f,.07f,.24f,Red,8);
            }
            else if(index==16) // Video Club
            {
                Pane(x,y,.21f,1.01f,.692f,Ink,1);
                Pane(x,y,.225f,.89f,.57f,Plum,1);
                Face(Ice,P(-.197f,0,.24f),P(.14f,-.201f,.24f),P(.14f,.201f,.24f));
            }
            else if(index<22) // four-point marquee star
            {
                foreach(int s in Sides)
                {
                    Face(trim,P(0,s*.44f),P(-s*.13f,0),P(s*.13f,0));
                    Face(trim,P(s*.52f,0,.24f),P(0,s*.12f,.24f),P(0,-s*.12f,.24f));
                }
            }
            else if(index==23) // Sun Room
            {
                Disc(0,0,.255f,.225f,Mustard);
                for(int i=0;i<8;i++)
                {
                    float a=i*Mathf.PI*.25f;
                    float u=Mathf.Cos(a),v=Mathf.Sin(a);
                    Face(Chalk,P(.41f*u,.41f*v),P(.31f*u-.06f*v,.31f*v+.06f*u),P(.31f*u+.06f*v,.31f*v-.06f*u));
                }
            }
            else if(index==24) // stacked books
            {
                for(int k=-1;k<=1;k++)
                {
                    float u=x+.075f*k,v=y+.21f*k;
                    Pane(u,v,.225f,.76f,.184f,k==0 ? Red:Mustard,1);
                    Pane(u+.04f,v,.24f,.68f,.097f,Chalk,1);
                }
            }
            else if(index is 25 or 28) // honeycomb
            {
                Disc(0,.21f,.186f,.225f,Gold,6);
                foreach(int s in Sides) Disc(.19f*s,-.13f,.186f,.225f,Mustard,6);
            }
            else if(index<33) // orchard apple
            {
                foreach(int s in Sides) Disc(.122f*s,-.06f,.245f,.225f+.012f*s,Red,8);
                Face(Lime,P(0,.21f),P(.19f,.21f),P(.33f,.37f),P(.14f,.39f));
            }
            else if(index==35) // Red Kiln
            {
                Face(Copper,P(-.36f,-.04f),P(0,-.38f),P(.36f,-.04f),P(.06f,.09f));
                Face(Copper,P(-.36f,-.04f),P(.06f,.09f),P(-.14f,.44f));
                Face(Copper,P(.06f,.09f),P(.36f,-.04f),P(.26f,.24f));
                Face(Chalk,P(-.15f,-.16f,.24f),P(0,-.38f,.24f),P(.15f,-.16f,.24f),P(0,.076f,.24f));
            }
            else // hex nut
            {
                Disc(0,0,.395f,.225f,index%2==0 ? Chalk:Mustard,6);
                Disc(0,0,.19f,.24f,Glass,8);
            }
        }

        private void Merchandise(Resident p,float x,float span,float y,int trim,int frame)
        {
            int index=p.Index,ward=p.WardIndex;
            if(index is 0 or 3 or 8) // painted floats hanging from the transom
            {
                for(int k=-2;k<=2;k++)
                {
                    float u=x+k*span*.15f, v=1.37f+.145f*((k+index+2)%3);
                    Pane(u,(2+v)/2,.206f,.026f,2-v,Canvas,1);
                    Pane(u,v,.217f,.168f,.373f,k%2==0 ? Copper:Mustard,1);
                    Pane(u,v+.034f,.23f,.168f,.129f,Chalk,1);
                    Face(Chalk,WorldPoint(u-.084f,v-.1865f,.217f),
                        WorldPoint(u,v-.266f,.217f),WorldPoint(u+.084f,v-.1865f,.217f));
                }
                return;
            }
            if(index==21) // the Lyric's film strip
            {
                Pane(x,1.39f,.212f,span*.7f,.79f,Ink,1);
                for(int j=-1;j<=1;j++) Pane(x+j*span*.222f,1.39f,.226f,span*.2f,.481f,j==0 ? Pink:Lilac,1);
                foreach(int end in Sides)
                    for(int j=-5;j<=5;j++)
                        Pane(x+span*.061f*j,1.39f+end*.322f,.226f,.12f,.058f,Chalk,1);
                return;
            }
            if(index is 4 or 7 or 9 or 10 or 17 or 42 or 43) // frosted glass and opening hours
            {
                Pane(x,1.12f,.207f,span,.675f,Denim,1);
                Pane(x,1.39f,.22f,span,.066f,Chalk,1);
                Pane(x,1.316f,.22f,span,.04f,trim,1);
                Pane(x-.185f*span,1.508f,.234f,.47f,.624f,Canvas,1);
                for(int j=0;j<4;j++) Pane(x-.185f*span,1.696f-j*.118f,.248f,.351f,.06f,j==0 ? Red:Wood,1);
                return;
            }
            bool cases=ward==3 || index==5;
            int count=cases ? 3:7;
            float pitch=span*.77f/count;
            for(int k=0;k<count;k++)
            {
                float u=x+(k-(count-1)*.5f)*pitch;
                float high=.26f+Noise(index*11+k)*.36f;
                int color=ward==1 ? (k%3==1 ? trim:Ice):Bunting[(index+k)%Bunting.Length];
                if(index==5) // spools of line
                {
                    Pane(u,y+high/2,.215f,pitch*.64f,high,k==1 ? Aqua:Mustard,1);
                    foreach(int end in Sides)
                        Pane(u,y+high/2+end*(high/2-.04f),.23f,pitch*.84f,.085f,Chalk,1);
                    continue;
                }
                if(index==35) // three sizes of terracotta pots
                {
                    float r=pitch*.34f;
                    Face(k==1 ? Sand:Clay,WorldPoint(u-r,y+high,.217f),WorldPoint(u-r*.64f,y,.217f),
                         WorldPoint(u+r*.64f,y,.217f),WorldPoint(u+r,y+high,.217f));
                    Pane(u,y+high,.232f,r*2.27f,.1f,Brick,1);
                    continue;
                }
                Pane(u,y+high*.5f,.215f,pitch*.8f,high,color,1);
                if(ward==0) Pane(u,y+high+.067f,.215f,pitch*.34f,.134f,color,1);
                if(ward==2 && index!=24) Pane(u,y+high,.23f,pitch*.78f,.066f,Oak,1);
                if(ward!=1) Pane(u,y+high*.58f,.23f,pitch*.78f,cases ? .078f:.055f,cases ? Ink:Canvas,1);
            }
            Pane(x,y-.04f,.235f,span,.09f,frame,1);
        }

        private void Display(Resident p,int s,float w,int trim)
        {
            int ward=p.WardIndex;
            float x=s*(w*.25f+.33f), span=w*.5f-1.86f;
            bool plants=ward==2 || (ward==0 && p.Slot%3==0);
            int frame=ward==2 ? Wood:ward==0 ? Teal:Ink;
            float baseY=plants ? 1.09f:.78f;
            Box(x,1.43f,.075f,span+.24f,2.07f,.19f,frame);
            Pane(x,1.555f,.19f,span,1.63f,Glass,1);
            Pane(x,2.195f,.205f,span,.35f,(p.Index+s)%4==0 ? Warm:Denim,1);
            Pane(x,2,.235f,span,.09f,frame,1);
            if(s==(p.Slot%2==0 ? -1:1))
                TradeMark(x,(baseY+1.95f)*.5f,p.Index,trim);
            else Merchandise(p,x,span,baseY,trim,frame);
            foreach(int end in Sides)
                Pane(x+end*span*.421f,1.555f,.247f,.07f,1.66f,frame,1);
            if(plants)
            {
                Box(x,.62f,.244f,span+.32f,.36f,.59f,Wood);
                Pane(x,.72f,.55f,span+.31f,.06f,Oak,1);
                int count=Mathf.RoundToInt(span/.43f);
                for(int k=0;k<count;k++)
                {
                    float u=x+((k+.5f)/count-.5f)*span;
                    float growth=.165f+.053f*(k%2);
                    Drum(u,.78f,.36f,.19f,.23f,growth,k%2==0 ? Leaf:Jade,5,bottom:false);
                    Drum(u,.755f+growth,.38f,.11f,.084f,.126f,(k+p.Slot)%2==0 ? Gold:Magenta,4,bottom:false);
                }
            }
            else Box(x,.7f,.125f,span+.32f,.13f,.31f,ward==3 ? Steel:Chalk);
        }

        private void Entrance(Resident p,float d,int trim)
        {
            int ward=p.WardIndex;
            int frame=ward==0 ? Teal:ward==2 ? Wood:Ink;
            int door=ward switch { 0=>Wood, 1=>Teal, 2=>p.Slot%2==0 ? Jade:Rust, _=>Tile };
            // The centre line, door leaf and sill stay inside the existing
            // interaction area. Supports and displays flank that same opening.
            Box(0,1.29f,.062f,1.91f,2.58f,.17f,frame,bottom:false);
            Box(0,1.22f,.14f,1.52f,2.44f,.15f,door,bottom:false);
            Box(0,.085f,.34f,2.06f,.195f,.69f,Stone,bottom:false);
            Box(0,2.53f,.135f,2.04f,.15f,.31f,ward==3 ? Steel:trim);
            if(ward==1)
            {
                foreach(int s in Sides)
                {
                    Pane(s*.35f,1.45f,.23f,.573f,1.72f,Glass,1);
                    Pane(s*.35f,2.095f,.245f,.573f,.1f,trim,1);
                    Box(s*.122f,1.19f,.269f,.058f,.63f,.12f,Steel);
                }
                Pane(0,1.3f,.23f,.04f,2.22f,Ink,1);
            }
            else
            {
                Pane(0,1.784f,.23f,1.22f,1.03f,Glass,1);
                Pane(0,2.066f,.245f,1.22f,.07f,frame,1);
                Pane(0,1.784f,.26f,.07f,1.03f,frame,1);
                Pane(0,.711f,.23f,1.2f,.62f,frame,1);
                Pane(0,.711f,.246f,1.03f,.45f,door,1);
                if(ward!=3)
                {
                    Pane(0,1.11f,.23f,.54f,.11f,Gold,1);
                    Pane(0,1.11f,.245f,.43f,.04f,Truffle,1);
                }
                Box(-.62f,1.106f,.258f,.1f,.2f,.11f,ward==3 ? Steel:Gold);
            }
            Pane(0,.284f,.235f,1.4f,.128f,ward==3 ? Steel:Mustard,1);
            if(p.Dealer)
            {
                Box(.9f,1.88f,.228f,.31f,.47f,.26f,Ink);
                Pane(.9f,1.88f,.373f,.206f,.309f,Warm,1);
            }
            // Back doors face the harbour paths and service alleys.
            Box(0,1.22f,-d-.04f,1.52f,2.44f,.14f,frame,bottom:false);
            Pane(0,1.17f,-d-.13f,1.32f,2.34f,door,-1);
            Pane(0,1.83f,-d-.145f,.94f,.65f,Glass,-1);
            Pane(0,1.83f,-d-.16f,.062f,.65f,frame,-1);
            Box(-.52f,1.06f,-d-.152f,.18f,.09f,.11f,Steel);
            Box(0,2.53f,-d-.23f,1.92f,.15f,.52f,Ink);
        }

        private void Balcony(float w)
        {
            Box(0,5.74f,.07f,1.44f,2.11f,.16f,Wood);
            foreach(int s in Sides)
            {
                Pane(.31f*s,5.89f,.165f,.55f,1.48f,Glass,1);
                float end=s*(w*.5f-.25f);
                Box(end,5.53f,.57f,.13f,.12f,1.2f,Oak);
                Box(end,5.12f,.62f,.08f,.84f,.08f,Teal);
                Box(end,5.12f,1.18f,.11f,.85f,.11f,Teal);
            }
            Box(0,4.67f,.57f,w-.35f,.19f,1.31f,Wood);
            Box(0,5.53f,1.19f,w-.35f,.13f,.14f,Oak);
            int bars=Mathf.RoundToInt((w-.5f)/.56f);
            for(int j=1;j<bars;j++) Box((j/(float)bars-.5f)*(w-.5f),5.1f,1.18f,.06f,.85f,.08f,Teal);
        }

        // Each stripe is a continuous piece of canvas. Share edges exactly and
        // omit all the internal end faces of the old abutting striped boxes.
        private void CanvasAwning(float width,float reach,int color,bool scallops)
        {
            int count=width>8 ? 11:9;
            for(int j=0;j<count;j++)
            {
                float a=width*(j/(float)count-.5f), b=width*((j+1)/(float)count-.5f);
                int c=j%2==0 ? color:Chalk;
                var left=WorldPoint(a,2.65f,reach);
                var right=WorldPoint(b,2.65f,reach);
                var lo=WorldPoint(a,2.47f,reach);
                var hi=WorldPoint(b,2.47f,reach);
                void Cloth(Vector3 p,Vector3 q,Vector3 r,Vector3 t)
                {
                    Face(c,p,q,r,t);
                    Face(c,p,t,r,q);
                }
                Cloth(WorldPoint(a,2.99f,0),left,right,WorldPoint(b,2.99f,0));
                Cloth(left,lo,hi,right);
                if(scallops)
                {
                    var tip=WorldPoint((a+b)*.5f,2.36f,reach);
                    Face(c,lo,tip,hi);
                    Face(c,hi,tip,lo);
                }
            }
        }

        private void Fascia(Resident p,float w,int trim)
        {
            int ward=p.WardIndex,i=p.Slot;
            float signWidth=ward==1 || i%3==0 ? w-.47f:w*.8f;
            int enamel=ward switch { 0=>i%2==0 ? Pine:Delft, 1=>Ink, 2=>Truffle, _=>Ink };
            Box(0,3.6f,.168f,signWidth,1.23f,.37f,enamel);
            Box(0,4.22f,.23f,signWidth+.18f,.093f,.32f,trim);
            Label(0,3.6f,.38f,signWidth-.29f,1.02f,p.Dealer?p.District.House:Shops[ward,i],1);
            bool fabric=ward==2 || (ward==0 && i%2==0) || (ward==1 && i==4);
            bool hood=ward==3 && i is not (1 or 7 or 10);
            float width=hood ? 3.23f:w-.47f;
            float reach=hood ? .96f:ward==1 ? 1.78f:i%2==0 ? 1.59f:1.26f;
            if(fabric)
                CanvasAwning(width,reach,trim==Chalk ? (ward==2 ? Jade:Teal):trim,ward==2);
            else
            {
                Box(0,2.84f,reach*.5f-.02f,width,.21f,reach+.06f,Slate);
                Box(0,2.86f,reach,width+.07f,.14f,.105f,trim);
                if(ward==1)
                {
                    Box(0,2.758f,reach*.5f,width+.064f,.09f,reach+.048f,i%2==0 ? Pink:Ice);
                    for(int j=-4;j<=4;j++) Box(j*w*.1f,2.67f,reach-.1f,.12f,.13f,.16f,Lemon);
                }
            }
            foreach(int s in Sides)
            {
                float x=s*(width/2-.08f);
                Beam(new Vector3(x,hood ? 2.45f:2.12f,.1f),
                     new Vector3(x,fabric ? 2.67f:2.77f,reach-.09f),.11f,ward==2 ? Wood:Ink);
            }
        }

        private void Roof(Resident p,float h,int wall,int roof,Finish finish)
        {
            var lot=p.Address;
            int zone=p.WardIndex,i=p.Slot;
            float w=lot.Width,d=lot.Depth;
            if(zone==3 && i%2==0)
            {
                // The north lights, sloping roofs and triangular end walls all
                // meet along the same edge even on the shallow workshop lots.
                float step=d/3, lift=step*Mathf.Tan(25*Mathf.Deg2Rad);
                for(int k=0;k<3;k++)
                {
                    float z=-k*step;
                    Box(0,h+.085f+lift*.5f,z-step*.5f,w+.16f,.17f,step/Mathf.Cos(25*Mathf.Deg2Rad)+.09f,roof,pitch:-25);
                    Box(0,h+.065f+lift*.5f,z,w+.04f,lift+.06f,.12f,Glass);
                    for(int j=-2;j<=2;j++)
                        Pane(j*w*.176f,h+.065f+lift*.5f,z+.075f,.075f,lift,Ink,1);
                    foreach(int s in Sides)
                    {
                        var a=WorldPoint(s*w*.5f,h,z);
                        var b=WorldPoint(s*w*.5f,h,z-step);
                        var c=WorldPoint(s*w*.5f,h+.1f+lift,z);
                        if(s>0) Face(wall,a,b,c,finish:finish);
                        else Face(wall,c,b,a,finish:finish);
                    }
                }
            }
            else if(zone==2 || (zone==0 && i%3!=1) || (zone==3 && i==3))
            {
                // Each slope spans half the house. An eight-centimetre shift
                // leaves both panel ends inside the ridge cap without crossing.
                float pitch=30*Mathf.Deg2Rad, rise=d*.5f*Mathf.Tan(pitch);
                float run=d*.25f+.08f;
                foreach(int side in Sides)
                {
                    Box(0,h+rise-run*Mathf.Tan(pitch),-d*.5f+side*run,w+.47f,.23f,
                        d*.5f/Mathf.Cos(pitch),roof,pitch:side*30);
                    Vector3 e=WorldPoint(side*w/2,h,0);
                    Vector3 f=WorldPoint(side*w/2,h,-d);
                    Vector3 g=WorldPoint(side*w/2,h+rise,-d/2);
                    if(side>0) Face(wall,e,f,g,finish:finish);
                    else Face(wall,g,f,e,finish:finish);
                    float vent=side*(w*.5f+.04f);
                    Box(vent,h+rise*.42f,-d*.5f,.12f,.58f,.88f,Truffle);
                    for(int j=-1;j<=1;j++)
                        Pane(vent+side*.08f,h+rise*.42f+j*.13f,-d*.5f,.67f,.06f,Oak,side,true);
                }
                Box(0,h+rise-.02f,-d*.5f,w+.52f,.3f,.34f,Truffle);
                Box(w*.27f,h+rise*.6f,-d*.56f,.62f,rise+1.6f,.71f,Brick,finish:Finish.Warehouse);
                Box(w*.27f,h+rise*1.1f+.76f,-d*.56f,.79f,.19f,.83f,Tar);
                if(zone==2 && lot.Floors>1)
                {
                    Box(-1,h+.66f,-1.57f,1.83f,1.35f,1.72f,Canvas);
                    Box(-1,h+1.39f,-1.57f,2.16f,.16f,1.96f,roof);
                    Box(-1,h+.875f,-.69f,1.18f,.72f,.17f,Glass);
                    Pane(-1,h+.875f,-.59f,.08f,.72f,Wood,1);
                }
            }
            else
            {
                Box(0,h+.24f,-d*.5f,w-.18f,.24f,d-.15f,Slate);
                Box(-1.4f,h+.87f,-d*.52f,2.25f,1.32f,2.73f,Tile);
                Box(-1.4f,h+1.55f,-d*.52f,2.39f,.12f,2.84f,Steel);
                for(int j=0;j<4;j++) Pane(-1.4f,h+.625f+j*.2f,-d*.52f+1.38f,1.77f,.1f,Slate,1);
                Drum(w*.24f,h,-d*.7f,.39f,.39f,2,Ink,8);
            }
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
            bool mural=p.Index is 1 or 2 or 36;
            if(lot.Floors>1 && p.Index!=18)
            {
                // Continue the sign cornice around the shop to mark the first
                // residential storey. Stop short of the painted rear adverts.
                int course=zone switch { 0=>Chalk, 1=>Tile, 2=>Wood, _=>Slate };
                Box(0,4.19f,mural ? -d*.5f+.064f:-d*.5f,w+.19f,.17f,d+.12f,course);
            }
            foreach(int s in Sides)
            {
                float edge=s*(w*.5f-.19f);
                Box(edge,h/2,.09f,.29f,h+.08f,.25f,zone==3 ? Truffle:zone==1 ? Slate:Canvas,bottom:false);
                Box(edge,h/2,-d-.069f,.14f,h+.08f,.18f,Steel,bottom:false);
                if(zone==1)
                    Box(edge,h*.53f,.24f,.1f,h*.89f,.08f,i%2==0 ? Pink:Ice);
                Display(p,s,w,trim);
            }
            Entrance(p,d,trim);
            Elevations(p,w,d,trim,mural);
            if(lot.Floors>1 && (zone==0 || zone==2) && i%2==0) Balcony(w);
            Fascia(p,w,trim);
            Roof(p,h,wall,roof,finish);

            if(p.Dealer || (i%3==0 && zone!=2)) LightAt(0,3.86f,2.41f);
            if(p.Dealer && zone==1) Cinema(h,w);
            if(zone==1 && i==6)
            {
                for(int j=0;j<3;j++) Box(-2.6f,4.87f+j*3.83f,.34f,1.36f,.19f,.76f,Slate);
                Box(-2.6f,9,.97f,1.94f,8.9f,.6f,Ink);
                Box(-2.6f,9,1.29f,1.85f,8.82f,.05f,Pink);
                Box(-2.6f,9,1.34f,1.62f,8.51f,.06f,Wine);
                Label(-2.6f,9,1.38f,1.55f,7.88f,"H\nO\nT\nE\nL",1);
            }
            if(mural) HarbourMural(d,w,h,p.Index);
            if(p.Index==18) Record(w,d);
        }

        // The backs of the inn and the ice house face the auction shed.
        // Give their old painted adverts the full width of each gable.
        private void HarbourMural(float depth,float width,float height,int index)
        {
            float y=(height+3)*.5f, z=-depth-.025f, span=width*.82f;
            Box(0,y,z,span+.22f,height-3.085f,.06f,Canvas);
            Box(0,y,z-.058f,span,height-3.22f,.07f,index==36?Truffle:Teal);
            if(index==36)
            {
                Box(0,y+.65f,z-.12f,span-.09f,.13f,.066f,Gold);
                Box(0,y-.6f,z-.12f,span-.09f,.13f,.066f,Gold);
                Label(0,y,z-.16f,span-.5f,1.08f,"BELL   IRON");
                return;
            }
            float r=Mathf.Min(2.17f,span*.34f);
            for(int k=-6;k<=6;k++)
            {
                float t=k/6.5f;
                float size=2*r*Mathf.Sqrt(1-t*t);
                int color=k>2 ? Gold:k>=0 ? Copper:k>-4 ? Turquoise:Sky;
                Box(0,y+.48f+r*t,z-.12f,size,r*.137f,.066f,color);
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
                Box(0,y+.11f,z-.19f,3.18f,.31f,.11f,Ink);
                Box(0,y-.175f,z-.19f,2.61f,.26f,.11f,Ink);
            }
            else
            {
                foreach(int sign in Sides)
                {
                    float relief=z-(sign>0 ? .214f:.23f);
                    Beam(new Vector3(0,y+.31f,relief),new Vector3(1.17f*sign,y+1.14f,relief),.29f,Chalk);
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
            Box(x+.345f,3.6f,-depth/2,.18f,.33f,.33f,Chalk,roll:0,pitch:45);
        }

        private void Cinema(float height,float width)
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
            for(int j=-11;j<=11;j++)
            {
                float x=j*(width-.91f)/22;
                Box(x,4.28f,.4f,.16f,.14f,.13f,Lemon);
                Box(x,3.08f,.4f,.16f,.14f,.13f,Lemon);
            }
        }
    }
}
