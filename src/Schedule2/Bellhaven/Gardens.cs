using UnityEngine;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        // Surveyed tree pits stay clear of shop entrances, handoffs, the track,
        // and all bridge approaches. Only the canopy varies between sites.
        private static readonly Point[][] Groves = {
            new Point[] {
                (-86,-19),(-89,-38),(-7,-37),(-25,-68),(-67,-63),(-7,-43),(-101,-26),(-76,-44),
                (-9,-28),(-21,-62),(-12,-65),(-64,-66),(-40,-11),(-61,-65),(-86,-44),(-92,-49),
                (-70,-52),(-54,-53),(-25,-54),(-73,-9),(-101,-48),(-41,-19),(-62,-27),(-73,-36),
                (-99,-25),(-17,-27),(-62,-33),
            },
            new Point[] {
                (77,-63),(19,-12),(95,-14),(16,-18),(60,-30),(-2,-33),(5,-50),(79,-35),
                (-1,-69),(25,-44),(53,-64),(79,-27),(54,-13),(11,-13),(52,-51),(70,-5),
                (58,-6),(98,-5),(55,-77),(9,-79),(42,-53),(43,-15),(5,-9),(3,-57),
                (5,-71),(102,-21),(39,-37),(77,0),(47,-21),(93,-53),(95,-24),(68,-63),
                (87,-50),(35,-69),(60,-73),(11,-46),(87,-2),(22,-38),(-3,-27),(37,-75),
                (-5,-63),(20,-57),(-3,-48),(68,-49),(19,-63),(31,-56),(48,-11),
            },
            new Point[] {
                (-90,28),(-13,73),(-88,55),(-13,43),(-97,-2),(-3,52),(-26,26),(-10,63),
                (-77,59),(-35,34),(-88,48),(-26,14),(-31,27),(-26,58),(-29,53),(-46,7),
                (-18,28),(-31,82),(-92,45),(-66,15),(-24,71),(-46,14),(-26,79),(-102,2),
                (-17,79),(-92,19),(-14,56),(-29,32),(-97,20),(-99,8),(-90,36),(-8,77),
                (-22,19),(-8,48),(-10,36),(-75,31),(-45,80),(-96,3),(-22,31),(-29,19),
                (-10,69),(-15,51),(-40,80),(-74,63),(-16,66),(-50,79),(-81,4),(-16,17),
                (-3,45),(-5,61),(-81,31),(-88,22),(-21,65),(-36,27),(-84,59),(-80,55),
                (-91,14),(-97,13),(-17,46),(-61,35),(-89,-1),(-40,6),(-15,22),(-6,56),
                (-15,38),(-78,27),(-52,7),(-26,46),(-103,-4),(-93,40),(-56,66),(-19,74),
                (-36,83),(-96,27),(-3,75),(-62,10),(-21,82),(-31,9),(-77,7),(-30,37),
                (-84,51),(-61,69),(-67,21),(-16,61),
            },
            new Point[] {
                (102,15),(100,26),(55,63),(-3,18),(38,58),(85,17),(67,72),(53,35),
                (9,14),(46,35),(19,54),(86,62),(47,8),(42,16),(90,23),(77,19),
                (31,63),(22,76),(59,21),(94,15),(86,56),(103,32),(35,44),(7,63),
                (36,16),(75,70),(98,39),(24,28),(12,26),(96,33),(59,75),(49,52),
                (29,4),
            },
        };

        private GameObject? _footprint;

        // The property is a sibling of our NavMeshSurface. Reserve the lot
        // during the one-time bake, then let the native door and steps handle
        // player collision. No permanent box collider across the entrance.
        internal void ReleaseFootprint()
        {
            if (_footprint == null) return;
            _footprint.SetActive(false);
            UnityEngine.Object.Destroy(_footprint);
            _footprint = null;
        }

        private void LaundryFront()
        {
            var lot = Laundry;
            Frame(lot.Front.x, lot.Front.z, lot.Yaw);
            _footprint = Solid(LaundryName, new Vector3(0, 2.5f, -lot.Depth/2),
                new Vector3(lot.Width, 5, lot.Depth)).gameObject;
            Box(0,4,.11f,5.22f,1.16f,.19f,Teal);
            Box(0,4,.216f,5,.98f,.04f,Ink);
            Label(-.39f,4,.268f,3.85f,1,"HIGH TIDE LAUNDRY",1);
            // A porthole with a wave and two bubbles on the fascia.
            for (int i=0; i<12; i++)
            {
                float angle = i * Mathf.PI / 6;
                Box(1.99f + .33f*Mathf.Cos(angle), 4 + .33f*Mathf.Sin(angle), .26f,
                    .06f,.18f,.04f, Ice, roll:i*30);
            }
            Box(1.99f,3.92f,.26f,.46f,.064f,.05f,Aqua,roll:10);
            Box(1.9f,4.09f,.26f,.12f,.12f,.05f,Chalk,roll:45);
            Box(2.07f,4.16f,.26f,.08f,.08f,.05f,Mint,roll:45);
            Box(0,4.6f,.24f,5.38f,.1f,.64f,Teal);
            Box(0,4.53f,.51f,5.22f,.06f,.05f,Ice);
            LightAt(0,3.37f,1.12f);
        }

        private void Gardens(bool laundry)
        {
            if (laundry) LaundryFront();
            for(int i=laundry ? 1 : 0;i<Terraces.Length;i++) Cottage(Terraces[i],i);
            Flush("Back lane cottages");
            for(int zone=0;zone<Groves.Length;zone++)
            {
                int i=0;
                foreach(Point p in Groves[zone]) Tree(p,zone,++i+zone*104);
                Flush(Wards[zone].Name+" planting",false);
            }
            Frame();
            foreach(Point p in new Point[]{(-88,-34),(-71,-17),(-56,-26),(-53,-18),(-38,-29),(-22,-22),
                (-20,-39),(-26,-46),(-51,-60),(-39,-61),(-11,3),(-70,6),(-72,23),(-23,44),(-46,61),
                (1,-9),(13,-35),(29,-29),(42,-35),(63,-16),(66,1),(62,17),(11,21),(23,23),(43,31),
                (60,54),(28,44),(28,63),(70,31),(86,-17),(75,-60),(8,-66),(2,-60)})
                Lamp(p.x,p.z);
            // Wash and bunting across the alley behind the auction.
            Clothesline(new Vector3(-61,4.51f,-37),new Vector3(-55,6.21f,-52));
            Clothesline(new Vector3(-38,5,-62),new Vector3(-23,4,-58));
            Clothesline(new Vector3(-76,8.5f,46),new Vector3(-67,9.61f,47));
            Clothesline(new Vector3(11,6,-33),new Vector3(23,7,-27));
            Bench(-57,-61,128);
            Bench(-81,-44,174);
            Bench(67,-4,-120);
            Bench(34,-8,-148);
            Bench(14,-76,-112);
            Bench(50,-53,-89);
            Bench(38,62,122);
            Bench(-76,47,110);
            Bench(-27,60,43);
        }

        private void Clothesline(Vector3 a,Vector3 b)
        {
            float yaw=Bearing(new Point(a.z-b.z,b.x-a.x));
            Vector3 last=a;
            for(int j=1;j<=12;j++)
            {
                float t=j/12f;
                Vector3 p=Vector3.Lerp(a,b,t)-Vector3.up*(4.4f*t*(1-t));
                Beam(last,p,.033f,Truffle);
                if(j>1 && j<12 && j%4!=1)
                {
                    Vector3 m=(p+last)*.5f;
                    int color=Bunting[(j+(int)Mathf.Abs(a.x))%Bunting.Length];
                    Box(m.x,m.y-.44f,m.z,.62f,.88f,.06f,color,yaw:yaw,pitch:11);
                    if(j%3!=0) Box(m.x,m.y-.19f,m.z,1,.34f,.069f,color,yaw:yaw,pitch:11);
                }
                last=p;
            }
        }

        private void Cottage(Lot lot,int i)
        {
            var p=lot.Front;
            Frame(p.x,p.z,lot.Yaw,Ground(p.x,p.z));
            int wall=i switch { 1 or 4 or 10=>Sky, 3 or 6=>Clay, 5 or 11=>Cream, 8 or 12=>Blush, 0 or 13=>Jade, _=>Chalk };
            float w=lot.Width,d=lot.Depth,h=lot.Floors*3.01f+.66f;
            Box(0,h*.5f,-d*.5f,w,h,d,wall,true,bottom:false);
            Box(0,.28f,-d*.5f,w+.15f,.58f,d+.14f,Slate,bottom:false);
            Box(0,1.27f,.04f,1.4f,2.56f,.18f,Wood);
            Box(0,1.85f,.15f,1,.77f,.1f,Glass);
            Box(0,2.66f,.36f,1.96f,.16f,.94f,Teal,pitch:15);
            // Letter slots, porch lights and window boxes.
            Box(0,1.14f,.145f,.51f,.11f,.05f,Mustard);
            Box(-.48f,.87f,.17f,.1f,.19f,.09f,Gold);
            Box(.96f,1.94f,.11f,.23f,.37f,.21f,Ink);
            Box(.96f,1.93f,.22f,.15f,.24f,.09f,Warm);
            foreach(int s in Sides)
            {
                if ((i+s)%3==0)
                {
                    float x=w*.31f*s;
                    Box(x,.78f,.42f,w*.23f,.31f,.51f,Terracotta);
                    for(int j=-2;j<=2;j++)
                    {
                        float dx=x+j*w*.043f;
                        Drum(dx,.91f,.38f,.14f,.17f,.19f,Leaf,5);
                        Drum(dx,1.07f,.38f,.08f,.1f,.11f,j%2==0 ? Blush:Gold,5);
                    }
                }
                for(int j=0;j<lot.Floors;j++)
                {
                    Window(w*.31f*s,1.53f+j*3.05f,0,1,w*.19f,(j+i+s)%4==0);
                    Window(w*.26f*s,1.53f+j*3.05f,-d,-1,w*.18f,(i+j+s+1)%4==0);
                    Box(s*w*.5f,1.57f+j*3,-d*.36f,.12f,1.42f,1.84f,Ink);
                    Pane(s*(w*.5f+.09f),1.57f+j*3,-d*.36f,1.62f,1.26f,Glass,s,true);
                }
                Box(s*w*.25f,h+w*.145f,-d*.5f,w*.61f,.24f,d+.57f,i%3==0 ? Teal:i%2==0 ? Tile:Rust,roll:-30*s);
                float z=s<0?-d:0;
                Vector3 a=WorldPoint(-w*.5f,h,z), b=WorldPoint(w*.5f,h,z), c=WorldPoint(0,h+w*.289f,z);
                Face(wall,a,b,c);
                Face(wall,c,b,a);
                Box(0,h+.54f,z,.82f,.75f,.21f,Wood);
                Box(s*(w*.5f-.12f),h/2,.05f,.18f,h+.08f,.2f,Oak,bottom:false);
            }
            Box(-w*.23f,h+.25f*w,-d*.64f,.8f,w*.36f,.76f,Brick);
            Box(-w*.23f,h+.43f*w,-d*.64f,.95f,.15f,.91f,Ink);
        }

        // Offset facet rings let adjoining leaves form one asymmetric crown.
        private void Crown(Vector3 local,float r,float h,int c,int seed)
        {
            Vector3 center=_pivot+_basis*local;
            Vector3 up=Vector3.up*h;
            Vector3 Ray(int i)
            {
                float a=i*1.0471976f;
                return new Vector3(Mathf.Sin(a),0,Mathf.Cos(a))*(r*(.83f+.36f*Noise(i%6+seed)));
            }
            Vector3 last=Ray(0);
            for(int i=1;i<=6;i++)
            {
                Vector3 next=Ray(i);
                Vector3 lo=center+last-up*.34f, hi=center+last*.88f+up*.49f;
                Vector3 lo2=center+next-up*.34f, hi2=center+next*.88f+up*.49f;
                Face(c,center-up,lo2,lo);
                Face(c,lo,lo2,hi2,hi);
                Face(c,hi,hi2,center+up);
                last=next;
            }
        }

        private void Tree(Point p,int zone,int i)
        {
            float size=.8f+Noise(i+21)*.59f;
            bool orchard=zone==2, palm=zone==1 && p.x>28 && i%3!=0;
            float y=Ground(p.x,p.z);
            if(orchard) Oval(p,2.2f*size,1.84f*size,i%4==0 ? Grass:Moss,9,9);
            else if(!palm) Oval(p,1.64f,1.44f,Moss,11,10);
            Frame(p.x,p.z,i*137.5f,y);
            float h=(palm?6.2f:3.47f)*size;
            Solid("Tree",new Vector3(0,1.33f,0),new Vector3(.59f,3.05f,.59f));
            Drum(0,-.34f,0,.35f*size,.165f*size,h+.4f,palm ? Oak:Bark,7,bottom:false);
            if(palm)
            {
                for(int j=0;j<9;j++)
                {
                    float angle=j*2.396f;
                    Vector3 axis=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*size;
                    Vector3 tip=WorldPoint(0,h,0), elbow=tip+axis*1.52f+Vector3.up*(.7f+Noise(j)*1.03f);
                    Vector3 far=tip+axis*3.14f-Vector3.up*(.84f-Noise(j+i)*1.1f);
                    Vector3 side=Vector3.Cross(axis,Vector3.up)*.59f;
                    int color=j%3==0 ? Apple:j%2==0 ? Leaf:Jade;
                    var ridge=elbow+Vector3.up*.24f;
                    foreach(int s in Sides)
                    {
                        // Both sides of a folded frond must use the same diagonal.
                        var edge=elbow-side*s;
                        Face(color,tip,edge,ridge);
                        Face(color,ridge,edge,far);
                        Face(color,ridge,edge,tip);
                        Face(color,far,edge,ridge);
                    }
                }
                for(int k=0;k<4;k++) Drum(k%2*.4f-.2f,h-.36f,k/2*.4f-.2f,.19f,.26f,.54f,Wood,6);
            }
            else if(orchard && (i%4==0 || p.x< -87))
            {
                for(int j=0;j<3;j++)
                    Drum(0,(1.7f+j*1.68f)*size,0,(2.57f-.41f*j)*size,0,(4.32f-.29f*j)*size,
                        j==0?Pine:j==1?Jade:Leaf,8);
            }
            else
            {
                bool blossom=orchard && i%5==1;
                int c=blossom ? Blush:i%3==0 ? Apple:i%2==0 ? Leaf:Jade;
                Crown(new Vector3(0,h*1.48f,0),2.01f*size,2.19f*size,blossom ? Lilac:c,i);
                for(int j=0;j<3;j++)
                {
                    var tip=new Vector3(Mathf.Sin(j*2.094f)*1.49f*size,h*(.98f+Noise(i*3+j)*.31f),Mathf.Cos(j*2.094f)*1.49f*size);
                    Beam(Vector3.up*h*.63f,tip,.21f*size,Bark);
                    Crown(tip,1.43f*size,1.66f*size,j==0 ? c:blossom ? Blush:i%2==1 ? Leaf:Apple,i+j+13);
                    if(orchard && !blossom)
                        Drum(tip.x*1.84f,tip.y-.65f,tip.z*1.84f,.17f,.14f,.3f,Red,5);
                }
            }
            if(i%3!=0)
            {
                Crown(new Vector3(.47f,.27f,.35f),.77f,.59f,Leaf,i);
                Crown(new Vector3(-.39f,.28f,-.49f),.61f,.52f,i%3==1 ? Apple:Lime,i+2);
                if(i%2==0) for(int j=0;j<5;j++)
                    Drum(-.8f+j*.37f,.71f,.14f+j*.09f,.115f,.16f,.19f,j%2==0 ? Mustard:Chalk,5);
            }
        }
    }
}
