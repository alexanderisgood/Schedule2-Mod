using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using S1API.Logging;
using Schedule2.Core.Logistics;

namespace Schedule2.Logistics
{
    // Defense-in-depth for employee management clipboard UI on remote clients.
    // Prevents an uninitialized replicated BuildableItem (null ItemInstance) from
    // aborting config panel binding or wedging ManagementClipboard on UIScreenManager.
    internal static class ManagementUiGuards
    {
        private static readonly Log Logger = new("Schedule2.Join");
        private static readonly HashSet<string> Warned = new(StringComparer.Ordinal);
        private static bool _installed;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (_installed) return;
            _installed = true;

            try
            {
                if (GameBridge.GetGameType("ScheduleOne.UIScreen") is { } screen &&
                    AccessTools.Method(screen, "RemovePanel") is { } removePanel &&
                    removePanel.GetParameters().Length == 1)
                {
                    harmony.Patch(removePanel, prefix: new HarmonyMethod(typeof(ManagementUiGuards), nameof(BeforeRemovePanel)));
                }

                if (GameBridge.GetGameType("ScheduleOne.UI.Management.ObjectFieldUI") is { } objectField &&
                    AccessTools.Method(objectField, "Refresh") is { } refresh &&
                    refresh.GetParameters().Length == 1 &&
                    refresh.GetParameters()[0].ParameterType.IsClass)
                {
                    var prefix = typeof(ManagementUiGuards)
                        .GetMethod(nameof(SanitizeObjectFieldValue), BindingFlags.NonPublic | BindingFlags.Static)!
                        .MakeGenericMethod(refresh.GetParameters()[0].ParameterType);
                    harmony.Patch(refresh, prefix: new HarmonyMethod(prefix) { priority = Priority.First });
                }

                var finalizer = new HarmonyMethod(typeof(ManagementUiGuards), nameof(SuppressRemoteMissingReference));
                PatchFinalizer(harmony, "ScheduleOne.UI.Management.ObjectListFieldUI", "Refresh", finalizer);
                PatchFinalizer(harmony, "ScheduleOne.UI.Management.BotanistUIElement", "RefreshUI", finalizer);
                PatchFinalizer(harmony, "ScheduleOne.Management.ManagementInterface", "InitializeConfigPanel", finalizer);
                PatchFinalizer(harmony, "ScheduleOne.Management.ManagementInterface", "DestroyConfigPanel", finalizer);
                PatchFinalizer(harmony, "ScheduleOne.Management.ManagementInterface", "Close", finalizer);
            }
            catch (Exception error)
            {
                Logger.Warning($"Management UI safety guards partially unavailable: {error.GetBaseException().Message}");
            }
        }

        internal static void Clear() => Warned.Clear();

        private static void PatchFinalizer(HarmonyLib.Harmony harmony, string typeName, string methodName, HarmonyMethod finalizer)
        {
            if (GameBridge.GetGameType(typeName) is not { } type ||
                AccessTools.Method(type, methodName) is not { } method)
                return;
            try
            {
                harmony.Patch(method, finalizer: finalizer);
            }
            catch (Exception error)
            {
                Logger.Warning($"Could not guard {type.Name}.{method.Name}: {error.GetBaseException().Message}");
            }
        }

        // UIScreen.RemovePanel throws if DestroyConfigPanel passes a null panel
        // after an interrupted InitializeConfigPanel, blocking ManagementClipboard.OnClose.
        private static bool BeforeRemovePanel(object? __instance, object? __0)
        {
            if (__0 == null || __instance == null) return false;
            if (__instance is UnityEngine.Object unityScreen && unityScreen == null) return false;
            return GameBridge.GetMember(__instance, "panels") != null;
        }

        private static void SanitizeObjectFieldValue<T>(ref T? __0) where T : class
        {
            if (__0 == null || !VisibilityClient.IsRemote()) return;
            if (__0 is UnityEngine.Object unityObj && unityObj == null)
            {
                __0 = null;
                return;
            }
            if (GameBridge.GetMember(__0, "ItemInstance") == null)
            {
                WarnOnce("ObjectFieldUI.Refresh", "Skipped an uninitialized replicated item in employee clipboard UI.");
                __0 = null;
            }
        }

        private static Exception? SuppressRemoteMissingReference(MethodBase __originalMethod, Exception? __exception)
        {
            if (__exception == null || !VisibilityClient.IsRemote() ||
                !JoinStringField.IsMissingReference(__exception))
                return __exception;

            string key = $"{__originalMethod.DeclaringType?.Name}.{__originalMethod.Name}";
            WarnOnce(key, $"Isolated a guest management UI NullReferenceException in {key}.");
            return null;
        }

        private static void WarnOnce(string key, string message)
        {
            if (Warned.Add(key))
                Logger.Warning(message);
        }
    }
}
