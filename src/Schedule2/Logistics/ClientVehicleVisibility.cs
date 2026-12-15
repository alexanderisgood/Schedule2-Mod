using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using S1API.Logging;
using UnityEngine;
using VisibilityChanges = Schedule2.Core.Logistics.JoinVehicleVisibility<UnityEngine.Component>;

namespace Schedule2
{
    // Cache the FishNet getters only. Connection state can change during a join.
    internal static class VisibilityClient
    {
        private static Func<bool>? _isServer, _isClient;

        internal static bool IsRemote()
        {
            if (_isServer == null || _isClient == null)
            {
                var finder = GameBridge.GetGameType("FishNet.InstanceFinder");
                if (finder == null) return false;
                _isServer ??= finder.GetProperty("IsServer")?.GetMethod?.CreateDelegate(typeof(Func<bool>)) as Func<bool>;
                _isClient ??= finder.GetProperty("IsClient")?.GetMethod?.CreateDelegate(typeof(Func<bool>)) as Func<bool>;
            }
            return _isServer?.Invoke() == false && _isClient?.Invoke() == true;
        }
    }
}

namespace Schedule2.Logistics
{
    // On a joining client the game can call SetVisible while the vehicle is still
    // being assembled. Keep only the latest failed visual update for each vehicle.
    internal static class ClientVehicleVisibility
    {
        private static readonly Log Logger = new("Schedule2.Join");
        private static readonly object[] Show = { true }, Hide = { false };
        private static MethodInfo? _setVisible;
        private static VisibilityChanges? _changes;
        private static VisibilityChanges.Request? _retrying;
        private static bool _failed, _processing;
        private static int _session;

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
            _changes = new VisibilityChanges(vehicle => vehicle != null);
            if (VisibilityClient.IsRemote()) MelonCoroutines.Start(ReportSlowJoin(_session));
        }

        private static IEnumerator ReportSlowJoin(int session)
        {
            int elapsed = 0;
            foreach (int delay in new[] { 15, 20, 20 })
            {
                yield return new WaitForSecondsRealtime(delay);
                elapsed += delay;
                if (_changes is not { Loading: true } || session != _session || !VisibilityClient.IsRemote()) yield break;
                try
                {
                    var manager = GameBridge.NativeSingleton("ScheduleOne.Persistence.LoadManager");
                    var status = manager == null ? null : GameBridge.GetMember(manager, "LoadStatus");
                    var queue = GameBridge.NativeSingleton("ScheduleOne.Networking.ReplicationQueue");
                    object? Field(string key) => queue == null ? null : GameBridge.GetMember(queue, key);
                    bool npc = Field("CurrentReplicationTask") is string task &&
                        task.Contains("NPC", StringComparison.OrdinalIgnoreCase);
                    Logger.Msg($"Client still loading after {elapsed}s. Phase={status ?? "unknown"}, " +
                        $"NPC task={npc}, done={Field("ReplicationDoneForLocalPlayer") ?? "unknown"}, " +
                        $"timeout={Field("LocalPlayerReplicationTimedOut") ?? "unknown"}, pending vehicle updates={_changes.Count}.");
                }
                catch (Exception error) { Logger.Warning($"Could not read client load phase: {error.GetBaseException().Message}"); }
            }
        }

        internal static void FinishLoad()
        {
            if (!VisibilityClient.IsRemote()) { Clear(); return; }
            _changes?.FinishLoad(Time.frameCount);
            StartRetries();
            Logger.Msg("Client load complete.");
        }

        internal static void Clear()
        {
            _session++;
            _changes = null;
            _retrying = null;
            _processing = false;
        }

        private static Exception? AfterVisibility(Component __instance, bool __0, Exception? __exception)
        {
            if (_changes is not { } changes) return __exception;
            if (__exception == null)
            {
                // A later native call supersedes a queued request, even if it reversed visibility.
                if (changes.Count != 0 && __instance != null) changes.Cancel(__instance.GetInstanceID());
                return null;
            }
            if (!VisibilityChanges.MissingReference(__exception) || __instance == null || !VisibilityClient.IsRemote())
                return __exception;
            int id = __instance.GetInstanceID();
            if (_retrying?.Id == id && changes.IsPending(_retrying))
            {
                _failed = true;
                return null;
            }
            if (!changes.Defer(id, __instance, __0, Time.realtimeSinceStartup, Time.frameCount)) return __exception;
            if (!_processing && changes.HasWork) Logger.Warning("Deferring a vehicle visibility change during client sync.");
            StartRetries();
            return null;
        }

        private static void StartRetries()
        {
            if (_processing || _changes is not { HasWork: true } changes) return;
            _processing = true;
            MelonCoroutines.Start(Retry(changes));
        }

        // Several vehicles can finish syncing in one frame. Honor the per-vehicle
        // backoff while allowing only one native retry per frame, including after load.
        private static IEnumerator Retry(VisibilityChanges changes)
        {
            while (changes == _changes && changes.HasWork)
            {
                yield return null;
                if (changes != _changes) yield break;
                if (changes.TakeDue(Time.realtimeSinceStartup) is not { } request) continue;
                bool retry = ApplyAndCheckForRetry(request);
                if (changes != _changes) yield break;
                if (!changes.IsPending(request)) continue;
                if (!retry) changes.Cancel(request.Id);
                else if (!changes.Reschedule(request, Time.realtimeSinceStartup))
                    Logger.Warning("Vehicle visibility is still unavailable after client sync.");
            }
            if (changes == _changes) _processing = false;
        }

        // Only the known transient SetVisible failure warrants another attempt.
        private static bool ApplyAndCheckForRetry(VisibilityChanges.Request request)
        {
            try
            {
                if (!VisibilityClient.IsRemote()) { Clear(); return false; }
                var target = DispatchNative.Cast(request.Vehicle, _setVisible!.DeclaringType!);
                if (target == null) return false;
                _retrying = request;
                _failed = false;
                _setVisible.Invoke(target, request.Visible ? Show : Hide);
                if (!_failed) Logger.Msg("Applied the deferred vehicle visibility change.");
                return _failed;
            }
            catch (TargetInvocationException error) when (error.InnerException != null && VisibilityChanges.MissingReference(error.InnerException))
            {
                return true;
            }
            catch (Exception error)
            {
                Logger.Warning($"Vehicle visibility retry stopped: {error.GetBaseException().Message}");
                return false;
            }
            finally { _retrying = null; }
        }
    }
}
