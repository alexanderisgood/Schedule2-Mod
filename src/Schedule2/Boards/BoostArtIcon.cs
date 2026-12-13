using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Boards
{
    internal sealed partial class BoostArt
    {
        // Paint the shop icon from the exact triangle list, including a short jet.
        // This also works at preload, before any scene camera or lighting is available.
        internal static Sprite CreateIcon()
        {
            var model = new Model();
            model.Board();
            model.Turbine(Nozzle);
            model.Flame(Nozzle, .21f);

            const int size = 160;
            const int n = size * 2;
            var projected = new Vector3[model.Points.Count];
            float left = 1, right = -1, bottom = 1, top = -1;
            for (int i = 0; i < projected.Length; i++)
            {
                var p = model.Points[i];
                var screen = new Vector3(
                    .53f * p.x - .34f * p.y + .778f * p.z,
                    -.31f * p.x + .77f * p.y + .553f * p.z,
                    .79f * p.x + .54f * p.y - .30f * p.z);
                projected[i] = screen;
                left = Mathf.Min(left, screen.x);
                right = Mathf.Max(right, screen.x);
                top = Mathf.Max(top, screen.y);
                bottom = Mathf.Min(bottom, screen.y);
            }
            float scale = (n - 20) / Mathf.Max(right - left, top - bottom);
            for (int i = 0; i < projected.Length; i++)
            {
                projected[i].x = (projected[i].x - (left + right) * .5f) * scale + size;
                projected[i].y = (projected[i].y - (bottom + top) * .5f) * scale + size;
            }

            var depths = new float[n * n];
            var image = new Color32[n * n];
            for (int i = 0; i < projected.Length; i += 3)
            {
                var a = projected[i];
                var b = projected[i + 1];
                var c = projected[i + 2];
                var ab = b - a;
                var ac = c - a;
                float area = ab.x * ac.y - ab.y * ac.x;
                if (Mathf.Abs(area) < .001f) continue;
                var normal = Vector3.Cross(model.Points[i+1] - model.Points[i], model.Points[i+2] - model.Points[i]).normalized;
                Ink ink = model.Paint[i / 3];
                float light = (int)ink >= (int)Ink.Mint ? 1f :
                    .73f + .54f * Mathf.Max(0, .46f * normal.x + .80f * normal.y - .38f * normal.z);
                Color color = ColorOf(ink);
                Color32 paint = new Color(color.r * light, color.g * light, color.b * light, 1);
                int x0 = (int)Mathf.Min(a.x, Mathf.Min(b.x, c.x));
                int x1 = (int)Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                int y0 = (int)Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                int y1 = (int)Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float u = ((x - a.x) * ac.y - (y - a.y) * ac.x) / area;
                    float v = ((y - a.y) * ab.x - (x - a.x) * ab.y) / area;
                    if (u < 0 || v < 0 || u + v > 1) continue;
                    int k = y * n + x;
                    float depth = 1 + a.z + u * ab.z + v * ac.z;
                    if (depth <= depths[k]) continue;
                    depths[k] = depth;
                    image[k] = paint;
                }
            }

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int k = 2 * (y * n + x);
                var a = image[k];
                var b = image[k + 1];
                var c = image[k + n];
                var d = image[k + n + 1];
                int alpha = a.a + b.a + c.a + d.a;
                if (alpha == 0) continue;
                int count = alpha / 255;
                pixels[y * size + x] = new Color32((byte)((a.r + b.r + c.r + d.r) / count),
                    (byte)((a.g + b.g + c.g + d.g) / count), (byte)((a.b + b.b + c.b + d.b) / count),
                    (byte)(alpha / 4));
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Afterburner", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            try
            {
                var upload = typeof(Texture2D).GetMethods().First(method => method.Name == "SetPixels32" &&
                    method.GetParameters().Length == 2 && method.GetParameters()[1].ParameterType == typeof(int));
                upload.Invoke(texture, new[] { GameBridge.UnityArray(upload.GetParameters()[0].ParameterType, pixels), (object)0 });
                texture.Apply(false, true);
                return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100, 0,
                    SpriteMeshType.FullRect);
            }
            catch
            {
                Object.Destroy(texture);
                throw;
            }
        }
    }
}
