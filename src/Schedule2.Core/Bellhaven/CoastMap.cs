using System;

namespace Schedule2.Core.Bellhaven
{
    public static partial class BellhavenPlan
    {
        // The western, transparent part of the overlay draws just the road on
        // Hyland's existing map. The new sheet continues at the same scale.
        public const int CoastLeft=146, CoastBottom=-209, CoastWidth=856, CoastHeight=820;

        public static Ink[] DrawCoast()
        {
            var result=new Ink[CoastWidth*CoastHeight];
            var town=DrawAtlas();
            const float edge=10.49f+1024/Scale;
            for (int row=0;row<CoastHeight;row++)
            {
                float z=CoastBottom+(row+.5f)/PixelsPerMetre;
                float cliff=Ridge+3+1.7f*MathF.Sin(z*.32f)+1.2f*MathF.Sin(z*.09f);
                for (int col=0;col<CoastWidth;col++)
                {
                    float x=CoastLeft+(col+.5f)/PixelsPerMetre;
                    int i=AtlasIndex((x-X,z-Z));
                    Ink c=x<edge-.5f ? Ink.Clear :
                        x<cliff-5 ? Ink.Hill : x<cliff ? Ink.Ridge :
                        i>=0 ? town[i] : Ink.Water;
                    if (x>=RoadStart && x<=QuayX)
                    {
                        float offset=Math.Abs(z-RoadZ(x));
                        if(offset<=4) c=offset>3 ? Ink.Rail : Ink.Avenue;
                        if(x>=Portal && x<=BridgeStart && offset<1.35f && (int)(x-Portal)%8<5)
                            c=Ink.Landmark;
                    }
                    result[row*CoastWidth+col]=c;
                }
            }
            return result;
        }
    }
}
