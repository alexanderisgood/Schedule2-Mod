using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Entities;
using S1API.Items;
using S1API.Products;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Schedule2
{
    // S1API 3.2.5 doesn't expose a public server state or player-inventory wrapper.
    internal static class GameBridge
    {
        private static readonly ConcurrentDictionary<Type, MethodInfo> ComponentMethods = new();
        private static readonly ConcurrentDictionary<Type, MethodInfo?> InventoryMethods = new();
        private static readonly Lazy<Func<bool>?> ServerState = new Lazy<Func<bool>?>(() =>
        {
            Type? instanceFinder = GetGameType("FishNet.InstanceFinder");
            // S1API uses this static getter on both FishNet backends when spawning NPCs.
            MethodInfo? getter = instanceFinder?.GetProperty("IsServer", BindingFlags.Public | BindingFlags.Static)
                ?.GetMethod;
            return getter?.CreateDelegate(typeof(Func<bool>)) as Func<bool>;
        });
        private static readonly Lazy<Func<Action, UnityAction>> UnityListener = new Lazy<Func<Action, UnityAction>>(() =>
        {
            Type actionType = typeof(UnityAction);
            if (typeof(Delegate).IsAssignableFrom(actionType))
                return callback => (UnityAction)(object)Delegate.CreateDelegate(actionType, callback.Target, callback.Method);

            // This is the same managed Action conversion the IL2CPP S1API uses for UnityEvent.
            MethodInfo convert = actionType.GetMethod("op_Implicit", new[] { typeof(Action) })
                ?? throw new MissingMethodException(actionType.FullName, "op_Implicit(System.Action)");
            return (Func<Action, UnityAction>)convert.CreateDelegate(typeof(Func<Action, UnityAction>));
        });

        internal static bool IsHost => ServerState.Value?.Invoke() == true;

        // NPC.IsDealer declares a custom prefab role. Vanilla NPC wrappers default
        // to false even when their live entity is a recruited dealer.
        internal static IEnumerable<NPC> RecruitedDealers()
        {
            var people = NPC.All;
            if (people == null || people.Count == 0) yield break;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var npc in people)
            {
                try
                {
                    if (npc == null || npc.Dealer is not { IsDealer: true } dealer ||
                        !dealer.IsRecruited() || string.IsNullOrEmpty(npc.ID) || !seen.Add(npc.ID)) continue;
                }
                catch (Exception)
                {
                    // A character can despawn before its wrapper leaves NPC.All.
                    // Skip only that entry until the next refresh.
                    continue;
                }
                yield return npc;
            }
        }

        // Westville's trees have separate, non-trigger audio volumes. Their
        // leaf name is also used by solid scenery, so match the sound hierarchy.
        internal static Transform? MapTreeSound(Transform part)
        {
            if (part.name != "Collider") return null;
            var sound = part.parent;
            return sound?.name == "Tree rustle sound" && sound.parent?.name == "Tree rustle sounds" &&
                sound.parent.parent?.name == "Map Sounds" ? sound : null;
        }

        internal static bool TryGive(ItemDefinition definition, int count, PackagingDefinition? packaging = null)
            => IsHost && TryGiveLocal(definition, count, packaging);

        // PlayerInventory belongs to this process. Remote clinic purchases reach this
        // method only on the requesting player after the host approves the transaction.
        internal static bool TryGiveLocal(ItemDefinition definition, int count, PackagingDefinition? packaging = null)
        {
            if (Player.Local == null || count <= 0) return false;
            object? inventory = NativeSingleton("ScheduleOne.PlayerScripts.PlayerInventory");
            if (inventory == null) return false;
            ItemInstance? items = packaging == null ? definition.CreateInstance(count) :
                (definition as CustomProductDefinition)?.CreatePackagedInstance(count, packaging);
            if (items == null) return false;
            object? native = AccessTools.Field(typeof(ItemInstance), "S1ItemInstance")?.GetValue(items);
            if (native == null) return false;

            var methods = inventory.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance);
            var fits = methods.FirstOrDefault(method => (method.Name == "CanItemFitInInventory" || method.Name == "CanItemFit") &&
                method.ReturnType == typeof(bool) && AcceptsInventoryItem(method, native, typeof(int)));
            if (fits != null && fits.Invoke(inventory, Arguments(fits, native, count)) is false) return false;
            var capacity = methods.FirstOrDefault(method => method.Name == "GetCapacityForItem" &&
                method.ReturnType == typeof(int) && AcceptsInventoryItem(method, native, typeof(int)));
            if (capacity != null && capacity.Invoke(inventory, Arguments(capacity, native, count)) is int space && space < count)
                return false;
            if (fits == null && capacity == null) return false;

            var add = methods.FirstOrDefault(method => method.Name == "AddItemToInventory" &&
                AcceptsInventoryItem(method, native, typeof(bool)));
            return add != null && add.Invoke(inventory, Arguments(add, native, count)) is not false;
        }

        private static bool AcceptsInventoryItem(MethodInfo method, object item, Type supportedExtra)
        {
            ParameterInfo[] parameters = method.GetParameters();
            return parameters.Length > 0 && parameters[0].ParameterType.IsInstanceOfType(item) &&
                parameters.Skip(1).All(parameter => parameter.HasDefaultValue || parameter.ParameterType == supportedExtra);
        }

        private static object?[] Arguments(MethodInfo method, object native, int count)
        {
            object?[] values = method.GetParameters().Select(parameter =>
                parameter.ParameterType == typeof(int) ? (object)count :
                parameter.HasDefaultValue ? parameter.DefaultValue : false).ToArray();
            values[0] = native;
            return values;
        }

        internal static IEnumerable<(object Slot, string Id)> CarriedItems()
        {
            object? inventory = NativeSingleton("ScheduleOne.PlayerScripts.PlayerInventory");
            if (inventory == null) yield break;
            object? slots = InventoryMethods.GetOrAdd(inventory.GetType(),
                static type => AccessTools.Method(type, "GetAllInventorySlots", Type.EmptyTypes))
                ?.Invoke(inventory, null) ?? GetMember(inventory, "hotbarSlots");
            if (slots == null) yield break;

            foreach (var slot in Logistics.DispatchNative.Items(slots).Concat(Inventory.BackpackModule.Carried))
            {
                if (GetMember(slot, "ItemInstance") is { } item &&
                    GetMember(item, "ID") is string id)
                    yield return (slot, id);
            }
        }

        internal static bool TryTakeOne(string id)
        {
            if (!IsHost || Player.Local == null) return false;
            foreach (var (slot, carriedId) in CarriedItems())
            {
                if (string.Equals(id, carriedId, StringComparison.OrdinalIgnoreCase) && TryTakeLocal(slot, id, 1))
                    return true;
            }
            return false;
        }

        // The owner of PlayerInventory is the only peer with its slots. Guest
        // lab operations call this only after receiving a matching reservation.
        internal static bool TryTakeLocal(object slot, string id, int quantity)
        {
            if (Player.Local == null || quantity < 1 ||
                GetMember(slot, "ItemInstance") is not { } item || GetMember(item, "ID") is not string carriedId ||
                !string.Equals(id, carriedId, StringComparison.OrdinalIgnoreCase) ||
                (GetMember(slot, "Quantity") ?? GetMember(item, "Quantity")) is not int count || count < quantity) return false;

            if (count == quantity && AccessTools.Method(slot.GetType(), "ClearStoredInstance", new[] { typeof(bool) }) is { } clear)
                clear.Invoke(slot, new object[] { true });
            else
            {
                var change = slot.GetType().GetMethods().FirstOrDefault(m => m.Name == "ChangeQuantity" &&
                    m.GetParameters().Length >= 1 && m.GetParameters()[0].ParameterType == typeof(int) &&
                    m.GetParameters().Skip(1).All(p => p.HasDefaultValue));
                if (change == null) return false;
                change.Invoke(slot, new object[] { -quantity }.Concat(change.GetParameters().Skip(1)
                    .Select(p => p.DefaultValue)).ToArray());
            }
            if (GetMember(slot, "ItemInstance") is not { } remaining) return count == quantity;
            return GetMember(remaining, "ID") as string == id &&
                (GetMember(slot, "Quantity") ?? GetMember(remaining, "Quantity")) is int after && after == count - quantity;
        }

        internal static object? GetMember(object target, string name) =>
            Schedule2.Core.Performance.NativeMetadata.Read(target, name);

        internal static IEnumerable<Transform> Hierarchy(Transform root)
        {
            yield return root;
            if (root.childCount == 0) yield break;
            // Depth-first, in sibling order. One stack per walk instead of a
            // recursive iterator and nested MoveNext calls for every bone.
            var stack = new Stack<(Transform Parent, int Next)>(12);
            stack.Push((root, 0));
            while (stack.Count > 0)
            {
                var (parent, index) = stack.Pop();
                if (index >= parent.childCount) continue;
                var child = parent.GetChild(index);
                stack.Push((parent, index + 1));
                yield return child;
                if (child.childCount > 0) stack.Push((child, 0));
            }
        }

        // Unity's generated IL2CPP bindings return a different array type from the Mono API.
        // Mono uses CLR arrays, while the same Unity properties in the IL2CPP build use native arrays.
        internal static object UnityArray(Type type, Array values) =>
            type.IsArray ? values : Activator.CreateInstance(type, new object[] { values })!;

        internal static void SetUnityArray(object instance, string name, Array values)
        {
            var property = instance.GetType().GetProperty(name) ?? throw new MissingMemberException(instance.GetType().Name, name);
            property.SetValue(instance, UnityArray(property.PropertyType, values));
        }

        internal static IEnumerable<T> ComponentsInHierarchy<T>(Transform root) where T : Component
        {
            foreach (var node in Hierarchy(root))
            {
                T component = node.GetComponent<T>();
                if (component != null) yield return component;
            }
        }

        // The IL2CPP wrapper for GetComponentInParent<T>(true) can fail its
        // generic Cast constraint. Walk the hierarchy even when the UI is hidden.
        internal static T? ComponentAbove<T>(Component start) where T : Component
        {
            for (var node = start.transform; node != null; node = node.parent)
            {
                T component = node.GetComponent<T>();
                if (component != null) return component;
            }
            return null;
        }

        private static readonly MethodInfo GetComponent = typeof(GameObject).GetMethods()
            .Single(method => method.Name == nameof(GameObject.GetComponent) &&
                method.IsGenericMethodDefinition && method.GetParameters().Length == 0);

        internal static object? GetNativeComponent(GameObject target, string monoName)
        {
            var type = GetGameType(monoName);
            return type == null ? null : ComponentMethods.GetOrAdd(type,
                static t => GetComponent.MakeGenericMethod(t)).Invoke(target, null);
        }

        internal static Type? GetGameType(string monoName) => Core.Performance.NativeMetadata.GameType(monoName);

        internal static void OnButtonClick(Button button, Action callback) =>
            button.onClick.AddListener(UnityListener.Value(callback));

        internal static Action Listen(UnityEvent signal, Action callback)
        {
            var listener = UnityListener.Value(callback);
            signal.AddListener(listener);
            return () => signal.RemoveListener(listener);
        }

        internal static Component? GetConsumeAnimation(ProductDefinition definition)
        {
            object? native = NativeProduct(definition);
            return native == null ? null :
                (AccessTools.Property(native.GetType(), "ConsumeAnimation")?.GetValue(native) ??
                 AccessTools.Field(native.GetType(), "ConsumeAnimation")?.GetValue(native)) as Component;
        }

        internal static object? NativeProduct(ProductDefinition definition) =>
            AccessTools.Property(typeof(ProductDefinition), "S1ProductDefinition")?.GetValue(definition);

        internal static void ShowClinicContact(NPC contact, bool networked = true)
        {
            object native = AccessTools.Field(typeof(NPC), "S1NPC")?.GetValue(contact)
                ?? throw new MissingFieldException(typeof(NPC).FullName, "S1NPC");
            var method = AccessTools.Method(native.GetType(), "SetVisible", new[] { typeof(bool), typeof(bool) })
                ?? throw new MissingMethodException(native.GetType().FullName, "SetVisible");
            method.Invoke(native, new object[] { true, networked });
        }

        internal static bool SetClinicUI(bool open) => SetModalUI("Schedule2.Clinic", open);

        internal static bool SetModalUI(string uiId, bool open)
        {
            object? camera = NativeSingleton("ScheduleOne.PlayerScripts.PlayerCamera");
            if (camera == null) return false;
            var method = AccessTools.Method(camera.GetType(),
                open ? "AddActiveUIElement" : "RemoveActiveUIElement", new[] { typeof(string) });
            if (method == null) return false;
            method.Invoke(camera, new object[] { uiId });
            AccessTools.Method(camera.GetType(), "SetCanLook", new[] { typeof(bool) })
                ?.Invoke(camera, new object[] { !open });
            return true;
        }

        internal static object? NativeSingleton(string name) =>
            Core.Performance.NativeMetadata.Singleton(GetGameType(name));
    }
}
