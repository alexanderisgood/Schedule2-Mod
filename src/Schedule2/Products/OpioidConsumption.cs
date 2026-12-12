using System.Collections.Generic;
using System.Linq;
using S1API.Items;
using S1API.Products;
using Schedule2.Assets;
using Schedule2.Core.Opioids;
using Schedule2.Core.Effects;
using UnityEngine;

namespace Schedule2.Products
{
    internal static class OpioidConsumption
    {
        internal const string DrinkPropName = "Schedule2 drinking bottle";
        private static readonly Dictionary<OpioidTier, GameObject> Prefabs = new();
        private static GameObject? _prefabRoot;

        internal static Transform PrefabStorage
        {
            get
            {
                if (_prefabRoot == null)
                {
                    _prefabRoot = new GameObject("Schedule2 held and consumption prefabs");
                    _prefabRoot.SetActive(false);
                    Object.DontDestroyOnLoad(_prefabRoot);
                }
                return _prefabRoot.transform;
            }
        }

        internal static int Duration(OpioidTier tier, int cuts) =>
            ProductEffect.For(tier).Duration((float)OpioidEconomyRules.Purity(cuts));

        internal static GameObject? Prefab(OpioidTier tier)
        {
            if (Prefabs.TryGetValue(tier, out GameObject existing) && existing != null) return existing;
            // These are stock hand-to-face gestures. Replace their meshes on a private
            // copy so consuming an opioid never alters the animation for a vanilla item.
            var templates = ItemManager.GetAllItemDefinitions().OfType<ProductDefinition>();
            var alternate = templates.OfType<ShroomDefinition>().FirstOrDefault();
            var preferred = tier == OpioidTier.Heroin || tier == OpioidTier.Fentanyl
                ? templates.OfType<CocaineDefinition>().FirstOrDefault() as ProductDefinition : alternate;
            var backup = ItemManager.GetDefinition("meth") as ProductDefinition;
            var source = new[] { preferred, alternate, backup }.OfType<ProductDefinition>()
                .Select(GameBridge.GetConsumeAnimation).FirstOrDefault(animation => animation != null);
            string asset = tier switch
            {
                OpioidTier.Percs => "perc_pill",
                _ => OpioidCatalog.GetSpec(tier).VisualAssetName
            };
            GameObject? prop = BundleLoader.LoadPrefab(asset);
            if (source == null || prop == null) return null;

            GameObject clone = BuildGesture(source, prop, tier == OpioidTier.Percs ? .025f : .10f,
                drinkFromBottle: tier == OpioidTier.Codeine);
            Prefabs[tier] = clone;
            return clone;
        }

        internal static GameObject BuildGesture(Component source, GameObject prop, float width, bool drinkFromBottle = false)
        {
            GameObject clone = Object.Instantiate(source.gameObject, PrefabStorage);
            clone.name = $"Schedule 2 {prop.name} consumption";
            clone.SetActive(true);
            var nativeProps = GameBridge.ComponentsInHierarchy<MeshRenderer>(clone.transform).ToArray();
            var propAnchor = nativeProps.FirstOrDefault(mesh => mesh.enabled && mesh.GetComponent<MeshFilter>()?.sharedMesh != null);
            foreach (var mesh in nativeProps) mesh.enabled = false;
            foreach (var particles in GameBridge.ComponentsInHierarchy<ParticleSystemRenderer>(clone.transform))
                particles.enabled = false;

            GameObject visual = Object.Instantiate(prop, propAnchor != null ? propAnchor.transform : clone.transform);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = drinkFromBottle ? Quaternion.Euler(58, 0, 0) : Quaternion.identity;
            if (propAnchor != null)
            {
                foreach (var part in GameBridge.Hierarchy(visual.transform))
                    part.gameObject.layer = propAnchor.gameObject.layer;
            }
            // The game creates the drinking rig at equip time, before the gesture starts.
            if (drinkFromBottle) visual.name = DrinkPropName;
            visual.SetActive(!drinkFromBottle);
            FitProp(visual.transform, width);
            return clone;
        }

        private static void FitProp(Transform prop, float width)
        {
            // Renderer bounds can be empty while preparing the inactive prefab.
            // Build bounds from all mesh corners in the prop's world orientation.
            var bounds = new Bounds();
            bool hasBounds = false;
            foreach (var filter in GameBridge.ComponentsInHierarchy<MeshFilter>(prop))
            {
                if (filter.sharedMesh == null) continue;
                Bounds mesh = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var offset = new Vector3(
                        (corner & 1) == 0 ? mesh.extents.x : -mesh.extents.x,
                        (corner & 2) == 0 ? mesh.extents.y : -mesh.extents.y,
                        (corner & 4) == 0 ? mesh.extents.z : -mesh.extents.z);
                    Vector3 point = filter.transform.TransformPoint(mesh.center + offset);
                    if (hasBounds) bounds.Encapsulate(point);
                    else
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        hasBounds = true;
                    }
                }
            }
            Vector3 size = bounds.size;
            float extent = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            if (extent > .001f) prop.localScale *= width / extent;
        }

        internal static void Apply(string productId, OpioidTier tier, int cuts) =>
            DrugScreenEffects.Play(productId, new EffectPlan(ProductEffect.For(tier),
                (float)OpioidEconomyRules.Purity(cuts)), cuts);

        internal static void Reset() => DrugScreenEffects.Reset();
    }
}
