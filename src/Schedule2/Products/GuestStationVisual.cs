using System;
using System.Linq;
using S1API.Items;
using Schedule2.Logistics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        // S1API composes grid furniture from grandfatherclock. FishNet can spawn
        // the original clock on observers, then initialize it with our item ID.
        // Copy only the visual child (including its fitted collision box) from
        // our local definition. The replicated object, GUID and grid stay intact.
        private static Collider? GuestVisual(GameObject target, object buildable, Station station)
        {
            const string visualName = "FurnitureVisual";
            var visual = target.transform.Find(visualName);
            if (visual == null)
            {
                if (ItemManager.GetDefinition(station.Id) is not { } definition ||
                    GameBridge.GetMember(definition, "S1BuildableItemDefinition") is not { } native ||
                    GameBridge.GetMember(native, "BuiltItem") is not Component prefab || prefab == null ||
                    prefab.transform.Find(visualName) is not { } source || source == null)
                    throw new InvalidOperationException($"Waiting for the {station.Name} placement prefab.");

                visual = Object.Instantiate(source.gameObject, target.transform, false).transform;
                visual.name = visualName;
                visual.gameObject.SetActive(true);
                if (GameBridge.GetMember(prefab, "BoundingCollider") is BoxCollider template && template != null &&
                    GameBridge.GetMember(buildable, "BoundingCollider") is BoxCollider bounds && bounds != null)
                {
                    bounds.center = template.center;
                    bounds.size = template.size;
                }
                RestoreVisualTargets(buildable, visual);
                Logger.Msg($"Restored the local {station.Name} model on a replicated station.");
            }

            // The game can enable the donor's renderers again when entering a
            // property, and bunker rooms sit below baked occlusion cells. Keep
            // our authored visual visible and the donor clock renderers hidden.
            foreach (var renderer in GameBridge.ComponentsInHierarchy<Renderer>(target.transform))
            {
                if (renderer.transform.IsChildOf(visual))
                {
                    renderer.enabled = true;
                    renderer.forceRenderingOff = false;
                    renderer.allowOcclusionWhenDynamic = false;
                }
                else
                {
                    renderer.forceRenderingOff = true;
                }
            }
            return visual.GetComponent<BoxCollider>();
        }

        private static void RestoreVisualTargets(object buildable, Transform visual)
        {
            try
            {
                if (GameBridge.GetMember(buildable, "GameObjectsToCull") is { } roots)
                    DispatchNative.SetMember(buildable, "GameObjectsToCull",
                        GameBridge.UnityArray(roots.GetType(), new[] { visual.gameObject }));
                var meshes = GameBridge.ComponentsInHierarchy<MeshRenderer>(visual).ToArray();
                ReplaceList("MeshesToCull", meshes);
                ReplaceList("OutlineRenderers", meshes.Select(mesh => mesh.gameObject).ToArray());
            }
            catch (Exception error)
            {
                Logger.Warning($"Updating station culling: {error.GetBaseException().Message}");
            }

            // List<T> is a native wrapper on IL2CPP. Never edit a prefab's list.
            void ReplaceList<T>(string member, T[] values) where T : Object
            {
                if (GameBridge.GetMember(buildable, member) is not { } current ||
                    Activator.CreateInstance(current.GetType()) is not { } list ||
                    list.GetType().GetMethod("Add", new[] { typeof(T) }) is not { } add) return;
                foreach (var value in values) add.Invoke(list, new object[] { value });
                DispatchNative.SetMember(buildable, member, list);
            }
        }
    }
}
