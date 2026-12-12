using System;
using System.Linq;
using S1API.Items;
using S1API.Logging;
using StorableItemDefinition = S1API.Items.Storable.StorableItemDefinition;
using Schedule2.Assets;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Products
{
    internal static class SupplyPresentation
    {
        private static readonly Log Logger = new Log("Schedule2.Supplies");

        internal static Sprite? LoadIcon(string assetName)
        {
            try
            {
                Texture2D? texture = BundleLoader.LoadSupplyIcon(assetName);
                return texture == null ? null :
                    Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100);
            }
            catch (Exception exception)
            {
                Logger.Warning($"Could not load {assetName} icon: {exception.GetBaseException().Message}");
                return null;
            }
        }

        internal static GameObject? StoredItemTemplate()
        {
            if (ItemManager.GetDefinition("acid") is not StorableItemDefinition template ||
                GameBridge.GetMember(template, "S1StorableItemDefinition") is not { } native) return null;
            return (GameBridge.GetMember(native, "StoredItem") as Component)?.gameObject;
        }

        internal static GameObject? TryReplaceMesh(GameObject template, GameObject? model)
        {
            if (model == null) return null;
            GameObject? clone = null;
            try
            {
                clone = Object.Instantiate(template, OpioidConsumption.PrefabStorage);
                clone.name = model.name + " " + template.name;
                clone.SetActive(true);

                var stockRenderers = GameBridge.ComponentsInHierarchy<MeshRenderer>(clone.transform).ToArray();
                foreach (var stock in stockRenderers) stock.enabled = false;
                GameObject visual = Object.Instantiate(model, clone.transform);
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one;
                int layer = stockRenderers.Length != 0 ? stockRenderers[0].gameObject.layer : clone.layer;
                foreach (var part in GameBridge.Hierarchy(visual.transform)) part.gameObject.layer = layer;
                visual.SetActive(true);
                return clone;
            }
            catch (Exception exception)
            {
                if (clone != null) Object.Destroy(clone);
                Logger.Warning($"Could not attach {model.name} to {template.name}: {exception.GetBaseException().Message}");
                return null;
            }
        }
    }
}
