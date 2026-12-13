using System.Collections.Generic;
using UnityEngine;

namespace Schedule2.Boards
{
    internal sealed partial class BoostArt
    {
        private enum Ink { Rubber, Grip, Blue, Alloy, Silver, Orange, Gold, Mint, Ice, Hot, Ember }
        private static readonly int[] Swatches =
        {
            0x101121, 0x232943, 0x274b75, 0x698199, 0xc4ddee, 0xff6c1b, 0xffbd33,
            0x0afbd7, 0xaefaff, 0xfff4ac, 0xff3624
        };

        private static Color32 ColorOf(Ink ink)
        {
            int rgb = Swatches[(int)ink];
            return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }

        // All the fixed parts share one mesh. Each triangle samples a single paint chip.
        private sealed class Model
        {
            internal readonly List<Vector3> Points = new();
            internal readonly List<Ink> Paint = new();

            private void Face(Vector3 a, Vector3 b, Vector3 c, Ink ink)
            {
                Points.Add(a);
                Points.Add(b);
                Points.Add(c);
                Paint.Add(ink);
            }

            private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Ink ink)
            {
                Face(a, b, c, ink);
                Face(c, d, a, ink);
            }

            internal void Upload(Mesh mesh)
            {
                var indices = new int[Points.Count];
                var uv = new Vector2[Points.Count];
                for (int i = 0; i < indices.Length; ++i)
                {
                    indices[i] = i;
                    uv[i] = new Vector2(((int)Paint[i / 3] + .5f) / Swatches.Length, .5f);
                }
                GameBridge.SetUnityArray(mesh, "vertices", Points.ToArray());
                GameBridge.SetUnityArray(mesh, "uv", uv);
                GameBridge.SetUnityArray(mesh, "triangles", indices);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }

            // Turn a cross-section around the requested axis. The profile can fold
            // back into the centre to form recessed wheel hubs and the nozzle throat.
            private void Turn(Vector3 origin, Vector3 axis, int sides,
                params (float along, float radius, Ink paint)[] rings)
            {
                var right = Vector3.Cross(Vector3.up, axis).normalized;
                var up = Vector3.Cross(axis, right);
                for (int i = 0; i < sides; ++i)
                {
                    Vector3 Ray(int k)
                    {
                        float angle = k * (2 * Mathf.PI / sides);
                        return right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                    }
                    var u = Ray(i);
                    var v = Ray(i + 1);
                    var a = origin + axis * rings[0].along;
                    var b = a;
                    for (int j = 1; j < rings.Length; ++j)
                    {
                        var (along, radius, paint) = rings[j];
                        var at = origin + axis * along;
                        var c = at + v * radius;
                        var d = at + u * radius;
                        if (rings[j - 1].radius > 0) Face(a, b, c, paint);
                        if (radius > 0) Face(c, d, a, paint);
                        a = d;
                        b = c;
                    }
                }
            }

            private void Deck()
            {
                // Upturned nose and tail, a rolled gold rim and inset racing stripes.
                var rows = new (float z, float y, float w)[]
                {
                    (-.45f,.040f,.045f), (-.431f,.035f,.084f), (-.386f,.020f,.113f),
                    (-.305f,0,.125f), (-.18f,0,.117f), (0,0,.112f), (.18f,0,.117f),
                    (.305f,0,.125f), (.382f,.020f,.119f), (.423f,.035f,.093f),
                    (.445f,.043f,.054f), (.45f,.045f,.026f)
                };
                float[] lanes = { -1, -.924f, -.84f, -.77f, .77f, .84f, .924f, 1 };
                Vector3 At(int i, float lane, float y = 0) =>
                    new(rows[i].w * lane, rows[i].y + y, rows[i].z);
                for (int i = 0; i + 1 < rows.Length; ++i)
                {
                    int k = i + 1;
                    for (int j = 0; j + 1 < lanes.Length; j++)
                    {
                        float l = lanes[j], r = lanes[j + 1];
                        Ink paint = j switch
                        {
                            0 or 6 => Ink.Orange,
                            2 or 4 => Ink.Mint,
                            3 => i is 0 or 10 ? Ink.Gold : Ink.Grip,
                            _ => Ink.Rubber
                        };
                        Quad(At(i,l), At(k,l), At(k,r), At(i,r), paint);
                        Quad(At(i,r,-.02f), At(k,r,-.02f), At(k,l,-.02f), At(i,l,-.02f),
                            j == 3 ? Ink.Blue : paint);
                    }
                    void Edge(int a, int b, float side) =>
                        Quad(At(a,side), At(b,side), At(b,side,-.02f), At(a,side,-.02f), Ink.Gold);
                    Edge(i, k, 1);
                    Edge(k, i, -1);
                }
                foreach (int end in new[] { 0, rows.Length - 1 })
                {
                    int s = end == 0 ? 1 : -1;
                    Quad(At(end,-s), At(end,s), At(end,s,-.02f), At(end,-s,-.02f), Ink.Gold);
                }

                // Stacked swept chevrons on the grip and the underside.
                for (int i = 0; i < 3; ++i)
                {
                    float z = .18f - i * .097f;
                    float w = .083f - i * .01f;
                    foreach (int side in new[] { -1, 1 })
                    {
                        Vector3 a = new(0, .001f, z), b = new(side * w, .001f, z - .098f);
                        Vector3 c = new(side * w, .001f, z - .127f), d = new(0, .001f, z - .045f);
                        if (side < 0) (a, b, c, d) = (d, c, b, a);
                        Ink ink = i == 0 ? Ink.Ice : i == 1 ? Ink.Mint : Ink.Orange;
                        Quad(a, b, c, d, ink);
                        Vector3 offset = Vector3.down * .022f;
                        Quad(d + offset, c + offset, b + offset, a + offset, ink);
                    }
                }
            }

            internal void Board()
            {
                Deck();
                foreach (float z in new[] { -.252f, .252f })
                {
                    Vector3 axle = new(0, -.055f, z);
                    Turn(axle, Vector3.right, 8, (-.10f,0,Ink.Blue), (-.10f,.012f,Ink.Blue),
                        (.10f,.012f,Ink.Alloy), (.10f,0,Ink.Blue));
                    foreach (int side in new[] { -1, 1 })
                    {
                        var support = new Vector3(side * .047f, -.055f, z);
                        Turn(support, Vector3.forward, 6, (-.019f,0,Ink.Blue), (-.019f,.018f,Ink.Blue),
                            (.019f,.018f,Ink.Alloy), (.019f,0,Ink.Blue));
                        // Fork sides reach up to the deck. Both profiles are mirrored.
                        Vector3 corner = new(side * .02f, -.02f, z);
                        Vector3 down = (support - corner).normalized;
                        Turn(corner, down, 6, (0,0,Ink.Blue), (0,.026f,Ink.Alloy),
                            (.046f,.012f,Ink.Alloy), (.046f,0,Ink.Blue));
                        Turn(axle, side * Vector3.right, 16, (.077f,0,Ink.Rubber),
                            (.077f,.034f,Ink.Rubber), (.083f,.040f,Ink.Grip), (.09f,.040f,Ink.Orange),
                            (.11f,.040f,Ink.Rubber), (.118f,.036f,Ink.Orange), (.118f,.028f,Ink.Gold),
                            (.119f,.023f,Ink.Mint), (.114f,.020f,Ink.Blue), (.114f,.011f,Ink.Alloy),
                            (.121f,.009f,Ink.Grip), (.121f,0,Ink.Silver));
                    }
                }

                // Fin brackets cradle the turbine over the tail kick.
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 a = new(side * .035f,.115f,-.435f), b = new(side * .114f,.051f,-.461f);
                    Vector3 c = new(side * .089f,.003f,-.313f), d = new(side * .035f,.085f,-.354f);
                    Quad(a,b,c,d,Ink.Orange);
                    Quad(d,c,b,a,Ink.Orange);
                    Vector3 strut = new(side * .058f,.063f,-.40f);
                    Turn(strut, Vector3.forward, 8, (-.066f,0,Ink.Blue), (-.066f,.021f,Ink.Ice),
                        (-.06f,.023f,Ink.Alloy), (-.042f,.023f,Ink.Mint), (.05f,.023f,Ink.Blue),
                        (.083f,.011f,Ink.Gold), (.087f,0,Ink.Alloy));
                    // The turbine slides along these rails as its nozzle swings down.
                    Turn(new Vector3(side * .068f, Nozzle.y, 0), Vector3.forward, 8,
                        (-.547f,0,Ink.Blue), (-.547f,.013f,Ink.Ice), (-.541f,.015f,Ink.Orange),
                        (-.532f,.015f,Ink.Mint), (-.529f,.011f,Ink.Grip), (-.448f,.011f,Ink.Silver),
                        (-.443f,.016f,Ink.Gold), (-.401f,.016f,Ink.Blue), (-.394f,0,Ink.Gold));
                }
            }

            internal void Turbine(Vector3 nozzle)
            {
                Turn(nozzle, Vector3.forward, 16, (.026f,0,Ink.Blue), (.026f,.025f,Ink.Mint),
                    (.015f,.031f,Ink.Alloy), (.007f,.048f,Ink.Rubber), (0,.051f,Ink.Ice),
                    (0,.058f,Ink.Mint), (.009f,.061f,Ink.Silver), (.034f,.051f,Ink.Blue),
                    (.065f,.049f,Ink.Alloy), (.070f,.064f,Ink.Grip), (.082f,.064f,Ink.Orange),
                    (.086f,.065f,Ink.Gold), (.10f,.065f,Ink.Mint), (.112f,.064f,Ink.Rubber),
                    (.171f,.061f,Ink.Orange), (.176f,.060f,Ink.Gold), (.183f,.059f,Ink.Grip),
                    (.206f,.047f,Ink.Alloy), (.209f,.038f,Ink.Silver), (.2f,0,Ink.Blue));
            }

            internal void Flame(Vector3 origin, float length)
            {
                Turn(origin, Vector3.back, 10, (0,0,Ink.Ice), (0,.04f,Ink.Ice),
                    (.11f * length,.051f,Ink.Ice), (.22f * length,.045f,Ink.Hot),
                    (.44f * length,.062f,Ink.Gold), (.63f * length,.031f,Ink.Orange),
                    (.74f * length,.028f,Ink.Gold), (length,0,Ink.Ember));
                for (int i = 0; i < 7; ++i)
                {
                    float a = i * (2 * Mathf.PI / 7);
                    var ray = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                    Turn(origin + ray * .032f, Vector3.back, 5, (0,0,Ink.Hot),
                        (.24f * length,.032f,Ink.Hot), (.37f * length,.037f,Ink.Orange),
                        ((.52f + .09f * (i % 4)) * length,0,Ink.Ember));
                }
            }

            internal void Charge()
            {
                foreach (int side in new[] { -1, 1 })
                    Turn(new Vector3(.118f * side,-.010f,0), Vector3.forward, 6,
                        (0,0,Ink.Mint), (0,.008f,Ink.Mint), (.46f,.008f,Ink.Mint), (.46f,0,Ink.Ice));
            }
        }
    }
}
