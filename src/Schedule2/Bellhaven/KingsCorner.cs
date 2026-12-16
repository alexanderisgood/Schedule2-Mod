using System;
using S1API.Interaction;
using Schedule2.Logistics;
using UnityEngine;
using Object = UnityEngine.Object;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    internal static class KingsCorner
    {
        internal const string ShopType = "ScheduleOne.UI.Shop.ShopInterface";
        private static Component? _shop;
        private static InteractionPrompt? _counter;

        // Run before ShopInterface.Awake generates listing rows and subscribes
        // to the save system. Copy just the shop screen, never a networked NPC
        // or delivery vehicle. Unity remaps the cart and serialized listings.
        internal static void Prepare(Component source)
        {
            if (_shop != null || source == null) return;
            GameObject? stage = null, copy = null;
            try
            {
                var donor = GameBridge.GetNativeComponent(source.gameObject, ShopType);
                if (donor == null || GameBridge.GetMember(donor,"ShopCode") as string != "gas_mart_central") return;
                stage = new GameObject("Kings Corner • setup");
                stage.SetActive(false);
                copy = Object.Instantiate(source.gameObject,stage.transform,false);
                copy.SetActive(false);
                copy.name = CornerName;
                var shop = GameBridge.GetNativeComponent(copy, ShopType) as Component
                    ?? throw new MissingComponentException(ShopType);
                void Set(string key, object? value)
                {
                    if (!DispatchNative.SetMember(shop,key,value!)) throw new MissingMemberException(key);
                }
                Set("ShopCode",CornerCode);
                Set("ShopName",CornerName);
                Set("ShopDescription","Everyday essentials on Netter’s Quay.");
                Set("DeliveryVehicle",null);
                Set("LoadingBayDetector",null);
                var bays = GameBridge.GetMember(shop,"DeliveryBays") ?? throw new MissingMemberException("DeliveryBays");
                var storage = GameBridge.GetGameType("ScheduleOne.Storage.StorageEntity")
                    ?? throw new TypeLoadException("StorageEntity");
                Set("DeliveryBays",GameBridge.UnityArray(bays.GetType(),Array.CreateInstance(storage,0)));
                Set("onOrderCompleted",new UnityEngine.Events.UnityEvent());
                // Counter service only. No duplicate Gas-Mart in Dispatch.
                foreach (var row in DispatchNative.Members(shop,"Listings"))
                    DispatchNative.SetMember(row,"CanBeDelivered",false);
                copy.transform.SetParent(source.transform.parent,false);
                _shop = shop;
                copy.SetActive(true);
            }
            catch (Exception ex)
            {
                _shop = null;
                if (copy != null) Object.Destroy(copy);
                Town.Warn("Kings Corner setup",ex);
            }
            finally { if (stage != null) Object.Destroy(stage); }
        }

        internal static void Bind(GameObject? target)
        {
            if (target == null || _counter != null) return;
            if (_shop == null)
            {
                Town.Warn(CornerName,new InvalidOperationException("Shop interface unavailable"));
                return;
            }
            try
            {
                _counter = InteractionPrompt.CreateBuilder(target).WithMessage("Shop at Kings Corner")
                    .WithoutAngleLimit().WithRange(2.7f).WithPriority(5).OnInteractionStarted(Open).Build();
            }
            catch (Exception ex) { Town.Warn("Kings Corner counter",ex); }
        }

        private static void Open()
        {
            if (_shop == null || !Town.Ready) return;
            try
            {
                if (GameBridge.GetMember(_shop,"IsOpen") is true) return;
                var open = DispatchNative.Method(_shop,"Open",0) ?? throw new MissingMethodException("ShopInterface.Open");
                open.Invoke(_shop,null);
            }
            catch (Exception ex) { Town.Warn("Kings Corner checkout",ex); }
        }

        internal static void Release()
        {
            // The shop is a scene child. Its own OnDestroy unregisters it.
            _shop = null;
            var prompt = _counter;
            _counter = null;
            prompt?.Dispose();
        }
    }
}
