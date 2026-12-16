using UnityEngine;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        // The tram car stays parked at the waterfront. Travel is entirely local
        // to the player who uses the ticket machine.
        private void Tram()
        {
            const float z = -85.7f;
            const float x = -16;
            foreach (int side in Sides)
            {
                Box(-18,.07f,z+side*.92f,25,.12f,.13f,Steel);
                Box(x+side*5.14f,.7f,z,2.76f,1.13f,2.34f,Ink);
                Box(x+side*7.16f,2.2f,z,.13f,1.35f,2.54f,Glass);
                Box(x+side*7.26f,1.32f,z,.07f,.38f,2.41f,Chalk);
                Box(x+side*7.34f,1.28f,z,.14f,.42f,.42f,Lemon);
                Box(x,2.41f,z+side*1.47f,13.82f,1.42f,.12f,Glass);
                Box(x,1.64f,z+side*1.51f,14.27f,.14f,.12f,Mustard);
                for (int panel=-5; panel<=5; panel++)
                    Box(x+panel*1.36f,2.4f,z+side*1.56f,.1f,1.53f,.13f,Chalk);
            }
            Box(x,1.89f,z,14.31f,2.84f,2.9f,Teal,true);
            Box(x,3.35f,z,14.75f,.23f,3.24f,Chalk);
            Box(x,3.63f,z,11.54f,.34f,2.45f,Slate);
            Box(x,3.23f,z+1.63f,7.9f,.68f,.12f,Ink);
            Label(x,3.24f,z+1.71f,7.49f,.57f,"03   HYLAND   •   BELLHAVEN",1);
            foreach (int step in new[]{ -5, 5 })
            {
                Box(x+step,1.67f,z+1.62f,1.94f,2.58f,.14f,Ink);
                foreach (int d in Sides)
                {
                    Box(x+step+d*.44f,1.71f,z+1.71f,.81f,2.36f,.1f,Mustard);
                    Box(x+step+d*.44f,2.21f,z+1.79f,.61f,1.12f,.09f,Glass);
                    Box(x+step+d*1.43f,4.35f,z,.14f,3.16f,.18f,Ink,roll:d*64);
                }
            }
            foreach(int post in new[]{-28,-6})
            {
                Box(post,3.03f,z,.17f,6.06f,.17f,Ink,true);
                Box(post,5.66f,z, .22f,.22f,2.55f,Slate);
            }
            Box(-17,5.63f,z,22,.08f,.08f,Ink);
            for(int i=-27;i<=-6;i++) Box(i,.055f,z+2.01f,.68f,.08f,.24f,Mustard);
        }

    }
}
