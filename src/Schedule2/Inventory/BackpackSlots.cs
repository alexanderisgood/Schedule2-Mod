using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using S1API.Items;
using Schedule2.Core.Inventory;
using Schedule2.Core.Logistics;
using Schedule2.Logistics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Inventory
{
    // Keep the vanilla eight hotbar indices, cash and management slots intact.
    // The second row uses ordinary game slots, drag targets and item serialization.
    internal sealed class BackpackSlots : IDisposable
    {
        private const int Size = CarryCapacity.ExtraSlots;
        private readonly object[] _slots = new object[Size];
        private readonly GameObject?[] _views = new GameObject?[Size];
        private readonly object?[] _last = new object?[Size];
        private readonly int[] _quantities = new int[Size];
        private readonly float[] _balances = new float[Size];
        private readonly object _nativeArray;
        private readonly ConstructorInfo _makeSet;
        private readonly MethodInfo _loadItem;
        private readonly Component _inventory;
        private bool _enabled, _restored, _shown, _dirty;
        internal bool HasContents { get; private set; }
        internal bool Alive => _inventory != null && _views[0] != null;
        internal IEnumerable<object> Items => _slots;

        internal BackpackSlots(Component inventory, Component prefab, Component[] hotbar)
        {
            _inventory = inventory;
            var slotType = GameBridge.GetGameType("ScheduleOne.ItemFramework.ItemSlot")!;
            // Use the native player slot's CanSlotAcceptCash=false for manual
            // drops, swaps and controller moves. These slots are never selected
            // or registered in the actual hotbar.
            var playerSlot = GameBridge.GetGameType("ScheduleOne.PlayerScripts.HotbarSlot")!;
            var itemSet = GameBridge.GetGameType("ScheduleOne.Persistence.Datas.ItemSet")!;
            _loadItem = AccessTools.Method(GameBridge.GetGameType("ScheduleOne.Persistence.ItemDeserializer"),
                "LoadItem", new[] { typeof(string) }) ?? throw new MissingMethodException("LoadItem");
            _makeSet = itemSet.GetConstructors().First(c => c.GetParameters() is { Length: 1 } p &&
                (p[0].ParameterType.GetElementType() == slotType ||
                p[0].ParameterType.Name.Contains("Array") && p[0].ParameterType.GetGenericArguments().FirstOrDefault() == slotType));
            var slots = Array.CreateInstance(slotType, Size);
            try
            {
                for (int i = 0; i < Size; i++)
                {
                    var slot = _slots[i] = Activator.CreateInstance(playerSlot)!;
                    slots.SetValue(slot, i);
                    var view = _views[i] = Object.Instantiate(prefab.gameObject, hotbar[i].transform, false);
                    view.SetActive(false);
                    view.name = "Backpack " + (i + 1);
                    var rect = view.GetComponent<RectTransform>();
                    rect.anchorMin = new Vector2(0f, 1f);
                    rect.anchorMax = new Vector2(1f, 2f);
                    rect.offsetMin = new Vector2(0f, 7f);
                    rect.offsetMax = new Vector2(0f, 7f);
                    var ui = GameBridge.GetNativeComponent(view, "ScheduleOne.UI.ItemSlotUI");
                    var assign = DispatchNative.Method(ui, "AssignSlot", 1) ?? throw new MissingMethodException("AssignSlot");
                    assign.Invoke(ui, new[] { slot });
                }
                _nativeArray = GameBridge.UnityArray(_makeSet.GetParameters()[0].ParameterType, slots);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal static bool ValidItems(string[] data)
        {
            foreach (var raw in data)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                var item = CoopLink.Read<JObject>(raw);
                if (item == null || item["ID"]?.Value<string>() is not { Length: > 0 } id ||
                    item["Quantity"]?.Value<int>() is not int count || count <= 0 ||
                    ItemManager.GetDefinition(id) is not { } definition || count > definition.StackLimit) return false;
            }
            return true;
        }

        internal bool Restore(string[] data)
        {
            if (data.Length != Size) return false;
            var items = new object?[Size];
            string[]? repaired = null;
            for (int i = 0; i < Size; i++)
            {
                if (string.IsNullOrEmpty(data[i])) continue;
                // Only a recorded zero is evidence of a ghost. A real bill
                // remains available for withdrawal, even with the pack off.
                if (IsEmptyBill(data[i]))
                {
                    (repaired ??= (string[])data.Clone())[i] = "";
                    continue;
                }
                items[i] = _loadItem.Invoke(null, new object[] { data[i] });
                // A missing definition may be a co-op product still loading. Never
                // replace the saved row with a partially decoded version.
                if (items[i] == null) return false;
            }
            for (int i = 0; i < Size; i++)
                if (items[i] != null) DispatchNative.Method(_slots[i], "SetStoredItem", 2)!
                    .Invoke(_slots[i], new object?[] { items[i], true });
            _restored = true;
            Inspect(false);
            if (repaired != null) BackpackStorage.Update(repaired);
            return true;
        }

        private static bool IsEmptyBill(string raw)
        {
            var item = CoopLink.Read<JObject>(raw);
            return item?["ID"] is { Type: JTokenType.String } id && CarryCapacity.IsCash(id.Value<string>()) &&
                item["CashBalance"] is { Type: JTokenType.Integer or JTokenType.Float } amount &&
                amount.Value<double>() == 0;
        }

        private void Inspect(bool save)
        {
            bool changed = false;
            HasContents = false;
            for (int i = 0; i < Size; i++)
            {
                var item = GameBridge.GetMember(_slots[i], "ItemInstance");
                int count = item == null ? 0 : GameBridge.GetMember(_slots[i], "Quantity") as int? ?? 0;
                if (item != null) HasContents = true;
                // A partial withdrawal changes Balance without changing Quantity.
                float balance = item != null && CarryCapacity.IsCash(GameBridge.GetMember(item, "ID") as string) &&
                    DispatchNative.Cast(item, GameBridge.GetGameType("ScheduleOne.ItemFramework.CashInstance")) is { } cash
                    ? GameBridge.GetMember(cash, "Balance") as float? ?? 0 : 0;
                if (!Equals(_last[i], item) || count != _quantities[i] || balance != _balances[i]) changed = true;
                _balances[i] = balance;
                _last[i] = item;
                _quantities[i] = count;
            }
            if (changed && save) _dirty = true;
            if (_dirty) Save();
        }

        internal void Save()
        {
            if (!_restored) return;
            var set = _makeSet.Invoke(new[] { _nativeArray });
            string raw = (string)DispatchNative.Method(set, "GetJSON", 0)!.Invoke(set, null)!;
            var data = JObject.Parse(raw)["Items"]?.ToObject<string[]>();
            if (data == null || data.Length != Size) throw new InvalidOperationException("Invalid backpack item set.");
            for (int i = 0; i < Size; i++)
            {
                if (GameBridge.GetMember(_slots[i], "ItemInstance") == null) data[i] = "";
                else if (string.IsNullOrEmpty(data[i])) throw new InvalidOperationException("Missing backpack item.");
            }
            BackpackStorage.Update(data);
            _dirty = false;
        }

        internal void Refresh(bool worn)
        {
            if (!_restored || _shown && !_enabled && !worn && !HasContents && !_dirty) return;
            Inspect(true);
            if (!_shown || _enabled != worn)
            {
                foreach (var slot in _slots)
                    DispatchNative.Method(slot, "SetIsAddLocked", 1)?.Invoke(slot, new object[] { !worn });
                _enabled = worn;
            }
            _shown = true;
            bool show = worn || HasContents;
            foreach (var view in _views)
                if (view != null && view.activeSelf != show) view.SetActive(show);
        }

        // Give the menu its own lists. Never append to the actual container,
        // number-key list or the player's native save array.
        internal void QuickMove(object manager)
        {
            if (!_enabled && !HasContents) return;
            var bar = DispatchNative.Members(_inventory, "hotbarSlots").ToArray();
            foreach (string name in new[] { "PrimarySlots", "SecondarySlots" })
            {
                if (GameBridge.GetMember(manager, name) is not { } list) continue;
                if (ExpandTargets(list, bar) is { } expanded)
                    DispatchNative.SetMember(manager, name, expanded);
            }
        }

        internal object? ExpandTargets(object list, object[]? bar = null)
        {
            if (!_enabled && !HasContents) return null;
            bar ??= DispatchNative.Members(_inventory, "hotbarSlots").ToArray();
            var values = QuickMoveTargets.Expand(DispatchNative.Items(list).ToArray(), bar, _slots);
            if (values == null) return null;
            var copy = Activator.CreateInstance(list.GetType())!;
            var add = DispatchNative.Method(copy, "Add", 1)!;
            var type = add.GetParameters()[0].ParameterType;
            foreach (var slot in values)
                add.Invoke(copy, new[] { DispatchNative.Cast(slot, type) ?? slot });
            return copy;
        }

        private static int Room(object slot, object item) =>
            GameBridge.GetMember(slot, "IsAddLocked") is true || GameBridge.GetMember(slot, "IsLocked") is true
                ? 0 : DispatchNative.Method(slot, "GetCapacityForItem", 2)?.Invoke(slot, new[] { item, (object)true }) as int? ?? 0;

        private static int Count(object slot) => GameBridge.GetMember(slot, "Quantity") as int? ?? 0;

        internal void StorageClick(object manager, object ui, ref bool handled)
        {
            if (!_restored || !_enabled && !HasContents ||
                GameBridge.GetMember(manager, "DraggingEnabled") is false ||
                GameBridge.GetMember(manager, "draggedSlot") != null ||
                GameBridge.GetMember(ui, "assignedSlot") is not { } source ||
                GameBridge.GetMember(source, "ItemInstance") is not { } item ||
                !CarryCapacity.CanPack(item) ||
                GameBridge.NativeSingleton("ScheduleOne.UI.StorageMenu") is not { } menu ||
                GameBridge.GetMember(menu, "IsOpen") is not true) return;

            // A van may use Open(IItemSlotOwner) with no OpenedStorageEntity.
            // The slot views are rebound on every open, including van -> shelf.
            var storage = DispatchNative.Members(menu, "SlotsUIs")
                .Where(view => view is not Component c || c != null && c.gameObject.activeInHierarchy)
                .Select(view => GameBridge.GetMember(view, "assignedSlot")).OfType<object>().ToArray();
            var bar = DispatchNative.Members(_inventory, "hotbarSlots").Take(Size).ToArray();
            var targets = QuickMoveTargets.StorageRoute(source, storage, bar, _slots, _enabled);
            if (targets == null ||
                DispatchNative.Method(item, "GetCopy", 1) is not { } duplicate ||
                DispatchNative.Method(source, "ChangeQuantity", 2) is not { } debit) return;

            handled = true;
            if (GameBridge.GetMember(source, "IsLocked") is true ||
                GameBridge.GetMember(source, "IsRemovalLocked") is true ||
                DispatchNative.Method(manager, "CanDragFromSlot", 1)?.Invoke(manager, new[] { ui }) is false) return;

            int before = Count(source);
            try
            {
                // Merge compatible stacks before empty slots. The stable order
                // favours the pack over the hotbar when both have free slots.
                foreach (var slot in targets.OrderBy(s => Count(s) == 0))
                {
                    if (Count(source) <= 0 || GameBridge.GetMember(source, "ItemInstance") is not { } current ||
                        !QuickMoveTargets.Same(current, item) ||
                        GameBridge.GetMember(source, "IsRemovalLocked") is true ||
                        GameBridge.GetMember(source, "IsLocked") is true) break;
                    int count = Math.Min(Count(source), Room(slot, item));
                    if (count <= 0 || DispatchNative.Method(slot, "AddItem", 2) is not { } add ||
                        DispatchNative.Method(slot, "ChangeQuantity", 2) is not { } undo ||
                        duplicate.Invoke(item, new object[] { count }) is not { } copy ||
                        QuickMoveTargets.Same(copy, item) || GameBridge.GetMember(copy, "Quantity") is not int copied ||
                        copied != count) continue;
                    // Use the public, replicated slot operations on both sides.
                    // Debit only the amount actually accepted and undo a refused debit.
                    if (CargoTransfer.Move(count, () => Count(source), () => Count(slot),
                        () => add.Invoke(slot, new[] { copy, (object)false }),
                        n => debit.Invoke(source, new object[] { -n, false }),
                        n => undo.Invoke(slot, new object[] { -n, false })) == null)
                        throw new InvalidOperationException("Backpack transfer interrupted by a slot change.");
                }
            }
            finally { Inspect(true); }
            if (Count(source) < before && GameBridge.GetMember(manager, "onItemMoved") is { } moved)
                DispatchNative.Method(moved, "Invoke", 0)?.Invoke(moved, null);
        }

        internal bool Fits(object item, int quantity)
        {
            if (!_enabled || quantity <= 0 || !CarryCapacity.CanPack(item)) return false;
            foreach (var slot in _slots)
                if (Room(slot, item) >= quantity) return true;
            return false;
        }

        internal bool Stow(object item)
        {
            if (!_enabled || !CarryCapacity.CanPack(item) ||
                GameBridge.GetMember(item, "Quantity") is not int amount || amount < 1) return false;
            // If the ordinary bar can hold this pickup, the original method and
            // its equip animation always win.
            foreach (var slot in DispatchNative.Members(_inventory, "hotbarSlots"))
                if (Room(slot, item) >= amount) return false;
            foreach (var slot in _slots.OrderBy(s => GameBridge.GetMember(s, "ItemInstance") == null))
            {
                if (Room(slot, item) < amount || DispatchNative.Method(slot, "AddItem", 2) is not { } add) continue;
                int before = (int)GameBridge.GetMember(slot, "Quantity")!;
                add.Invoke(slot, new[] { item, (object)false });
                return (int)GameBridge.GetMember(slot, "Quantity")! > before;
            }
            return false;
        }

        public void Dispose()
        {
            _enabled = false;
            foreach (var view in _views) if (view != null) Object.Destroy(view);
        }
    }
}
