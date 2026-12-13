using System;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;
using Point = System.Numerics.Vector3;

namespace Schedule2.Products
{
    internal sealed partial class HybridArt
    {
        private Sprite InventoryIcon()
        {
            if (_icon != null && _icon.texture != null) return _icon;
            const int size = 128;
            var pixels = Portrait(size);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = _name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            try
            {
                var upload = typeof(Texture2D).GetMethods().First(m => m.Name == "SetPixels32" &&
                    m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(int));
                upload.Invoke(texture, new[] { GameBridge.UnityArray(upload.GetParameters()[0].ParameterType, pixels), (object)0 });
                texture.Apply(false, true);
                _icon = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f, 0,
                    SpriteMeshType.FullRect);
                _icon.name = _name;
                return _icon;
            }
            catch
            {
                Object.Destroy(texture);
                throw;
            }
        }

        // A save or co-op restore can ask for icons before the scene camera exists.
        // Project the same facets into an orthographic, twice-resolution depth buffer.
        private Color32[] Portrait(int size)
        {
            int n = 2 * size;
            float yaw = _form == Form.Bud ? .28f : -.13f;
            float elevation = _form == Form.Tablet ? 1.02f : .32f;
            Point right = new(MathF.Cos(yaw), 0, MathF.Sin(yaw));
            Point eye = Point.Cross(Point.UnitY, right) * MathF.Cos(elevation) + Point.UnitY * MathF.Sin(elevation);
            Point up = Point.Cross(right, eye);
            Point min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
            var points = new Point[_art.Points.Count];
            for (int i = 0; i < points.Length; i++)
            {
                var p = _art.Points[i];
                points[i] = new Point(Point.Dot(p, right), Point.Dot(p, up), Point.Dot(p, eye));
                min = Point.Min(min, points[i]);
                max = Point.Max(max, points[i]);
            }
            float scale = (n - 22) / Math.Max(max.X - min.X, max.Y - min.Y);
            for (int i = 0; i < points.Length; i++)
                points[i] = (points[i] - (min + max) * .5f) * scale + new Point(size);

            var image = new Color32[n * n];
            var depths = new float[n * n];
            Array.Fill(depths, float.NegativeInfinity);
            for (int i = 0; i < points.Length; i += 3)
            {
                Point a = points[i], b = points[i + 1], c = points[i + 2];
                Point ab = b - a, ac = c - a, normal = Point.Cross(ab, ac);
                if (normal.Z >= -.001f) continue;
                Point first = Point.Min(a, Point.Min(b, c)), last = Point.Max(a, Point.Max(b, c));
                int ink = _art.Paint[i / 3];
                var colour = Colour(ink);
                float key = Point.Dot(Point.Normalize(normal), new Point(.46f, -.65f, -.60f));
                float light = (ink & Glow) != 0 ? 1 : .68f + .5f * Math.Max(key, 0);
                byte Shade(byte channel) => (byte)Math.Min(255, channel * light);
                var paint = new Color32(Shade(colour.r), Shade(colour.g), Shade(colour.b), 255);
                for (int y = (int)first.Y; y <= last.Y; y++)
                for (int x = (int)first.X; x <= last.X; x++)
                {
                    float u = ((x - a.X) * ac.Y - (y - a.Y) * ac.X) / normal.Z;
                    float v = ((y - a.Y) * ab.X - (x - a.X) * ab.Y) / normal.Z;
                    if (u < 0 || v < 0 || u + v > 1) continue;
                    int k = y * n + x;
                    float depth = a.Z + u * ab.Z + v * ac.Z;
                    if (depth <= depths[k]) continue;
                    depths[k] = depth;
                    image[k] = paint;
                }
            }

            // Give the silhouette a thin ink edge for bright inventory cells.
            // Average covered colours only so half-covered pixels stay saturated.
            var pixels = new Color32[size * size];
            for (int y = 1; y < size - 1; y++)
            for (int x = 1; x < size - 1; x++)
            {
                int r = 0, g = 0, b = 0, count = 0;
                for (int step = 0; step < 4; step++)
                {
                    int k = (2 * y + step / 2) * n + 2 * x + step % 2;
                    var sample = image[k];
                    if (sample.a == 0)
                    {
                        if (image[k - 2].a + image[k + 2].a + image[k - 2 * n].a + image[k + 2 * n].a == 0) continue;
                        sample = Colour(0x301c40);
                    }
                    r += sample.r;
                    g += sample.g;
                    b += sample.b;
                    count++;
                }
                if (count > 0) pixels[y * size + x] = new Color32((byte)(r / count), (byte)(g / count),
                    (byte)(b / count), (byte)(count * 255 / 4));
            }
            return pixels;
        }
    }
}
