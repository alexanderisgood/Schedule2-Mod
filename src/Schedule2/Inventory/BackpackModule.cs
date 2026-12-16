using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Entities;
using S1API.Input;
using S1API.Items;
using S1API.Logging;
using S1API.Shops;
using Schedule2.Core.Inventory;
using Schedule2.Logistics;
using Schedule2.Products;
using UnityEngine;
using Clothing = S1API.Items.Clothing;

namespace Schedule2.Inventory
{
    public sealed class BackpackModule : ISchedule2Module
    {
        private const string Id = CarryCapacity.BackpackId;
        private const string PlayerInventory = "ScheduleOne.PlayerScripts.PlayerInventory";
        private static readonly Log Logger = new("Schedule2.Backpack");
        private static bool _loaded, _worn, _stocked, _warned;
        private static float _next, _stockAt, _visualAt;
        private static BackpackSlots? _row;
        private static object? _locked;
        private static object? _speedStack;
        internal static IEnumerable<object> Carried => _row?.Items ?? Array.Empty<object>();

        public int Order => 15;

        public void Initialize()
        {
            var harmony = new HarmonyLib.Harmony("schedule2.inventory");
            try { DealerStorage.Install(harmony); }
            catch (Exception e) { Logger.Warning("Dealer storage could not start. " + e.GetBaseException().Message); }
            void Hook(string type, string name, string method, bool after = false)
            {
                try
                {
                    if (GameBridge.GetGameType(type) is not { } target ||
                        AccessTools.Method(target, name) is not { } original) return;
                    var hook = new HarmonyMethod(typeof(BackpackModule), method);
                    if (after) harmony.Patch(original, postfix: hook);
                    else harmony.Patch(original, prefix: hook);
                }
                catch (Exception e) { Logger.Warning($"Backpack hook {name} failed. {e.GetBaseException().Message}"); }
            }
            Hook("ScheduleOne.PlayerScripts.PlayerMovement", "get_MoveSpeedMultiplier", nameof(AdjustSpeed), true);
            Hook(PlayerInventory, "CanItemFitInInventory", nameof(CanFit), true);
            Hook(PlayerInventory, "AddItemToInventory", nameof(Add));
            Hook("ScheduleOne.PlayerScripts.Player", "GetInventoryString", nameof(Snapshot));
            try
            {
                if (GameBridge.GetGameType("ScheduleOne.UI.Items.ItemUIManager") is { } manager)
                    InstallQuickMove(harmony, manager);
            }
            catch (Exception e) { Logger.Warning("Quick move hooks unavailable. " + e.GetBaseException().Message); }
        }

        private static void InstallQuickMove(HarmonyLib.Harmony harmony, Type manager)
        {
            // The live UI has several EnableQuickMove overloads. Each sets up the
            // manager's lists, and the postfix only needs the manager itself.
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var method in manager.GetMethods(flags))
            {
                if (method.IsAbstract || method.ContainsGenericParameters) continue;
                try
                {
                    if (method.Name == "EnableQuickMove" && method.ReturnType == typeof(void))
                        harmony.Patch(method, postfix: new HarmonyMethod(typeof(BackpackModule), nameof(QuickMove)));
                    else if (method.Name == "SlotClicked" && method.ReturnType == typeof(void) &&
                             method.GetParameters().FirstOrDefault()?.ParameterType.Name == "ItemSlotUI")
                        harmony.Patch(method, prefix: new HarmonyMethod(typeof(BackpackModule), nameof(StorageClick)));
                    else if (method.Name == "GetQuickMoveSlots" && method.ReturnType.IsClass &&
                             method.GetParameters().FirstOrDefault()?.ParameterType.Name == "ItemSlot")
                    {
                        // Some screens rebuild the destination list on click.
                        var patch = typeof(BackpackModule).GetMethod(nameof(QuickMoveResult),
                            BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(method.ReturnType);
                        harmony.Patch(method, postfix: new HarmonyMethod(patch));
                    }
                }
                catch (Exception e) { Logger.Warning($"Backpack hook {method.Name} failed. {e.GetBaseException().Message}"); }
            }
        }

        private static void AdjustSpeed(ref float __result)
        {
            // Fallback for game versions without the native modifier stack.
            if (_worn && _speedStack == null) __result = CarryCapacity.Movement(__result, true);
        }

        private static void UpdateSpeed(bool worn)
        {
            if (!worn && _speedStack == null) return;
            var movement = worn ? GameBridge.NativeSingleton("ScheduleOne.PlayerScripts.PlayerMovement") : null;
            var stack = movement == null ? null : GameBridge.GetMember(movement, "MoveSpeedMultiplierStack");
            if (Equals(stack, _speedStack)) return;
            if (_speedStack != null)
            {
                DispatchNative.Method(_speedStack, "Remove", 1)!.Invoke(_speedStack, new object[] { Id });
                _speedStack = null;
            }
            // Use the game's own multiplicative modifier so sprint and temporary
            // effects remain independent, even if the speed getter is inlined.
            if (stack == null || DispatchNative.Method(stack, "Remove", 1) == null ||
                DispatchNative.Method(stack, "Add", 1) is not { } add) return;
            var entry = add.GetParameters()[0].ParameterType;
            var constructor = entry.GetConstructors().FirstOrDefault(c =>
                c.GetParameters() is { Length: 4 } p && p[0].ParameterType == typeof(string) &&
                p[1].ParameterType == typeof(float) && p[2].ParameterType.IsEnum && p[3].ParameterType == typeof(int));
            if (constructor == null) return;
            var mode = Enum.Parse(constructor.GetParameters()[2].ParameterType, "Multiplicative");
            var modifier = constructor.Invoke(new object[] { Id, CarryCapacity.SpeedFactor, mode, 1000 });
            add.Invoke(stack, new[] { modifier });
            _speedStack = stack;
        }

        private static void CanFit(object __0, int __1, ref bool __result)
        {
            if (__result || !_worn || __0 == null || _row == null) return;
            try { __result = _row.Fits(__0, __1); }
            catch (Exception e) { Warn(e); }
        }

        private static bool Add(object __0)
        {
            if (!_worn || __0 == null || _row == null) return true;
            try { return !_row.Stow(__0); }
            catch (Exception e) { Warn(e); return true; }
        }

        private static void QuickMove(object __instance)
        {
            try { _row?.QuickMove(__instance); }
            catch (Exception e) { Warn(e); }
        }

        private static bool QuickMoveHeld()
        {
            if (Controls.GetButton(ButtonCode.QuickMove)) return true;
            // The storage screen can switch action maps while Shift is held.
            var keyboard = GameBridge.GetGameType("UnityEngine.InputSystem.Keyboard")?
                .GetProperty("current", System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Static)?.GetValue(null);
            if (keyboard == null) return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool Pressed(string key) => GameBridge.GetMember(keyboard, key) is { } button &&
                GameBridge.GetMember(button, "isPressed") is true;
            return Pressed("leftShiftKey") || Pressed("rightShiftKey");
        }

        private static bool StorageClick(object __instance, object __0)
        {
            bool handled = false;
            try
            {
                if (_row is { Alive: true } && QuickMoveHeld())
                    _row.StorageClick(__instance, __0, ref handled);
            }
            catch (Exception e) { Warn(e); }
            // Never replay the native click after a slot callback has mutated either side.
            return !handled;
        }

        private static void QuickMoveResult<T>(object __0, ref T __result) where T : class
        {
            if (__0 == null || __result == null || !_worn) return;
            try
            {
                if (!CarryCapacity.CanPack(GameBridge.GetMember(__0, "ItemInstance"))) return;
                if (_row?.ExpandTargets(__result) is T expanded) __result = expanded;
            }
            catch (Exception e) { Warn(e); }
        }

        internal static void Snapshot()
        {
            try { _row?.Save(); }
            catch (Exception e) { Warn(e); }
        }

        public void OnPreLoad() => Register();

        private static Clothing.ClothingItemDefinition? Register()
        {
            if (ItemManager.GetDefinition(Id) is Clothing.ClothingItemDefinition saved)
            {
                ItemManager.PreserveRuntimeItem(saved);
                return saved;
            }
            var donor = ItemManager.GetAllItemDefinitions().OfType<Clothing.ClothingItemDefinition>()
                .Where(x => x.Slot == Clothing.ClothingSlot.Outerwear && !string.IsNullOrEmpty(x.ClothingAssetPath))
                .OrderByDescending(x => x.ID.Contains("vest", StringComparison.OrdinalIgnoreCase))
                .ThenBy(x => x.ID, StringComparer.Ordinal).FirstOrDefault();
            if (donor == null || Clothing.ClothingItemCreator.CloneFrom(donor) is not { } builder) return null;
            var item = builder.WithBasicInfo(Id, "Courier Backpack",
                    "Wear as outerwear for 8 extra slots. Move 15% slower while wearing it. Empty before removing.",
                    ItemCategory.Clothing)
                .WithSlot(Clothing.ClothingSlot.Outerwear).WithBlockedSlots()
                .WithDefaultColor(Clothing.ClothingColor.Navy).WithColorable(false)
                .WithStackLimit(1).WithPricing(1500f, .5f).WithRequiredRank(null)
                .WithIcon(BackpackArt.Icon()).Build();
            ItemManager.PreserveRuntimeItem(item);
            return item;
        }

        private static void Stock()
        {
            if (Register() is not { } pack) return;
            var shop = ShopManager.GetAllShops()
                .Where(s => s.Name.IndexOf("hardware", StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderByDescending(s => s.Name.IndexOf("Dan", StringComparison.OrdinalIgnoreCase) >= 0)
                .FirstOrDefault() ?? OpioidRegistry.FindOscarShop();
            if (shop == null) return;
            _stocked = shop.HasItem(Id) || shop.AddItem(pack);
            if (_stocked) Logger.Msg($"Courier Backpack available at {shop.Name} for $1,500.");
        }

        public void OnLoadComplete()
        {
            _loaded = true;
            DealerStorage.Loaded();
            _next = _stockAt = _visualAt = 0f;
        }

        internal static object? Equipped(Player player)
        {
            if (GameBridge.GetMember(player, "S1Player") is not { } native ||
                GameBridge.GetMember(native, "Clothing") is not { } clothing) return null;
            foreach (var slot in DispatchNative.Members(clothing, "ItemSlots"))
                if (GameBridge.GetMember(slot, "ItemInstance") is { } item &&
                    GameBridge.GetMember(item, "ID") as string == Id) return slot;
            return null;
        }

        internal static void Tick()
        {
            if (!_loaded || Time.unscaledTime < _next || Player.Local is not { } player) return;
            float now = Time.unscaledTime;
            _next = now + .18f;
            try
            {
                if (!_stocked && now >= _stockAt)
                {
                    _stockAt = now + 5f;
                    try { Stock(); } catch (Exception e) { Warn(e); }
                }
                var worn = Equipped(player);
                _worn = worn != null;
                try { UpdateSpeed(_worn); } catch (Exception e) { Warn(e); }
                BackpackStorage.Flush();
                if (_row is { Alive: false }) { _row.Dispose(); _row = null; }
                if (_row == null)
                {
                    var data = BackpackStorage.Load();
                    if (data == null || !_worn && data.All(string.IsNullOrEmpty)) return;
                    if (GameBridge.NativeSingleton(PlayerInventory) is not Component inventory ||
                        GameBridge.NativeSingleton("ScheduleOne.UI.Items.ItemUIManager") is not { } manager ||
                        GameBridge.GetMember(manager, "ItemSlotUIPrefab") is not Component prefab) return;
                    var bar = DispatchNative.Members(inventory, "slotUIs").OfType<Component>().Take(CarryCapacity.ExtraSlots).ToArray();
                    if (bar.Length != CarryCapacity.ExtraSlots) return;
                    var slots = new BackpackSlots(inventory, prefab, bar);
                    try
                    {
                        if (!slots.Restore(data)) throw new InvalidOperationException("Waiting for a saved backpack item.");
                        _row = slots;
                    }
                    catch { slots.Dispose(); throw; }
                }
                _row.Refresh(_worn);
                // Prevent a full pack being swapped away. A forced outfit change
                // leaves a withdrawal-only row until the last item is removed.
                if (_locked != null && (!_row.HasContents || !Equals(_locked, worn))) Unlock();
                if (_row.HasContents && worn != null && _locked == null &&
                    GameBridge.GetMember(worn, "IsRemovalLocked") is false)
                {
                    DispatchNative.Method(worn, "SetIsRemovalLocked", 1)?.Invoke(worn, new object[] { true });
                    _locked = worn;
                }
            }
            catch (Exception error) { Warn(error); _next = now + 2f; }
            finally
            {
                if (now >= _visualAt)
                {
                    _visualAt = now + .75f;
                    try { BackpackArt.Refresh(); } catch (Exception e) { Warn(e); }
                }
            }
        }

        private static void Unlock()
        {
            var slot = _locked;
            _locked = null;
            if (slot != null) DispatchNative.Method(slot, "SetIsRemovalLocked", 1)?.Invoke(slot, new object[] { false });
        }

        private static void Warn(Exception error)
        {
            if (!_warned) Logger.Warning("Backpack. " + error.GetBaseException().Message);
            _warned = true;
        }

        public void OnPreSceneChange() => Stop();

        internal static void Stop()
        {
            _loaded = _stocked = _worn = _warned = false;
            try { UpdateSpeed(false); } catch (Exception error) { Warn(error); }
            _speedStack = null;
            try { Unlock(); } catch (Exception error) { Warn(error); }
            _row?.Dispose();
            _row = null;
            BackpackArt.Clear();
            BackpackStorage.Reset();
            DealerStorage.Clear();
        }
    }
}
