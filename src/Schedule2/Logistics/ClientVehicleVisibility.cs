using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using S1API.Logging;
using UnityEngine;

namespace Schedule2.Logistics
{
    // On a joining client the game can call SetVisible while the vehicle is still
    // being assembled. Keep only the latest failed visual update for each vehicle.
    internal static class ClientVehicleVisibility
    {
        private static readonly Log Logger = new("Schedule2.Join");
        private static readonly Dictionary<int, Request> Pending = new();
        private static MethodInfo? _setVisible;
        private static bool _loading;
        private static int _session;

        private sealed class Request
        {
            internal bool Visible;
            internal bool Retrying;
            internal bool Failed;
        }

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            try
            {
                var type = GameBridge.GetGameType("ScheduleOne.Vehicles.LandVehicle");
                if (type == null) return;
                _setVisible = AccessTools.Method(type, "SetVisible", new[] { typeof(bool) });
                if (_setVisible != null)
                    harmony.Patch(_setVisible, finalizer: new HarmonyMethod(typeof(ClientVehicleVisibility), nameof(AfterVisibility)));
            }
            catch (Exception error)
            {
                Logger.Warning($"Vehicle visibility recovery unavailable: {error.GetBaseException().Message}");
            }
        }

        internal static void BeginLoad()
        {
            Clear();
            _loading = true;
            if (IsRemoteClient()) MelonCoroutines.Start(ReportSlowJoin(_session));
        }

        private static IEnumerator ReportSlowJoin(int session)
        {
            // Record one checkpoint for a stalled join, even if no vehicle failed.
            yield return new WaitForSecondsRealtime(15f);
            if (!_loading || session != _session || !IsRemoteClient()) yield break;
            try
            {
                var manager = GameBridge.NativeSingleton("ScheduleOne.Persistence.LoadManager");
                var status = manager == null ? null : GameBridge.GetMember(manager, "LoadStatus");
                Logger.Msg($"Client still loading after 15s. Phase={status ?? "unknown"}, pending vehicle updates={Pending.Count}.");
            }
            catch (Exception error) { Logger.Warning($"Could not read client load phase: {error.GetBaseException().Message}"); }
        }

        internal static void FinishLoad()
        {
            _loading = false;
            if (IsRemoteClient()) Logger.Msg("Client load complete.");
        }

        internal static void Clear()
        {
            _session++;
            _loading = false;
            Pending.Clear();
        }

        private static bool IsRemoteClient() => !GameBridge.IsHost &&
            GameBridge.GetGameType("FishNet.InstanceFinder")?.GetProperty("IsClient")?.GetValue(null) is true;

        private static bool MissingVehicleReference(Exception error) =>
            error.GetType().FullName == "Il2CppInterop.Runtime.Il2CppException" &&
            error.Message.Contains("System.NullReferenceException") &&
            error.Message.Contains("LandVehicle.SetVisible");

        private static Exception? AfterVisibility(Component __instance, bool __0, Exception? __exception)
        {
            if ((Pending.Count == 0 && (!_loading || __exception == null)) || __instance == null) return __exception;
            int id = __instance.GetInstanceID();
            Pending.TryGetValue(id, out var request);
            if (__exception == null)
            {
                // A later native call supersedes a queued request, even if it reversed visibility.
                Pending.Remove(id);
                return null;
            }
            if (!MissingVehicleReference(__exception)) return __exception;
            if (request?.Retrying == true)
            {
                request.Failed = true;
                return null;
            }
            if (!_loading || !IsRemoteClient()) return __exception;
            if (request == null)
            {
                Pending[id] = request = new Request { Visible = __0 };
                Logger.Warning("Deferring a vehicle visibility change during client sync.");
                MelonCoroutines.Start(Retry(__instance, id, request));
            }
            else request.Visible = __0;
            return null;
        }

        private static IEnumerator Retry(Component vehicle, int id, Request request)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                yield return new WaitForSecondsRealtime(.35f * (1 << attempt));
                if (!Pending.TryGetValue(id, out var current) || current != request) yield break;
                if (vehicle == null || !IsRemoteClient()) break;
                request.Retrying = true;
                request.Failed = false;
                try
                {
                    var target = DispatchNative.Cast(vehicle, _setVisible!.DeclaringType!);
                    if (target == null) break;
                    _setVisible.Invoke(target, new object[] { request.Visible });
                }
                catch (TargetInvocationException error) when (error.InnerException != null && MissingVehicleReference(error.InnerException))
                {
                    request.Failed = true;
                }
                catch (Exception error)
                {
                    Logger.Warning($"Vehicle visibility retry stopped: {error.GetBaseException().Message}");
                    break;
                }
                finally { request.Retrying = false; }
                if (!request.Failed)
                {
                    Logger.Msg("Applied the deferred vehicle visibility change.");
                    break;
                }
                if (attempt == 2) Logger.Warning("Vehicle visibility is still unavailable after three retries.");
            }
            Pending.Remove(id);
        }
    }
}
