using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using S1API.Logging;
using Schedule2.Core.Logistics;

namespace Schedule2.Logistics
{
    // A guest can open the management clipboard before a replicated shelf
    // has its ItemInstance. Keep that temporary gap local to the display.
    internal static class ManagementUiGuards
    {
        private static readonly Log Logger = new("Schedule2.Join");
        private static readonly HashSet<string> Warned = new(StringComparer.Ordinal);
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static bool _installed, _hasPanels;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (_installed) return;
            _installed = true;

            Patch("ScheduleOne.UIScreen", "RemovePanel", removePanel =>
            {
                _hasPanels = HasMember(removePanel.DeclaringType!, "panels");
                harmony.Patch(removePanel, prefix: new HarmonyMethod(typeof(ManagementUiGuards), nameof(BeforeRemovePanel)));
            }, "ScheduleOne.UIPanel");

            Patch("ScheduleOne.UI.Management.ObjectFieldUI", "Refresh", refresh =>
            {
                var itemType = refresh.GetParameters()[0].ParameterType;
                if (!HasMember(itemType, "ItemInstance")) return;
                var prefix = typeof(ManagementUiGuards)
                    .GetMethod(nameof(SanitizeObjectFieldValue), BindingFlags.NonPublic | BindingFlags.Static)!
                    .MakeGenericMethod(itemType);
                harmony.Patch(refresh, prefix: new HarmonyMethod(prefix) { priority = Priority.First });
            }, "ScheduleOne.EntityFramework.BuildableItem");

            var finalizer = new HarmonyMethod(typeof(ManagementUiGuards), nameof(SuppressRemoteMissingReference));
            void Guard(MethodInfo method) => harmony.Patch(method, finalizer: finalizer);
            Patch("ScheduleOne.UI.Management.ObjectListFieldUI", "Refresh", Guard);
            Patch("ScheduleOne.UI.Management.BotanistUIElement", "RefreshUI", Guard);
            Patch("ScheduleOne.Management.ManagementInterface", "InitializeConfigPanel", Guard);
            Patch("ScheduleOne.Management.ManagementInterface", "DestroyConfigPanel", Guard);
            Patch("ScheduleOne.Management.ManagementInterface", "Close", Guard);
        }

        internal static void Clear() => Warned.Clear();

        private static void Patch(string typeName, string methodName, Action<MethodInfo> install, string? argument = null)
        {
            try
            {
                if (GameBridge.GetGameType(typeName) is not { } type) return;
                var expected = argument == null ? null : GameBridge.GetGameType(argument);
                // Never patch a shared base implementation or guess among overloads.
                var target = type.GetMethods(Instance | BindingFlags.DeclaredOnly).SingleOrDefault(method =>
                    method.Name == methodName && !method.IsAbstract && !method.ContainsGenericParameters &&
                    method.ReturnType == typeof(void) && (argument == null ||
                        method.GetParameters() is [{ ParameterType: var parameter }] && parameter == expected));
                if (target != null) install(target);
            }
            catch (Exception error)
            {
                Logger.Warning($"Could not guard {typeName}.{methodName}: {error.GetBaseException().Message}");
            }
        }

        private static bool HasMember(Type type, string name) =>
            type.GetField(name, Instance) != null || type.GetProperty(name, Instance)?.CanRead == true;

        private static bool IsNullMember(object target, string name)
        {
            try { return GameBridge.GetMember(target, name) == null; }
            catch (Exception error)
            {
                WarnOnce(name, $"Could not inspect {name} in the guest UI. {error.GetBaseException().Message}");
                return false;
            }
        }

        // UIScreen.RemovePanel throws if DestroyConfigPanel passes a null panel
        // after an interrupted InitializeConfigPanel, blocking ManagementClipboard.OnClose.
        private static bool BeforeRemovePanel(object? __instance, object? __0)
        {
            if (!VisibilityClient.IsRemote()) return true;
            if (__0 == null || __instance == null) return false;
            if (__0 is UnityEngine.Object unityPanel && unityPanel == null) return false;
            if (__instance is UnityEngine.Object unityScreen && unityScreen == null) return false;
            // The phone also calls this method. An unknown screen layout
            // must leave normal panel removal alone.
            return !_hasPanels || !IsNullMember(__instance, "panels");
        }

        private static void SanitizeObjectFieldValue<T>(ref T? __0) where T : class
        {
            if (__0 == null || !VisibilityClient.IsRemote()) return;
            if (__0 is UnityEngine.Object unityObj && unityObj == null)
            {
                __0 = null;
                return;
            }
            if (IsNullMember(__0, "ItemInstance"))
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

            // Lifecycle methods also run unrelated work. Only handle failures
            // from the affected UI calls when they propagate through a wrapper.
            if (__originalMethod.DeclaringType?.Name == "ManagementInterface")
            {
                string trace = __exception is NullReferenceException ? __exception.StackTrace ?? "" : __exception.Message;
                if (!trace.Contains("ScheduleOne.UIScreen.RemovePanel") &&
                    !trace.Contains("ScheduleOne.UI.Management.ObjectFieldUI.Refresh") &&
                    !trace.Contains("ScheduleOne.UI.Management.ObjectListFieldUI.Refresh") &&
                    !trace.Contains("ScheduleOne.UI.Management.BotanistUIElement.RefreshUI")) return __exception;
            }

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
