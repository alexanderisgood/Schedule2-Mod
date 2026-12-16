using System;
using UnityEngine;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    // The terrain stops at the east edge of Hyland. Continue its actual height
    // down to the water, leaving an opening below the ledge at the tunnel.
    internal sealed partial class StreetMesh
    {
        private void Cliffs(Func<float,float> height)
        {
            const int ledge = 7;
            const float opening = 6;
            Vector3[] Section(int z)
            {
                float crest=height(z);
                float shelf=Mathf.Clamp01((Mathf.Abs(z-QuayZ)-opening)/14);
                float swell=.5f+.31f*Mathf.Sin(z*.163f)+.19f*Mathf.Cos(z*.33f);
                float shoulder=Ridge+3.7f+shelf*(.54f+2.7f*swell+Noise(z+728));
                float toe=shoulder+shelf*(1.2f+Noise(z+56)*2.5f);
                float high=Mathf.Max(crest-1,-8);
                float low=Mathf.Min(high,Y+6.21f+shelf*(Noise(z+78)*3+6*swell-4));
                float depth=high-low;
                float bench=low+depth*(.29f+.29f*swell+.08f*Noise(z+234));
                float drift=1.6f*Mathf.Sin(z*.26f)+.54f*Noise(z+1);
                float cap=Ridge+.63f+Noise(z)*.85f;
                Vector3 V(float x,float y,float shift=0) => new(x-X,y-Y,z-Z+shift);
                return new[]{
                    V(Ridge-.7f,crest-.86f), V(cap,crest+.21f+Noise(z+441)*.43f),
                    V(cap+.68f,high-depth*(.04f+.12f*Noise(z+4)),drift*.45f),
                    V(shoulder-1.8f,bench+(high-bench)*(.32f+.38f*Noise(z+87)),drift),
                    V(shoulder-2.06f,bench,drift*.4f),
                    V(shoulder+.25f,bench-depth*.04f,drift*.42f),
                    V(shoulder-.36f+Noise(z+88)*1.35f,low+(bench-low)*.44f,-drift*.76f),
                    V(shoulder,low), V(toe,Mathf.Min(low-.3f,1+Noise(z+49)*2)), V(toe+.48f,-11)
                };
            }
            void StoneFace(int color,Vector3 a,Vector3 b,Vector3 c)
            {
                var finish = color == Moss || color == Leaf ? Finish.Paint : Finish.Cliff;
                Face(color,a,b,c,finish:finish);
                Face(color,c,b,a,finish:finish);
            }
            var left=Section(-270);
            for (int z=-268;z<=242;z+=2)
            {
                var right=Section(z);
                if (left[1].y < -4 && right[1].y < -4)
                {
                    left=right;
                    continue;
                }
                bool mouth=Mathf.Abs(z-1-QuayZ)<opening;
                for (int k=0;k<(mouth?ledge:right.Length-1);k++)
                {
                    float f=Noise(887*k+z);
                    int shade=k==0 || k==4 ? Moss : k==1 ? (f<.53f ? Moss : Leaf) :
                        k>=ledge ? (f<.5f ? Slate : Rock) : (f<.13f ? Truffle : f<.66f ? Rock : Pebble);
                    StoneFace(shade,left[k],right[k],right[k+1]);
                    StoneFace(k==2 && f>.63f ? Rock : shade,left[k],right[k+1],left[k+1]);
                }
                if (right[1].y>11)
                {
                    // Plant on the shared lip of each shelf, set back from the drop.
                    var rim=Vector3.Lerp(right[1],right[0],.36f);
                    var grove=Vector3.Lerp(right[5],right[4],.54f);
                    if (Noise(z+513)<.52f) Fir(rim,3.3f+Noise(z+794)*5.71f);
                    if (Noise(z+61)<.43f) Fir(grove,2.6f+Noise(z+45)*3.7f);
                    if (Noise(z+82)<.55f)
                        Crown(grove,1.65f+Noise(z+1),1.28f,Noise(z+62)>.62f ? Leaf : Jade,z);
                    if (!mouth && Mathf.Abs(z-QuayZ)>9)
                    {
                        var at=right[ledge];
                        if (Noise(z+98)<.37f)
                            Crown(at-Vector3.right,1.6f+Noise(z+29)*1.7f,2.5f,Rock,z);
                        if (Noise(z+7)<.53f)
                        {
                            float x=right[ledge+1].x+Noise(z+21), r=.63f+Noise(z)*1.63f;
                            Crown(new Vector3(x,-2.74f,z-Z),r,r*1.25f,Noise(z+67)<.5f ? Rock:Slate,z+38);
                            Box(x+r,-2.61f,z-Z,.13f,.036f,r*1.78f,Wave,yaw:13);
                        }
                    }
                }
                left=right;
                if (z==-138 || z==-6 || z==120 || z==242) Flush("Headland • rock face",false);
            }
            foreach (int s in Sides)
                Box(BridgeStart-X-1.9f,.69f,QuayZ-Z+5.54f*s,4.25f,11.68f,1.27f,Rock);
            Box(BridgeStart-X-1.93f,5.56f,QuayZ-Z,3.92f,2.7f,12.13f,Rock);
            Flush("West light • tunnel shoulders",false);
        }

        private void Fir(Vector3 at,float height)
        {
            Drum(at.x,at.y-.64f,at.z,.16f,.10f,.64f+height*.52f,Bark,5,bottom:false);
            for (int i=0;i<3;i++)
            {
                float r=height*(.32f-i*.062f);
                Drum(at.x,at.y+height*(.19f+i*.206f),at.z,r,0,height*.46f,
                    i==0 ? Pine : i==1 ? Jade : Leaf,6);
            }
        }
    }
}
