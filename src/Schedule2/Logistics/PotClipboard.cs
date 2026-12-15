using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Input;
using S1API.Logging;
using Schedule2.Core.Logistics;
using UnityEngine;

namespace Schedule2.Logistics
{
    internal static class PotClipboard
    {
        private static readonly Log Logger = new("Schedule2.Dispatch");
        private static MethodInfo _hover = null!, _add = null!;
        private static MethodInfo _objectHover = null!, _objectValid = null!, _objectClick = null!;
        private static int _clicks;
        private static PropertyInfo _kind = null!, _selectable = null!, _busy = null!,
            _destroyed = null!, _transform = null!, _property = null!;
        private static bool _warned;

        internal static void Install(HarmonyLib.Harmony harmony, Type canvas)
        {
            try
            {
                var config = GameBridge.GetGameType("ScheduleOne.Management.IConfigurable");
                var update = AccessTools.DeclaredMethod(canvas, "UpdateSelection", Type.EmptyTypes);
                if (config == null || update == null || update.IsStatic || update.ReturnType != typeof(void)) return;
                _hover = AccessTools.DeclaredMethod(canvas, "GetHoveredConfigurable", Type.EmptyTypes);
                _add = AccessTools.DeclaredMethod(canvas, "AddToSelection", new[] { config });
                if (_hover == null || _hover.ReturnType != config || _add == null || _add.ReturnType != typeof(void))
                    return;

                // Default and explicit interface properties aren't always
                // discoverable on the concrete pot type on Mono.
                PropertyInfo Required(string name) => config.GetProperty(name) ??
                    throw new MissingMemberException(config.FullName, name);
                _kind = Required("ConfigurableType");
                _selectable = Required("CanBeSelected");
                _busy = Required("IsBeingConfiguredByOtherPlayer");
                _destroyed = Required("IsDestroyed");
                _transform = Required("Transform");
                _property = Required("ParentProperty");
                harmony.Patch(update, prefix: new HarmonyMethod(typeof(PotClipboard), nameof(BeforeSelection)),
                    postfix: new HarmonyMethod(typeof(PotClipboard), nameof(AfterSelection)));
                InstallObjectSelector(harmony);
            }
            catch (Exception error) { WarnOnce(error); }
        }

        // The Botanist's assignment list uses a separate multi-object picker.
        // Let its own click handler apply the field's filters and callbacks.
        private static void InstallObjectSelector(HarmonyLib.Harmony harmony)
        {
            var selector = GameBridge.GetGameType("ScheduleOne.UI.Management.ObjectSelector");
            var item = GameBridge.GetGameType("ScheduleOne.EntityFramework.BuildableItem");
            if (selector == null || item == null ||
                AccessTools.DeclaredMethod(selector, "Update", Type.EmptyTypes) is not { } update) return;
            _objectHover = AccessTools.DeclaredMethod(selector, "GetHoveredObject", Type.EmptyTypes);
            _objectClick = AccessTools.DeclaredMethod(selector, "ObjectClicked", new[] { item });
            _objectValid = AccessTools.DeclaredMethod(selector, "IsObjectTypeValid", new[] { item, typeof(string).MakeByRefType() });
            if (_objectHover == null || _objectClick == null || _objectValid == null) return;
            harmony.Patch(_objectClick, prefix: new HarmonyMethod(typeof(PotClipboard), nameof(RecordClick)));
            harmony.Patch(update, prefix: new HarmonyMethod(typeof(PotClipboard), nameof(BeforePicker)),
                postfix: new HarmonyMethod(typeof(PotClipboard), nameof(AfterPicker)));
        }

        private static void RecordClick() => _clicks++;

        private static (int Pot, int Property) Identity(object item)
        {
            if (DispatchNative.Cast(item, _kind.DeclaringType) is not { } configurable) return default;
            item = configurable;
            if (_destroyed.GetValue(item) is not false || _kind.GetValue(item)?.ToString() != "Pot" ||
                _selectable.GetValue(item) is not true || _busy.GetValue(item) is not false ||
                _transform.GetValue(item) is not Transform transform || !transform || !transform.gameObject.activeInHierarchy ||
                _property.GetValue(item) is not UnityEngine.Object property || !property) return default;
            return (transform.GetInstanceID(), property.GetInstanceID());
        }

        private static PotGroupSelection? Snapshot(object canvas, bool picker = false)
        {
            if (GameBridge.GetMember(canvas, "IsOpen") is not true ||
                GameBridge.GetMember(canvas, picker ? "selectedObjects" : "SelectedConfigurables") is not { } list ||
                GameBridge.GetMember(list, "Count") is not int count || count == 0) return null;
            if (picker && (GameBridge.GetMember(canvas, "maxSelectedObjects") is not int max || count >= max)) return null;
            return PotGroupSelection.Capture(count, DispatchNative.Items(list).Select(Identity));
        }

        private static bool Selecting() => DispatchModule.Ready && Controls.GetButtonDown(ButtonCode.PrimaryClick) &&
            !Controls.IsTyping && Cursor.lockState == CursorLockMode.Locked && Time.timeScale > 0f &&
            !Controls.GetButtonDown(ButtonCode.SecondaryClick) && !Controls.GetButtonDown(ButtonCode.Interact) &&
            !Controls.GetButtonDown(ButtonCode.Escape) && !Controls.GetButtonDown(ButtonCode.Back);

        private static void BeforeSelection(object __instance, out PotGroupSelection? __state)
        {
            __state = null;
            try
            {
                if (Selecting()) __state = Snapshot(__instance);
            }
            catch (Exception error) { WarnOnce(error); }
        }

        private static void BeforePicker(object __instance, out (int Clicks, PotGroupSelection? Pots) __state)
        {
            __state = default;
            try
            {
                if (Selecting()) __state = (_clicks, Snapshot(__instance, true));
            }
            catch (Exception error) { WarnOnce(error); }
        }

        private static void AfterPicker(object __instance, (int Clicks, PotGroupSelection? Pots) __state, bool __runOriginal)
        {
            // A native rejection can also leave the list unchanged. Never
            // repeat a click that reached the game's handler.
            if (!__runOriginal || __state.Pots == null || __state.Clicks != _clicks) return;
            try
            {
                if (!__state.Pots.Unchanged(Snapshot(__instance, true)) ||
                    _objectHover.Invoke(__instance, null) is not { } hovered) return;
                var target = Identity(hovered);
                if (!__state.Pots.CanAdd(target) ||
                    GameBridge.GetMember(__instance, "targetProperty") is not UnityEngine.Object site ||
                    !site || site.GetInstanceID() != target.Property ||
                    _objectValid.Invoke(__instance, new object?[] { hovered, null }) is not true) return;
                _objectClick.Invoke(__instance, new[] { hovered });
            }
            catch (Exception error) { WarnOnce(error); }
        }

        private static void AfterSelection(object __instance, PotGroupSelection? __state, bool __runOriginal)
        {
            if (!__runOriginal || __state == null) return;
            try
            {
                // The original owns first selection, toggles, clears and all
                // successful clicks. Only retry an ignored additional pot.
                if (!__state.Unchanged(Snapshot(__instance)) || _hover.Invoke(__instance, null) is not { } hovered)
                    return;
                var target = Identity(hovered);
                if (!__state.CanAdd(target) ||
                    GameBridge.GetMember(__instance, "CurrentProperty") is not UnityEngine.Object site ||
                    !site || site.GetInstanceID() != target.Property) return;
                _add.Invoke(__instance, new[] { hovered });
            }
            catch (Exception error) { WarnOnce(error); }
        }

        private static void WarnOnce(Exception error)
        {
            if (_warned) return;
            _warned = true;
            Logger.Warning($"Could not check clipboard pot selection. {error.GetBaseException().Message}");
        }
    }
}
