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
        private static readonly Dictionary<MethodBase, string> Installed = new();
        private static JoinConfigurationBatch? _batch;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            try
            {
                var type = GameBridge.GetGameType("ScheduleOne.Management.ConfigurationReplicator");
                if (type == null) throw new TypeLoadException("ConfigurationReplicator");
                Func<MethodInfo, string?>? reader = type.FullName?.StartsWith("Il2Cpp", StringComparison.Ordinal) == true
                    ? NativeNameReader() : null;
                var callbacks = JoinStringField.FindAll(type, reader, error =>
                    Logger.Warning($"Could not read configuration callback metadata ({error.GetBaseException().GetType().Name})."));
                if (callbacks.Count == 0) throw new MissingMethodException("ConfigurationReplicator Receive*Field load callbacks");

                var finalizer = new HarmonyMethod(typeof(ClientConfigurationSync), nameof(AfterField));
                foreach (var (receiver, callback) in callbacks)
                {
                    if (Installed.ContainsKey(callback)) continue;
                    try
                    {
                        harmony.Patch(callback, finalizer: finalizer);
                        Installed.Add(callback, receiver);
                    }
                    catch (Exception patchError)
                    {
                        Logger.Warning($"Guest {receiver} guard unavailable. {patchError.GetBaseException().Message}");
                    }
                }
                if (Installed.Count > 0)
                    Logger.Msg($"Guest configuration guards installed: {string.Join(", ", Installed.Values)}.");
                if (!Installed.ContainsValue("ReceiveNPCField") || !Installed.ContainsValue("ReceiveStringField"))
                    Logger.Warning("One or more guest NPC or text configuration guards are unavailable.");
            }
            catch (Exception error)
            {
                Logger.Warning($"Guest configuration guards unavailable. {error.GetBaseException().Message}");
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
            if (VisibilityClient.IsRemote())
            {
                Properties.BunkerProperty.TryPrepare();
                Properties.GuestPlacementSync.Flush();
            }
            _batch = Installed.Count > 0 && VisibilityClient.IsRemote()
                ? new JoinConfigurationBatch(Time.frameCount, Installed) : null;
        }

        internal static void Clear() => _batch = null;

        private static Exception? AfterField(object __instance, MethodBase __originalMethod, Exception? __exception)
        {
            if (__exception == null || _batch == null) return __exception;
            // Returning from this listener lets Unity run the rest of onLoadComplete,
            // including normal input, camera and loading-screen teardown.
            return _batch.OnFailure(__originalMethod, __instance, __exception, Time.frameCount, VisibilityClient.IsRemote());
        }

        internal static void LateUpdate()
        {
            if (_batch is not { } batch) return;
            // Give the remaining listeners a chance to initialise the target. Retry
            // only the failed closures once, before another frame of network edits.
            try
            {
                batch.Retry(() => _batch == batch && VisibilityClient.IsRemote(), message => Logger.Warning(message));
            }
            finally
            {
                if (_batch == batch) Clear();
            }
        }
    }
}
