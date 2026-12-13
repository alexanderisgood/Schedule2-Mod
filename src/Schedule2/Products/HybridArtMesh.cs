using System;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Products
{
    internal sealed partial class HybridArt
    {
        private static Color32 Colour(int ink) =>
            new((byte)(ink >> 16 & 255), (byte)(ink >> 8 & 255), (byte)(ink & 255), 255);

        private sealed partial class Geometry
        {
            // One readable mesh for the whole silhouette, including the stamp.
            // Hard edges use duplicate corners. The palette keeps one draw call
            // per copy even when the jar shows several different orientations.
            internal void Apply(GameObject root)
            {
                int[] inks = Paint.Distinct().ToArray();
                var vertices = new Vector3[Points.Count];
                var uv = new Vector2[Points.Count];
                var indices = new int[Points.Count];
                for (int i = 0; i < Points.Count; i++)
                {
                    var p = Points[i];
                    vertices[i] = new Vector3(p.X, p.Y, p.Z);
                    indices[i] = i;
                    uv[i] = new Vector2((Array.IndexOf(inks, Paint[i / 3]) + .5f) / inks.Length, .5f);
                }
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")
                    ?? throw new InvalidOperationException("No product shader available.");
                var mesh = new Mesh { name = root.name };
                var material = new Material(shader) { name = root.name };
                Texture2D? palette = null, lights = null;
                try
                {
                    GameBridge.SetUnityArray(mesh, "vertices", vertices);
                    GameBridge.SetUnityArray(mesh, "uv", uv);
                    GameBridge.SetUnityArray(mesh, "triangles", indices);
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    Swatches(out palette, false);
                    material.SetTexture(material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex", palette);
                    material.SetFloat(material.HasProperty("_Smoothness") ? "_Smoothness" : "_Glossiness", .14f);
                    if (inks.Any(ink => (ink & Glow) != 0) && material.HasProperty("_EmissionMap") &&
                        material.HasProperty("_EmissionColor"))
                    {
                        Swatches(out lights, true);
                        material.SetTexture("_EmissionMap", lights);
                        material.SetColor("_EmissionColor", Color.white * .75f);
                        material.EnableKeyword("_EMISSION");
                    }
                    root.AddComponent<MeshFilter>().sharedMesh = mesh;
                    root.AddComponent<MeshRenderer>().sharedMaterial = material;
                }
                catch
                {
                    Object.Destroy(mesh);
                    Object.Destroy(material);
                    if (palette != null) Object.Destroy(palette);
                    if (lights != null) Object.Destroy(lights);
                    throw;
                }

                void Swatches(out Texture2D texture, bool emission)
                {
                    texture = new Texture2D(inks.Length, 1, TextureFormat.RGBA32, false)
                    {
                        name = root.name + (emission ? " gleam" : " palette"),
                        filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
                    };
                    for (int i = 0; i < inks.Length; i++)
                        texture.SetPixel(i, 0, Colour(emission && (inks[i] & Glow) == 0 ? 0 : inks[i]));
                    texture.Apply(false, true);
                }
            }
        }
    }
}
