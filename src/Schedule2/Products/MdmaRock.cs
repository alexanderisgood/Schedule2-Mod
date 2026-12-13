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
        private const string Resource = "Schedule2.Resources.Lab." + Asset;
        private static GameObject? _prefab;

        internal static Sprite? LoadIcon() => S1API.Utils.ImageUtils.LoadImageFromResource(
            typeof(MdmaRock).Assembly, Resource + ".png", 100f, FilterMode.Bilinear);

        internal static GameObject Model()
        {
            if (_prefab != null) return _prefab;
            using var stream = typeof(MdmaRock).Assembly.GetManifestResourceStream(Resource + ".s2m")
                ?? throw new FileNotFoundException("Missing Unpressed MDMA model.");
            var art = new PaletteMesh(stream, Asset, .31f);
            var root = new GameObject(Asset);
            try
            {
                // Only the interactive product gets a collider. Display copies inside
                // the packaging, in the hand and on shelves must remain visual-only.
                root.transform.SetParent(OpioidConsumption.PrefabStorage, false);
                art.ApplyTo(root);
                return _prefab = root;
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
