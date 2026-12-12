using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MelonLoader.Utils;
using S1API.AssetBundles;
using S1API.Logging;
using Schedule2.Config;
using UnityEngine;

namespace Schedule2.Assets
{
    /// <summary>
    /// Loads prefabs from <c>UserData/Schedule2/schedule2.bundle</c> or the embedded
    /// <c>Schedule2.Resources.schedule2.bundle</c> resource, remaps shaders for runtime
    /// compatibility, and provides procedural fallbacks when authored models are unavailable.
    /// </summary>
    public static class BundleLoader
    {
        public const string EmbeddedResourceName = "Schedule2.Resources.schedule2.bundle";
        internal const string StorefrontAssetName = "clinic_storefront_shell";
        internal const string CutJarAssetName = "pharmaceutical_cut";

        public static readonly string[] ManifestAssetNames =
        {
            "opioid_codeine_bottle",
            "opioid_percs_bottle",
            "perc_pill",
            "opioid_morphine_vial",
            "syringe_prop",
            "opioid_heroin_bag",
            "heroin_brick",
            "opioid_fentanyl_vial",
            "fent_pack",
            "clinic_sign_vance",
            StorefrontAssetName,
            "clinic_exam_table",
            "clinic_med_cabinet",
            "prop_clipboard_rx",
            "prop_reflex_hammer",
            "prop_eye_chart",
            "poppy_seed",
            "poppy_earlybird_seed",
            "poppy_longbloom_seed",
            CutJarAssetName,
            "lsd_blotter",
            "two_cb",
            "ecstasy",
            "mdma",
            "pulse_base",
            "cooling_blend",
            "blotter_cartridge",
            "blotter_station",
            "pill_press",
            "bunker_headhouse",
            "bunker_interior",
            "bunker_fitout",
            "bunker_lift_car",
            "bunker_lift_gate",
            "bunker_lift_panel"
        };

        private static readonly Log Logger = new Log("Schedule2.Assets");
        private static readonly Dictionary<string, GameObject> PrefabCache = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, GameObject> FallbackCache = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);

        // The renderer exposes Material[] on Mono and Il2CppArrayBase<Material> on IL2CPP.
        private static readonly PropertyInfo? SharedMaterials = typeof(Renderer).GetProperty("sharedMaterials");

        private static WrappedAssetBundle? _loadedBundle;
        private static GameObject? _fallbackRoot;
        private static Texture2D? _fixtureEmission;
        private static bool _bundleLoadAttempted;

        public static bool IsBundleLoaded => _loadedBundle != null;

        public static void Initialize()
        {
            EnsureBundleLoaded();
        }

        public static void EnsureBundleLoaded()
        {
            if (_bundleLoadAttempted)
            {
                return;
            }

            _bundleLoadAttempted = true;

            Assembly assembly = Assembly.GetExecutingAssembly();
            bool hasEmbeddedBundle = assembly.GetManifestResourceInfo(EmbeddedResourceName) != null;
            string diskPath = GetDiskBundlePath();
            if (File.Exists(diskPath))
            {
                try
                {
                    _loadedBundle = LoadDiskBundle(diskPath);
                    if (_loadedBundle != null)
                    {
                        if (!hasEmbeddedBundle || HasCurrentAssets(_loadedBundle))
                        {
                            Logger.Msg($"Loaded AssetBundle from disk: {diskPath}");
                            return;
                        }

                        Logger.Warning("The disk AssetBundle is missing current models. Loading the embedded bundle.");
                        _loadedBundle.Unload(true);
                        _loadedBundle = null;
                    }
                    else
                    {
                        Logger.Warning($"AssetBundle.LoadFromFile returned null for '{diskPath}'. Falling back.");
                    }
                }
                catch (Exception ex)
                {
                    Logger.Warning($"Failed to load disk AssetBundle '{diskPath}': {ex.GetBaseException().Message}. Falling back.");
                }
            }

            if (hasEmbeddedBundle)
            {
                try
                {
                    _loadedBundle = AssetLoader.GetAssetBundleFromStream(EmbeddedResourceName, assembly);
                    if (_loadedBundle != null)
                    {
                        Logger.Msg($"Loaded embedded AssetBundle resource: {EmbeddedResourceName}");
                        return;
                    }

                    Logger.Warning($"Embedded AssetBundle '{EmbeddedResourceName}' returned null. Using primitive fallbacks.");
                }
                catch (Exception ex)
                {
                    Logger.Warning($"Failed to load embedded AssetBundle '{EmbeddedResourceName}': {ex.Message}. Using primitive fallbacks.");
                }
            }
            else
            {
                Logger.Msg("No schedule2.bundle found on disk or embedded; procedural primitive fallbacks enabled.");
            }
        }

        public static GameObject? LoadPrefab(string assetName) => LoadPrefab(assetName, true);

        internal static GameObject? LoadAuthoredPrefab(string assetName) => LoadPrefab(assetName, false);

        private static GameObject? LoadPrefab(string assetName, bool allowFallback)
        {
            if (string.IsNullOrWhiteSpace(assetName))
            {
                return null;
            }

            EnsureBundleLoaded();

            if (PrefabCache.TryGetValue(assetName, out GameObject? cached) && cached != null)
            {
                return cached;
            }

            if (_loadedBundle != null)
            {
                try
                {
                    GameObject? loaded = TryLoadFromBundle(_loadedBundle, assetName);
                    if (loaded != null)
                    {
                        RemapShaders(loaded);
                        PrefabCache[assetName] = loaded;
                        return loaded;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Warning($"Error loading '{assetName}' from schedule2.bundle: {ex.Message}");
                }
            }

            if (!allowFallback || !ModConfig.AllowFallbackPrimitives ||
                string.Equals(assetName, StorefrontAssetName, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (FallbackCache.TryGetValue(assetName, out GameObject? fallback) && fallback != null)
                return fallback;
            fallback = CreateFallbackPrefab(assetName);
            FallbackCache[assetName] = fallback;
            return fallback;
        }

        public static GameObject? InstantiatePrefab(string assetName, Vector3 position, Quaternion rotation, Transform? parent = null)
        {
            GameObject? prefab = LoadPrefab(assetName);
            if (prefab == null)
            {
                return null;
            }

            GameObject instance = UnityEngine.Object.Instantiate(prefab, position, rotation, parent);
            instance.name = assetName;
            instance.SetActive(true);
            return instance;
        }

        internal static Texture2D? LoadSupplyIcon(string assetName)
        {
            EnsureBundleLoaded();
            string path = $"assets/textures/icon_{assetName}.png";
            return _loadedBundle?.Contains(path) == true ? _loadedBundle.LoadAsset<Texture2D>(path) : null;
        }

        public static void RemapShaders(GameObject root)
        {
            if (root == null)
            {
                return;
            }

            Shader? targetShader = FindPreferredRuntimeShader();
            if (targetShader == null)
            {
                return;
            }

            RemapHierarchy(root.transform, targetShader);
        }

        private static void RemapHierarchy(Transform node, Shader targetShader)
        {
            var renderer = node.GetComponent<Renderer>();
            if (renderer != null && SharedMaterials?.GetValue(renderer) is IEnumerable<Material> materials)
            {
                foreach (Material material in materials)
                {
                    RemapMaterial(material, targetShader);
                    if (material != null && material.name == "Bunker fixtures")
                        LightBunkerFixtures(material);
                }
            }

            for (int i = 0; i < node.childCount; i++)
                RemapHierarchy(node.GetChild(i), targetShader);
        }

        internal static IEnumerable<Material> Materials(Renderer renderer) =>
            SharedMaterials?.GetValue(renderer) is IEnumerable<Material> materials
                ? materials : Array.Empty<Material>();

        private static void LightBunkerFixtures(Material material)
        {
            // gen_bunker.py reserves the upper-right cell of the 4x4 palette for
            // diffusers. The other cells include the walls, rails and shutter paint.
            if (!material.HasProperty("_EmissionMap") || !material.HasProperty("_EmissionColor") ||
                material.mainTexture == null || material.mainTexture.name != "schedule2_palette" ||
                material.GetTexture("_EmissionMap") != null) return;

            if (_fixtureEmission == null)
            {
                _fixtureEmission = new Texture2D(4, 4, TextureFormat.RGBA32, false)
                {
                    name = "Bunker lamp mask", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
                };
                for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                    _fixtureEmission.SetPixel(x, y, x == 3 && y == 3 ? Color.white : Color.black);
                _fixtureEmission.Apply(false, true);
            }
            material.SetTexture("_EmissionMap", _fixtureEmission);
            material.SetColor("_EmissionColor", new Color(.88f, .93f, .85f).linear * .8f);
            material.EnableKeyword("_EMISSION");
        }

        private static void RemapMaterial(Material material, Shader targetShader)
        {
            if (material == null || material.shader == targetShader && material.shader.isSupported)
                return;

            Color color = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor")
                : material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;

            Texture? texture = material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap")
                : material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;

            material.shader = targetShader;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (texture != null)
            {
                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
            }
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.08f);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.08f);
        }

        public static GameObject CreateFallbackPrefab(string assetName)
        {
            Transform parentRoot = EnsureFallbackRoot();
            GameObject root = new GameObject($"Fallback_{assetName}");
            root.transform.SetParent(parentRoot, false);

            switch (assetName.ToLowerInvariant())
            {
                case "opioid_codeine_bottle":
                    AddPrimitivePart(root, "BottleBody", PrimitiveType.Cylinder, new Vector3(0f, 0.07f, 0f), new Vector3(0.08f, 0.07f, 0.08f), new Color(0.42f, 0.16f, 0.52f));
                    AddPrimitivePart(root, "LabelBand", PrimitiveType.Cylinder, new Vector3(0f, 0.07f, 0f), new Vector3(0.082f, 0.032f, 0.082f), new Color(0.92f, 0.90f, 0.86f));
                    AddPrimitivePart(root, "BottleCap", PrimitiveType.Cylinder, new Vector3(0f, 0.155f, 0f), new Vector3(0.052f, 0.018f, 0.052f), new Color(0.94f, 0.94f, 0.94f));
                    AddPrimitivePart(root, "MeasureCup", PrimitiveType.Cylinder, new Vector3(0f, 0.18f, 0f), new Vector3(0.058f, 0.015f, 0.058f), new Color(0.84f, 0.78f, 0.92f));
                    break;

                case "opioid_percs_bottle":
                    AddPrimitivePart(root, "RxBottle", PrimitiveType.Cylinder, new Vector3(0f, 0.055f, 0f), new Vector3(0.058f, 0.055f, 0.058f), new Color(0.85f, 0.36f, 0.08f));
                    AddPrimitivePart(root, "RxLabel", PrimitiveType.Cylinder, new Vector3(0f, 0.055f, 0f), new Vector3(0.060f, 0.028f, 0.060f), new Color(0.95f, 0.94f, 0.90f));
                    AddPrimitivePart(root, "ChildProofCap", PrimitiveType.Cylinder, new Vector3(0f, 0.12f, 0f), new Vector3(0.068f, 0.016f, 0.068f), new Color(0.95f, 0.95f, 0.95f));
                    break;

                case "perc_pill":
                    AddPrimitivePart(root, "Tablet", PrimitiveType.Cylinder, new Vector3(0f, 0.005f, 0f), new Vector3(0.014f, 0.004f, 0.014f), new Color(0.45f, 0.72f, 0.92f));
                    break;

                case "opioid_morphine_vial":
                    AddPrimitivePart(root, "GlassVial", PrimitiveType.Cylinder, new Vector3(0f, 0.04f, 0f), new Vector3(0.032f, 0.04f, 0.032f), new Color(0.76f, 0.88f, 0.92f));
                    AddPrimitivePart(root, "MorphLabel", PrimitiveType.Cylinder, new Vector3(0f, 0.038f, 0f), new Vector3(0.033f, 0.018f, 0.033f), new Color(0.86f, 0.18f, 0.18f));
                    AddPrimitivePart(root, "SilverCrimp", PrimitiveType.Cylinder, new Vector3(0f, 0.086f, 0f), new Vector3(0.024f, 0.01f, 0.024f), new Color(0.75f, 0.78f, 0.80f));
                    break;

                case "syringe_prop":
                    AddPrimitivePart(root, "Barrel", PrimitiveType.Cylinder, new Vector3(0f, 0.015f, 0f), new Vector3(0.018f, 0.065f, 0.018f), new Color(0.86f, 0.90f, 0.92f), Quaternion.Euler(90f, 0f, 0f));
                    AddPrimitivePart(root, "Plunger", PrimitiveType.Cylinder, new Vector3(0f, 0.015f, -0.075f), new Vector3(0.010f, 0.03f, 0.010f), new Color(0.24f, 0.28f, 0.32f), Quaternion.Euler(90f, 0f, 0f));
                    AddPrimitivePart(root, "Needle", PrimitiveType.Cylinder, new Vector3(0f, 0.015f, 0.085f), new Vector3(0.003f, 0.03f, 0.003f), new Color(0.82f, 0.84f, 0.86f), Quaternion.Euler(90f, 0f, 0f));
                    break;

                case "opioid_heroin_bag":
                    AddPrimitivePart(root, "WaxPacket", PrimitiveType.Cube, new Vector3(0f, 0.012f, 0f), new Vector3(0.07f, 0.018f, 0.055f), new Color(0.86f, 0.82f, 0.72f));
                    AddPrimitivePart(root, "FoldCrease", PrimitiveType.Cube, new Vector3(0f, 0.022f, 0.01f), new Vector3(0.068f, 0.005f, 0.022f), new Color(0.74f, 0.68f, 0.56f));
                    break;

                case "heroin_brick":
                    AddPrimitivePart(root, "BrickBody", PrimitiveType.Cube, new Vector3(0f, 0.045f, 0f), new Vector3(0.18f, 0.085f, 0.11f), new Color(0.62f, 0.44f, 0.28f));
                    AddPrimitivePart(root, "TapeBandA", PrimitiveType.Cube, new Vector3(-0.045f, 0.045f, 0f), new Vector3(0.025f, 0.088f, 0.114f), new Color(0.88f, 0.82f, 0.66f));
                    AddPrimitivePart(root, "TapeBandB", PrimitiveType.Cube, new Vector3(0.045f, 0.045f, 0f), new Vector3(0.025f, 0.088f, 0.114f), new Color(0.88f, 0.82f, 0.66f));
                    break;

                case "opioid_fentanyl_vial":
                    AddPrimitivePart(root, "MicroVial", PrimitiveType.Cylinder, new Vector3(0f, 0.035f, 0f), new Vector3(0.026f, 0.035f, 0.026f), new Color(0.92f, 0.94f, 0.96f));
                    AddPrimitivePart(root, "HazardBand", PrimitiveType.Cylinder, new Vector3(0f, 0.035f, 0f), new Vector3(0.027f, 0.012f, 0.027f), new Color(0.95f, 0.78f, 0.12f));
                    AddPrimitivePart(root, "BlueCap", PrimitiveType.Cylinder, new Vector3(0f, 0.074f, 0f), new Vector3(0.022f, 0.008f, 0.022f), new Color(0.16f, 0.36f, 0.72f));
                    break;

                case "fent_pack":
                    AddPrimitivePart(root, "Pouch", PrimitiveType.Cube, new Vector3(0f, 0.01f, 0f), new Vector3(0.09f, 0.015f, 0.065f), new Color(0.84f, 0.88f, 0.90f));
                    AddPrimitivePart(root, "TabA", PrimitiveType.Cylinder, new Vector3(-0.018f, 0.02f, 0f), new Vector3(0.015f, 0.004f, 0.015f), new Color(0.28f, 0.56f, 0.88f));
                    AddPrimitivePart(root, "TabB", PrimitiveType.Cylinder, new Vector3(0.018f, 0.02f, 0f), new Vector3(0.015f, 0.004f, 0.015f), new Color(0.28f, 0.56f, 0.88f));
                    break;

                case "clinic_sign_vance":
                    AddPrimitivePart(root, "SignFrame", PrimitiveType.Cube, new Vector3(0f, 0.35f, 0f), new Vector3(2.6f, 0.70f, 0.16f), new Color(0.18f, 0.22f, 0.26f));
                    AddPrimitivePart(root, "SignFace", PrimitiveType.Cube, new Vector3(0f, 0.35f, 0.07f), new Vector3(2.44f, 0.56f, 0.04f), new Color(0.94f, 0.92f, 0.84f));
                    AddPrimitivePart(root, "CrossVert", PrimitiveType.Cube, new Vector3(-0.92f, 0.35f, 0.095f), new Vector3(0.12f, 0.36f, 0.03f), new Color(0.82f, 0.16f, 0.16f));
                    AddPrimitivePart(root, "CrossHoriz", PrimitiveType.Cube, new Vector3(-0.92f, 0.35f, 0.095f), new Vector3(0.36f, 0.12f, 0.03f), new Color(0.82f, 0.16f, 0.16f));
                    break;

                case "clinic_exam_table":
                    AddPrimitivePart(root, "CabinetBase", PrimitiveType.Cube, new Vector3(0f, 0.36f, 0f), new Vector3(0.72f, 0.72f, 1.55f), new Color(0.82f, 0.82f, 0.78f));
                    AddPrimitivePart(root, "VinylPad", PrimitiveType.Cube, new Vector3(0f, 0.78f, 0f), new Vector3(0.76f, 0.14f, 1.80f), new Color(0.14f, 0.44f, 0.48f));
                    AddPrimitivePart(root, "PaperRoll", PrimitiveType.Cylinder, new Vector3(0f, 0.86f, 0.82f), new Vector3(0.10f, 0.34f, 0.10f), new Color(0.95f, 0.95f, 0.95f), Quaternion.Euler(0f, 0f, 90f));
                    break;

                case "clinic_med_cabinet":
                    AddPrimitivePart(root, "SteelBody", PrimitiveType.Cube, new Vector3(0f, 0.55f, 0f), new Vector3(0.90f, 1.10f, 0.36f), new Color(0.58f, 0.62f, 0.66f));
                    AddPrimitivePart(root, "GlassPane", PrimitiveType.Cube, new Vector3(0f, 0.58f, 0.175f), new Vector3(0.76f, 0.88f, 0.02f), new Color(0.72f, 0.86f, 0.90f));
                    AddPrimitivePart(root, "PadlockHasp", PrimitiveType.Cube, new Vector3(0.32f, 0.52f, 0.195f), new Vector3(0.06f, 0.10f, 0.04f), new Color(0.86f, 0.68f, 0.18f));
                    break;

                case "prop_clipboard_rx":
                    AddPrimitivePart(root, "Board", PrimitiveType.Cube, new Vector3(0f, 0.01f, 0f), new Vector3(0.24f, 0.012f, 0.33f), new Color(0.54f, 0.36f, 0.20f));
                    AddPrimitivePart(root, "Paper", PrimitiveType.Cube, new Vector3(0f, 0.018f, -0.01f), new Vector3(0.21f, 0.004f, 0.28f), new Color(0.95f, 0.94f, 0.90f));
                    AddPrimitivePart(root, "Clip", PrimitiveType.Cube, new Vector3(0f, 0.024f, 0.135f), new Vector3(0.09f, 0.015f, 0.035f), new Color(0.72f, 0.75f, 0.78f));
                    break;

                case "prop_reflex_hammer":
                    AddPrimitivePart(root, "Handle", PrimitiveType.Cylinder, new Vector3(0f, 0.01f, -0.04f), new Vector3(0.014f, 0.11f, 0.014f), new Color(0.76f, 0.78f, 0.82f), Quaternion.Euler(90f, 0f, 0f));
                    AddPrimitivePart(root, "RubberHead", PrimitiveType.Cube, new Vector3(0f, 0.01f, 0.075f), new Vector3(0.09f, 0.024f, 0.042f), new Color(0.82f, 0.20f, 0.20f));
                    break;

                case "prop_eye_chart":
                    AddPrimitivePart(root, "Poster", PrimitiveType.Cube, new Vector3(0f, 0.32f, 0f), new Vector3(0.46f, 0.64f, 0.015f), new Color(0.95f, 0.95f, 0.92f));
                    AddPrimitivePart(root, "TopHeader", PrimitiveType.Cube, new Vector3(0f, 0.56f, 0.01f), new Vector3(0.32f, 0.06f, 0.005f), new Color(0.12f, 0.14f, 0.16f));
                    AddPrimitivePart(root, "MidRow", PrimitiveType.Cube, new Vector3(0f, 0.36f, 0.01f), new Vector3(0.34f, 0.04f, 0.005f), new Color(0.18f, 0.20f, 0.22f));
                    break;

                default:
                    AddPrimitivePart(root, "GenericProp", PrimitiveType.Cube, new Vector3(0f, 0.08f, 0f), new Vector3(0.16f, 0.16f, 0.16f), new Color(0.65f, 0.65f, 0.65f));
                    break;
            }

            return root;
        }

        public static void Unload(bool unloadAllLoadedObjects = false)
        {
            PrefabCache.Clear();
            FallbackCache.Clear();
            if (_fixtureEmission != null) UnityEngine.Object.Destroy(_fixtureEmission);
            _fixtureEmission = null;

            if (_loadedBundle != null)
            {
                try
                {
                    _loadedBundle.Unload(unloadAllLoadedObjects);
                }
                catch (Exception ex)
                {
                    Logger.Warning($"Error unloading AssetBundle: {ex.Message}");
                }

                _loadedBundle = null;
            }

            _bundleLoadAttempted = false;
        }

        private static WrappedAssetBundle? LoadDiskBundle(string path)
        {
            // The embedded S1API loader handles both backends but accepts manifest resources only.
            // Resolve the disk loader from the bundle wrapper in the installed S1API assembly.
            ConstructorInfo constructor = Array.Find(typeof(WrappedAssetBundle).GetConstructors(),
                candidate => candidate.GetParameters().Length == 1)
                ?? throw new MissingMethodException(typeof(WrappedAssetBundle).FullName, ".ctor");
            Type nativeBundle = constructor.GetParameters()[0].ParameterType;
            Type loader = nativeBundle.Assembly.GetType("UnityEngine.Il2CppAssetBundleManager") ?? nativeBundle;
            MethodInfo load = loader.GetMethod("LoadFromFile", new[] { typeof(string) })
                ?? throw new MissingMethodException(loader.FullName, "LoadFromFile");
            object? bundle = load.Invoke(null, new object[] { path });
            if (bundle == null || bundle is UnityEngine.Object unityObject && unityObject == null)
                return null;

            return (WrappedAssetBundle)constructor.Invoke(new[] { bundle });
        }

        private static string GetDiskBundlePath()
        {
            string userDataDir = string.IsNullOrEmpty(MelonEnvironment.UserDataDirectory)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "UserData")
                : MelonEnvironment.UserDataDirectory;

            return Path.Combine(userDataDir, "Schedule2", "schedule2.bundle");
        }

        private static GameObject? TryLoadFromBundle(WrappedAssetBundle bundle, string assetName)
        {
            if (bundle.Contains(assetName))
            {
                return bundle.LoadAsset<GameObject>(assetName);
            }

            string[] allNames = bundle.GetAllAssetNames();
            foreach (string candidate in allNames)
            {
                string fileNoExt = Path.GetFileNameWithoutExtension(candidate);
                if (string.Equals(fileNoExt, assetName, StringComparison.OrdinalIgnoreCase))
                {
                    return bundle.LoadAsset<GameObject>(candidate);
                }
            }

            return null;
        }

        private static bool HasCurrentAssets(WrappedAssetBundle bundle)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in bundle.GetAllAssetNames())
                names.Add(Path.GetFileNameWithoutExtension(path));
            foreach (string asset in ManifestAssetNames)
                if (!names.Contains(asset)) return false;
            return names.Contains("icon_" + CutJarAssetName) && names.Contains("icon_pill_press") &&
                names.Contains("icon_lsd_blotter");
        }

        private static Transform EnsureFallbackRoot()
        {
            if (_fallbackRoot != null)
            {
                return _fallbackRoot.transform;
            }

            _fallbackRoot = new GameObject("[Schedule2_FallbackPrefabs]");
            _fallbackRoot.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_fallbackRoot);
            return _fallbackRoot.transform;
        }

        private static Shader? FindPreferredRuntimeShader()
        {
            return Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard");
        }

        private static void AddPrimitivePart(
            GameObject parent,
            string partName,
            PrimitiveType primitiveType,
            Vector3 localPosition,
            Vector3 localScale,
            Color color,
            Quaternion? localRotation = null)
        {
            GameObject part = GameObject.CreatePrimitive(primitiveType);
            part.name = partName;
            part.transform.SetParent(parent.transform, false);
            part.transform.localPosition = localPosition;
            part.transform.localRotation = localRotation ?? Quaternion.identity;
            part.transform.localScale = localScale;

            Collider? collider = part.GetComponent<Collider>();
            if (collider != null)
            {
                UnityEngine.Object.Destroy(collider);
            }

            Renderer? renderer = part.GetComponent<Renderer>();
            if (renderer != null)
            {
                Shader? shader = FindPreferredRuntimeShader();
                Material mat = shader != null ? new Material(shader) : new Material(renderer.sharedMaterial);
                if (mat.HasProperty("_BaseColor"))
                {
                    mat.SetColor("_BaseColor", color);
                }
                if (mat.HasProperty("_Color"))
                {
                    mat.SetColor("_Color", color);
                }
                if (mat.HasProperty("_Metallic"))
                {
                    mat.SetFloat("_Metallic", 0f);
                }
                if (mat.HasProperty("_Smoothness"))
                {
                    mat.SetFloat("_Smoothness", 0.08f);
                }
                if (mat.HasProperty("_Glossiness"))
                {
                    mat.SetFloat("_Glossiness", 0.08f);
                }

                renderer.sharedMaterial = mat;
            }
        }
    }
}
