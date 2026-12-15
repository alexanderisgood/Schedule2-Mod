using System.Linq;
using Schedule2.Assets;
using Schedule2.Core.Logistics;
using UnityEngine;
using static Schedule2.Properties.BunkerGarage;

namespace Schedule2.Properties
{
    // The old one-piece fitout also contains the oversize cupboards, hoods and lockers.
    // Recreate the useful parts in material batches so even older on-disk bundles get
    // the same clear walls. All trim is visual and has no collision or navmesh footprint.
    internal static class BunkerFitout
    {
        internal static readonly float[] HallLights = { -7.45f, -3.65f, .35f, 4.40f, 8.63f };

        // The shell spans all three floors in a single mesh. Retain some textured
        // bounce light at night even when the renderer drops distant local lights.
        // Only the underground instance gets these materials, never the shared prefab.
        internal static Material? AddSurfaceFill(GameObject shell, LandingFinishes finish)
        {
            Material? concrete = null;
            foreach (var renderer in GameBridge.ComponentsInHierarchy<MeshRenderer>(shell.transform))
            {
                var materials = BundleLoader.Materials(renderer).ToArray();
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    var source = materials[i];
                    if (source == null || !source.HasProperty("_EmissionMap") ||
                        !source.HasProperty("_EmissionColor")) continue;
                    var texture = source.mainTexture;
                    if (texture == null) continue;
                    bool wall = texture.name == "label_bunker_concrete";
                    if (!wall && texture.name is not ("label_bunker_receiving_floor" or
                        "label_bunker_lab_floor" or "label_bunker_utility_floor")) continue;

                    var surface = new Material(source) { name = source.name + " (underground)" };
                    finish.Remember(surface);
                    surface.EnableKeyword("_EMISSION");
                    surface.SetTexture("_EmissionMap", texture);
                    surface.SetColor("_EmissionColor", new Color(.37f, .38f, .39f).linear * (wall ? 1f : .6f));
                    materials[i] = surface;
                    if (wall) concrete = surface;
                    changed = true;
                }
                if (changed) GameBridge.SetUnityArray(renderer, "sharedMaterials", materials);
            }
            return concrete;
        }

        internal static void Build(BunkerSite site, Transform root, LandingFinishes finish)
        {
            var trim = new Details();
            var fittings = Child(root, "Recessed bunker fittings", site.Basement, site.Facing);
            var diffuser = new Material(finish.Lamp) { name = "Warm glass", color = new Color32(244, 250, 234, 255) };
            finish.Remember(diffuser);
            SetLampColor(diffuser, diffuser.color);
            for (int level = 0; level < 3; level++)
            {
                float deck = level * BunkerLayout.Rise;
                var band = finish.Stripe[2 - level];
                void Part(Material paint, float x, float y, float z, float w, float h, float d) =>
                    trim.Block(paint, new Vector3(x, deck + y, z), new Vector3(w, h, d));

                void Light(float x, float z, float w, float d)
                {
                    Part(finish.Dark, x, 3.80f, z, w, .13f, d);
                    Part(finish.Steel, x, 3.71f, z, w - .04f, .06f, d - .04f);
                    Part(diffuser, x, 3.66f, z, w - .12f, .05f, d - .12f);
                }

                foreach (float z in HallLights)
                    Light(0, z, .46f, level == 2 && z < -7 ? .65f : 1.66f);
                if (level > 0) Light(level == 1 ? 2.625f : -2.625f, 6.05f, 1.82f, .42f);
                foreach (var (x, z, _) in BunkerRoomLighting.Fixtures())
                    Light(x, z, 2.2f, .43f);

                foreach (int side in new[] { -1, 1 })
                {
                    // The nearest louvre is still behind the back edge of the last tile (11.25).
                    float x = side * 9.47f;
                    Part(finish.Dark, x, 3.54f, 11.334f, 2.15f, .45f, .044f);
                    for (int row = 0; row < 4; row++)
                        Part(finish.Steel, x, 3.41f + .085f * row, 11.298f, 1.95f, .04f, .048f);
                    Part(band, x, 3.32f, 11.30f, 2.15f, .045f, .045f);

                    // Keep the painted lanes, conduits and door markers from the original rooms.
                    float start = level == 2 ? -7.82f : -11.36f;
                    Part(finish.Steel, side * .60f, 3.74f, (11.36f + start) / 2, .19f, .15f, 11.36f - start);
                    foreach (float z in HallLights)
                        Part(finish.Dark, side * .60f, 3.75f, z, .24f, .22f, .093f);
                    Part(band, side * .69f, .003f, -7.63f, .076f, .005f, .34f);
                    Part(band, side * .69f, .003f, 2.85f, .076f, .005f, 15.62f);
                    void Door(float z, bool rear)
                    {
                        foreach (int end in new[] { -1, 1 })
                            Part(band, side * (rear ? 5.04f : 1.36f), .003f, z + end * 1.20f,
                                rear ? 1.72f : 1.34f, .005f, .08f);
                    }
                    Door(-6.21f, false);
                    Door(6.66f, true);
                    if (level > 0) Door(9.45f, true);

                    void Rail(float wall, float from, float to)
                    {
                        Part(finish.Steel, side * wall, .15f, (from + to) / 2, .04f, .3f, to - from);
                        Part(band, side * wall, 1.18f, (from + to) / 2, .042f, .12f, to - from);
                    }
                    Rail(1.985f, -11.34f, -7.53f);
                    Rail(1.985f, -4.89f, level == 1 ? 2.57f : -.03f);
                    Rail(5.835f, 2.83f, 5.34f);
                    Rail(5.835f, 7.98f, level == 0 ? 11.34f : 8.13f);
                    if (level > 0) Rail(5.835f, 10.77f, 11.34f);
                }

                if (level == 0) continue;
                float stair = level == 1 ? 2.625f : -2.625f;
                float landing = level == 1 ? 8.93f : 2.43f;
                Part(finish.Dark, stair, .003f, landing, 2.42f, .005f, .18f);
                for (int i = -4; i <= 4; i++)
                    trim.Block(finish.Yellow, new Vector3(stair + .27f * i, deck + .007f, landing),
                        new Vector3(.125f, .002f, .19f), Quaternion.Euler(0, 28f, 0));
            }
            trim.Install(finish.Remember, fittings, "Bunker trim");
        }
    }
}
