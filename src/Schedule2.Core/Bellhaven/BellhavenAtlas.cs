using System;

namespace Schedule2.Core.Bellhaven
{
    public static partial class BellhavenPlan
    {
        // The phone uses a single static image, including the rail spur and
        // house footprints. Unity overlays the moving pins and progress labels.
        public const int AtlasWidth=456, AtlasHeight=376, PixelsPerMetre=2;
        public enum Ink : byte { Water, Quay, Mile, Orchard, Works, Avenue, Lane, Trail, Rail, Roof, Landmark, Market, Clear, Hill, Ridge }

        public static bool OnBank(Point p,Point[] ring)
        {
            bool inside=false;
            Point a=ring[ring.Length-1];
            foreach(Point b in ring)
            {
                if((a.z>p.z)!=(b.z>p.z) && p.x<a.x+(p.z-a.z)*(b.x-a.x)/(b.z-a.z))
                    inside=!inside;
                a=b;
            }
            return inside;
        }

        public static int AtlasIndex(Point p)
        {
            int col=(int)MathF.Floor(p.x*PixelsPerMetre+AtlasWidth*.5f);
            int row=(int)MathF.Floor(p.z*PixelsPerMetre+AtlasHeight*.5f);
            return col<0 || row<0 || col>=AtlasWidth || row>=AtlasHeight ? -1 : row*AtlasWidth+col;
        }

        private static Point Pixel(int col,int row) =>
            new Point((col+.5f-AtlasWidth*.5f)/PixelsPerMetre, (row+.5f-AtlasHeight*.5f)/PixelsPerMetre);

        public static Ink[] DrawAtlas()
        {
            var atlas=new Ink[AtlasWidth*AtlasHeight];
            var cuts=new float[Math.Max(NorthBank.Length,SouthBank.Length)];
            foreach(var bank in new[]{NorthBank,SouthBank})
            {
                for(int row=0;row<AtlasHeight;row++)
                {
                    float z=Pixel(0,row).z;
                    int n=0;
                    Point a=bank[bank.Length-1];
                    foreach(var b in bank)
                    {
                        if((a.z>z)!=(b.z>z)) cuts[n++]=a.x+(z-a.z)*(b.x-a.x)/(b.z-a.z);
                        a=b;
                    }
                    Array.Sort(cuts,0,n);
                    for(int k=1;k<n;k+=2)
                    {
                        int first=(int)MathF.Ceiling(cuts[k-1]*PixelsPerMetre+AtlasWidth*.5f-.5f);
                        int end=(int)MathF.Ceiling(cuts[k]*PixelsPerMetre+AtlasWidth*.5f-.5f);
                        for(int i=first;i<end;i++)
                            atlas[row*AtlasWidth+i]=(Ink)(1+Zone(X+Pixel(i,row).x,Z+z));
                    }
                }
            }

            void Disc(Point centre,float radius,Ink paint,bool water=false)
            {
                int cx=(int)(centre.x*PixelsPerMetre)+AtlasWidth/2;
                int cy=(int)(centre.z*PixelsPerMetre)+AtlasHeight/2;
                int half=(int)MathF.Ceiling(radius*PixelsPerMetre)+1;
                for(int row=Math.Max(0,cy-half);row<=Math.Min(AtlasHeight-1,cy+half);row++)
                for(int col=Math.Max(0,cx-half);col<=Math.Min(AtlasWidth-1,cx+half);col++)
                {
                    int slot=row*AtlasWidth+col;
                    if(!water && atlas[slot]==Ink.Water) continue;
                    Point d=Pixel(col,row)-centre;
                    if(d.x*d.x+d.z*d.z<=radius*radius) atlas[slot]=paint;
                }
            }

            foreach(var road in Streets)
            {
                Ink paint=road.Kind switch { Way.Avenue=>Ink.Avenue, Way.Lane=>Ink.Lane, Way.Trail=>Ink.Trail, _=>Ink.Rail };
                for(int i=1;i<road.Path.Length;i++)
                {
                    Point a=road.Path[i-1],v=road.Path[i]-a;
                    int steps=(int)MathF.Ceiling(v.Length*PixelsPerMetre);
                    for(int k=0;k<steps;k++) Disc(a+v*(k/(float)steps),road.Width*.5f,paint);
                }
            }
            foreach(var (x,s,n,w) in Bridges)
                for(float z=s;z<n;z+=.5f)
                    for(float dx=-w*.5f;dx<w*.5f;dx+=.5f)
                        atlas[AtlasIndex((x+dx,z))]=Ink.Avenue;
            Disc(ClockSquare,10,Ink.Lane);
            foreach(var group in new[]{Addresses,Terraces})
                foreach(var lot in group)
                    for(float x=-lot.Width/2;x<=lot.Width/2;x+=.32f)
                    for(float z=0;z<=lot.Depth;z+=.32f)
                        atlas[AtlasIndex(lot.Position(x,-z))]=Ink.Roof;
            foreach(var p in new Point[]{ ClockSquare,(-97,-40),Wheel,Mill,(43,77),(19,-80),(94,27) })
                Disc(p,3.4f,Ink.Landmark);
            Disc((-45,-66),2.3f,Ink.Market);
            return atlas;
        }
    }
}
