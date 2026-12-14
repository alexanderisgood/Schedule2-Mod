using System.IO;
using Schedule2.Assets;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Products
{
    // Store the loose product separately from the old pouch (still used for press jobs).
    // Players can have a legacy external asset bundle. Both files travel in the mod DLL.
    internal static class MdmaRock
    {
        internal const string Asset = "mdma_rock";
        private static GameObject? _prefab;

        internal static Sprite? LoadIcon() => LabArt.Icon(Asset);

        internal static GameObject Model()
        {
            if (_prefab != null) return _prefab;
            return _prefab = LabArt.Model(Asset, Asset, .31f);
        }
    }

    internal static class LabArt
    {
        private const string Resource = "Schedule2.Resources.Lab.";

        internal static Sprite? Icon(string asset) => S1API.Utils.ImageUtils.LoadImageFromResource(
            typeof(LabArt).Assembly, Resource + asset + ".png", 100f, FilterMode.Bilinear);

        internal static GameObject Model(string asset, string name, float smoothness)
        {
            using var stream = typeof(LabArt).Assembly.GetManifestResourceStream(Resource + asset + ".s2m")
                ?? throw new FileNotFoundException($"Missing {asset} model.");
            var art = new PaletteMesh(stream, name, smoothness);
            var root = new GameObject(name);
            try
            {
                // Only the interactive product gets a collider. Display copies inside
                // the packaging, in the hand and on shelves must remain visual-only.
                root.transform.SetParent(OpioidConsumption.PrefabStorage, false);
                art.ApplyTo(root);
                return root;
            }
            catch
            {
                Object.Destroy(root);
                art.Dispose();
                throw;
            }
        }
    }
}
