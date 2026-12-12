using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Schedule2.Editor
{
    /// <summary>
    /// Imports Blender FBX exports & pure-Python point-filtered PNG textures,
    /// assembles matte low-poly prefabs for Schedule 2 assets, and compiles
    /// schedule2.bundle for StandaloneWindows64 into src/Schedule2/Resources/schedule2.bundle.
    /// </summary>
    public static class BuildAssetBundles
    {
        private const string SupportedEditorVersion = "2022.3.62f2";
        private static readonly string[] SupplyIconNames =
        {
            "poppy_seed", "poppy_earlybird_seed", "poppy_longbloom_seed", "pharmaceutical_cut",
            "lsd_blotter", "two_cb", "ecstasy", "mdma", "pulse_base", "cooling_blend",
            "blotter_cartridge", "blotter_station", "pill_press"
        };

        private static readonly string[] ManifestAssets =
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
            "clinic_storefront_shell",
            "clinic_exam_table",
            "clinic_med_cabinet",
            "prop_clipboard_rx",
            "prop_reflex_hammer",
            "prop_eye_chart",
            "poppy_seed",
            "poppy_earlybird_seed",
            "poppy_longbloom_seed",
            "pharmaceutical_cut",
            "lsd_blotter",
            "two_cb",
            "ecstasy",
            "mdma",
            "pulse_base",
            "cooling_blend",
            "blotter_station",
            "pill_press",
            "bunker_headhouse",
            "bunker_interior",
            "bunker_fitout",
            "bunker_lift_car",
            "bunker_lift_gate",
            "bunker_lift_panel",
            "blotter_cartridge",
        };

        [MenuItem("Schedule2/Sync FBX & Textures")]
        public static void SyncSourceAssets()
        {
            string unityProjectRoot = Directory.GetParent(Application.dataPath)!.FullName;
            string assetsRoot = Directory.GetParent(unityProjectRoot)!.FullName;
            string sourceTextures = Path.Combine(assetsRoot, "textures");
            string sourceExports = Path.Combine(assetsRoot, "blender", "exports");

            string destTextures = Path.Combine(Application.dataPath, "Textures");
            string destModels = Path.Combine(Application.dataPath, "Models");
            Directory.CreateDirectory(destTextures);
            Directory.CreateDirectory(destModels);
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Materials"));
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Prefabs"));

            if (Directory.Exists(sourceTextures))
            {
                foreach (string png in Directory.GetFiles(sourceTextures, "*.png"))
                {
                    File.Copy(png, Path.Combine(destTextures, Path.GetFileName(png)), overwrite: true);
                }
            }

            if (Directory.Exists(sourceExports))
            {
                foreach (string fbx in Directory.GetFiles(sourceExports, "*.fbx"))
                {
                    File.Copy(fbx, Path.Combine(destModels, Path.GetFileName(fbx)), overwrite: true);
                }
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            ConfigureImporters();
        }

        private static void ConfigureImporters()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Textures" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null)
                {
                    continue;
                }

                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                string texture = Path.GetFileNameWithoutExtension(path);
                bool repeat = texture == "label_bunker_concrete" || (texture.StartsWith("label_bunker_", StringComparison.Ordinal) &&
                    texture.EndsWith("_floor", StringComparison.Ordinal));
                importer.wrapMode = repeat
                    ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }

            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Models" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null)
                {
                    continue;
                }

                importer.globalScale = 1.0f;
                importer.useFileScale = true;
                if (Path.GetFileNameWithoutExtension(path) == "bunker_interior")
                    importer.isReadable = true;
                importer.importNormals = ModelImporterNormals.Import;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.materialName = ModelImporterMaterialName.BasedOnMaterialName;
                // Keep the FBX slots as sources even when generated .mat files already exist.
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                importer.SaveAndReimport();
            }
        }

        [MenuItem("Schedule2/Build AssetBundle (Win64)")]
        public static void BuildAll()
        {
            if (Application.unityVersion != SupportedEditorVersion)
            {
                Debug.LogError($"[Schedule2] Use Unity {SupportedEditorVersion} to build assets for the game. This Editor is {Application.unityVersion}.");
                if (Application.isBatchMode) EditorApplication.Exit(5);
                return;
            }
            SyncSourceAssets();

            Shader targetShader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard");

            var textureLookup = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Textures" }))
            {
                string texPath = AssetDatabase.GUIDToAssetPath(guid);
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                if (tex != null)
                {
                    textureLookup[Path.GetFileNameWithoutExtension(texPath)] = tex;
                }
            }

            var prefabPaths = new List<string>();
            foreach (string assetName in ManifestAssets)
            {
                string fbxPath = $"Assets/Models/{assetName}.fbx";
                GameObject modelRoot = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (modelRoot == null)
                {
                    Debug.LogError($"[Schedule2] Missing imported FBX at {fbxPath}");
                    continue;
                }

                GameObject instance = PrefabUtility.InstantiatePrefab(modelRoot) as GameObject;
                if (instance == null)
                {
                    continue;
                }

                instance.name = assetName;
                foreach (Renderer r in instance.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        Material src = mats[i];
                        if (src == null)
                        {
                            continue;
                        }

                        string matAssetPath = $"Assets/Materials/{src.name}.mat";
                        Material matAsset = AssetDatabase.LoadAssetAtPath<Material>(matAssetPath);
                        if (matAsset == null)
                        {
                            matAsset = new Material(targetShader);
                            matAsset.name = src.name;
                            AssetDatabase.CreateAsset(matAsset, matAssetPath);
                        }
                        matAsset.shader = targetShader;
                        ApplySchedule2MaterialSettings(matAsset, src, textureLookup);
                        EditorUtility.SetDirty(matAsset);

                        mats[i] = matAsset;
                    }

                    r.sharedMaterials = mats;
                }

                string prefabPath = $"Assets/Prefabs/{assetName}.prefab";
                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                UnityEngine.Object.DestroyImmediate(instance);

                AssetImporter prefabImporter = AssetImporter.GetAtPath(prefabPath);
                if (prefabImporter != null)
                {
                    prefabImporter.assetBundleName = "schedule2.bundle";
                }

                prefabPaths.Add(prefabPath);
            }

            if (prefabPaths.Count != ManifestAssets.Length)
            {
                Debug.LogError($"[Schedule2] Prepared {prefabPaths.Count} of {ManifestAssets.Length} required prefabs. Check the Blender exports and Git LFS checkout.");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(4);
                }
                return;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            BuildTarget buildTarget = BuildTarget.StandaloneWindows64;
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, buildTarget))
            {
                Debug.LogError("[Schedule2] StandaloneWindows64 build target is not installed in this Unity Editor. Install Windows Build Support or run in Windows Editor.");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(2);
                }
                return;
            }

            string unityProjectRoot = Directory.GetParent(Application.dataPath)!.FullName;
            string repoRoot = Directory.GetParent(Directory.GetParent(unityProjectRoot)!.FullName)!.FullName;
            string tempOutDir = Path.Combine(unityProjectRoot, "TempBundleOut");
            Directory.CreateDirectory(tempOutDir);

            var bundleAssets = new List<string>(prefabPaths);
            foreach (string iconName in SupplyIconNames)
            {
                string iconPath = $"Assets/Textures/icon_{iconName}.png";
                if (AssetDatabase.LoadAssetAtPath<Texture2D>(iconPath) == null)
                {
                    Debug.LogError($"[Schedule2] Missing supply icon at {iconPath}.");
                    if (Application.isBatchMode) EditorApplication.Exit(6);
                    return;
                }
                bundleAssets.Add(iconPath);
            }

            var build = new AssetBundleBuild
            {
                assetBundleName = "schedule2.bundle",
                assetNames = bundleAssets.ToArray(),
            };

            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(
                tempOutDir,
                new[] { build },
                BuildAssetBundleOptions.None,
                buildTarget
            );

            if (manifest == null)
            {
                Debug.LogError("[Schedule2] BuildPipeline.BuildAssetBundles returned null.");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(3);
                }
                return;
            }

            string builtBundle = Path.Combine(tempOutDir, "schedule2.bundle");
            string resourcesDir = Path.Combine(repoRoot, "src", "Schedule2", "Resources");
            Directory.CreateDirectory(resourcesDir);
            string destBundle = Path.Combine(resourcesDir, "schedule2.bundle");
            File.Copy(builtBundle, destBundle, overwrite: true);
            Debug.Log($"[Schedule2] Built Win64 schedule2.bundle with {prefabPaths.Count} prefabs in Unity {Application.unityVersion} at {destBundle}");
        }

        private static void ApplySchedule2MaterialSettings(
            Material dst,
            Material src,
            Dictionary<string, Texture2D> textures)
        {
            // The imported FBX references the Blender source tree, outside Assets.
            // Resolve the authored labels before Unity's default material texture.
            Texture tex = ResolveTextureByName(src.name, textures);
            if (tex == null && src.HasProperty("_MainTex")) tex = src.GetTexture("_MainTex");
            if (tex == null && src.HasProperty("_BaseMap")) tex = src.GetTexture("_BaseMap");
            if (tex == null) tex = textures["schedule2_palette"];

            if (tex != null)
            {
                if (dst.HasProperty("_BaseMap"))
                {
                    dst.SetTexture("_BaseMap", tex);
                }
                if (dst.HasProperty("_MainTex"))
                {
                    dst.SetTexture("_MainTex", tex);
                }
            }

            if (dst.HasProperty("_BaseColor"))
            {
                dst.SetColor("_BaseColor", Color.white);
            }
            if (dst.HasProperty("_Color"))
            {
                dst.SetColor("_Color", Color.white);
            }
            if (dst.HasProperty("_Smoothness"))
            {
                dst.SetFloat("_Smoothness", 0.08f);
            }
            if (dst.HasProperty("_Glossiness"))
            {
                dst.SetFloat("_Glossiness", 0.08f);
            }
        }

        private static Texture2D ResolveTextureByName(string matName, Dictionary<string, Texture2D> textures)
        {
            string low = matName.ToLowerInvariant();
            if (low.StartsWith("label_", StringComparison.Ordinal)) return textures[low];
            if (low.Contains("codeinelabel") && textures.TryGetValue("label_codeine", out var cTex)) return cTex;
            if ((low.Contains("percslabel") || low.Contains("rxheader")) && textures.TryGetValue("label_percs", out var pTex)) return pTex;
            if (low.Contains("morphinelabel") && textures.TryGetValue("label_morphine", out var mTex)) return mTex;
            if ((low.Contains("fentlabel") || low.Contains("fentpackhazard")) && textures.TryGetValue("label_fentanyl", out var fTex)) return fTex;
            if (low.Contains("signface") && textures.TryGetValue("sign_vance_clinic", out var sTex)) return sTex;
            if (low.Contains("eyechartposter") && textures.TryGetValue("eye_chart_snellen", out var eTex)) return eTex;
            return null;
        }
    }
}
