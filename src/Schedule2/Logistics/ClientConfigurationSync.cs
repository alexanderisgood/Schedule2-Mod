using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using S1API.Logging;
using Schedule2.Core.Logistics;
using UnityEngine;

namespace Schedule2.Logistics
{
    internal static class ClientConfigurationSync
    {
        private static readonly Log Logger = new("Schedule2.Join");
        private static MethodInfo? _apply;
        private static int? _completeFrame;
        private static List<object>? _pending;
        private static bool _retrying, _failed;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            try
            {
                var type = GameBridge.GetGameType("ScheduleOne.Management.ConfigurationReplicator");
                if (type == null) throw new TypeLoadException("ConfigurationReplicator");
                var callback = JoinStringField.Find(type, null);
                if (callback == null && type.FullName?.StartsWith("Il2Cpp", StringComparison.Ordinal) == true)
                    callback = JoinStringField.Find(type, NativeNameReader());
                if (callback == null) throw new MissingMethodException("ReceiveStringField load callback");
                harmony.Patch(callback, finalizer: new HarmonyMethod(typeof(ClientConfigurationSync), nameof(AfterField)));
                _apply = callback;
                Logger.Msg("Guest ReceiveStringField load callback guard installed.");
            }
            catch (Exception error)
            {
                Logger.Warning($"Guest string field guard unavailable. {error.GetBaseException().Message}");
            }
        }

        // Interop can rename every local function containing '|' to Method_Internal_Void_0.
        // Resolve its original metadata name instead of trusting that name or a closure number.
        private static Func<MethodInfo, string?>? NativeNameReader()
        {
            var field = GameBridge.GetGameType("Il2CppInterop.Common.Il2CppInteropUtils")?.GetMethod(
                "GetIl2CppMethodInfoPointerFieldForGeneratedMethod", new[] { typeof(MethodBase) });
            var name = GameBridge.GetGameType("Il2CppInterop.Runtime.IL2CPP")?.GetMethod(
                "il2cpp_method_get_name", new[] { typeof(IntPtr) });
            if (field == null || name?.ReturnType != typeof(IntPtr)) return null;
            return method =>
            {
                if (field.Invoke(null, new object[] { method }) is not FieldInfo metadata ||
                    metadata.GetValue(null) is not IntPtr pointer || pointer == IntPtr.Zero) return null;
                return name.Invoke(null, new object[] { pointer }) is IntPtr result && result != IntPtr.Zero
                    ? Marshal.PtrToStringAnsi(result) : null;
            };
        }

        // S1API's load-complete listener runs before the queued configuration
        // listeners. The vehicle loading flag has already cleared by this point.
        internal static void Completing()
        {
            Clear();
            if (_apply != null && VisibilityClient.IsRemote()) _completeFrame = Time.frameCount;
        }

        internal static void Clear()
        {
            _completeFrame = null;
            _pending = null;
        }

        private static Exception? AfterField(object __instance, Exception? __exception)
        {
            if (__exception == null || !JoinStringField.IsMissingReference(__exception)) return __exception;
            if (_retrying)
            {
                _failed = true;
                return null;
            }
            if (_completeFrame != Time.frameCount || !VisibilityClient.IsRemote()) return __exception;
            // Returning from this listener lets Unity run the rest of onLoadComplete,
            // including normal input, camera and loading-screen teardown.
            (_pending ??= new List<object>()).Add(__instance);
            return null;
        }

        internal static void LateUpdate()
        {
            if (!_completeFrame.HasValue) return;
            var pending = _pending;
            Clear();
            if (pending == null || !VisibilityClient.IsRemote()) return;
            int missing = 0;
            // Give the remaining listeners a chance to initialise the target. Retry
            // only the failed closures once, before another frame of network edits.
            foreach (var target in pending)
            {
                _retrying = true;
                _failed = false;
                try { _apply!.Invoke(target, null); }
                catch (Exception error)
                {
                    _failed = true;
                    if (!JoinStringField.IsMissingReference(error.GetBaseException()))
                        Logger.Warning($"String field retry failed ({error.GetBaseException().GetType().Name}).");
                }
                finally { _retrying = false; }
                if (_failed) missing++;
            }
            Logger.Warning($"Guest load retried {pending.Count} deferred string field(s), {missing} still unavailable.");
        }
    }
}
