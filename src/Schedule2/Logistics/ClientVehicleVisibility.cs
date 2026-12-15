using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using S1API.Logging;
using UnityEngine;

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
        private static readonly Dictionary<int, Request> Pending = new();
        private static readonly SortedSet<Request> Waiting = new(Comparer<Request>.Create((a, b) =>
            a.Due == b.Due ? a.Id.CompareTo(b.Id) : a.Due.CompareTo(b.Due)));
        private static readonly object[] Show = { true }, Hide = { false };
        private static MethodInfo? _setVisible;
        private static bool _loading, _processing;
        private static int _session;

        private sealed class Request
        {
            internal readonly Component Vehicle;
            internal readonly int Id;
            internal float Due;
            internal int Attempts;
            internal object? Target;
            internal bool Visible;
            internal bool Retrying;
            internal bool Failed;

            internal Request(Component vehicle, int id)
            {
                Vehicle = vehicle;
                Id = id;
                Due = Time.realtimeSinceStartup + .35f;
            }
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
            if (VisibilityClient.IsRemote()) MelonCoroutines.Start(ReportSlowJoin(_session));
        }

        private static IEnumerator ReportSlowJoin(int session)
        {
            int elapsed = 0;
            foreach (int delay in new[] { 15, 20, 20 })
            {
                yield return new WaitForSecondsRealtime(delay);
                elapsed += delay;
                if (!_loading || session != _session || !VisibilityClient.IsRemote()) yield break;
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
                        $"timeout={Field("LocalPlayerReplicationTimedOut") ?? "unknown"}, pending vehicle updates={Pending.Count}.");
                }
                catch (Exception error) { Logger.Warning($"Could not read client load phase: {error.GetBaseException().Message}"); }
            }
        }

        internal static void FinishLoad()
        {
            _loading = false;
            if (VisibilityClient.IsRemote()) Logger.Msg("Client load complete.");
        }

        internal static void Clear()
        {
            _session++;
            _loading = _processing = false;
            Pending.Clear();
            Waiting.Clear();
        }

        private static bool MissingVehicleReference(Exception error) =>
            error.GetType().FullName == "Il2CppInterop.Runtime.Il2CppException" &&
            error.Message.Contains("System.NullReferenceException") &&
            error.Message.Contains("LandVehicle.SetVisible");

        private static Exception? AfterVisibility(Component __instance, bool __0, Exception? __exception)
        {
            if (__exception == null)
            {
                // A later native call supersedes a queued request, even if it reversed visibility.
                if (Pending.Count != 0 && __instance != null && Pending.Remove(__instance.GetInstanceID(), out var done))
                    Waiting.Remove(done);
                return null;
            }
            if ((!_loading && Pending.Count == 0) || !MissingVehicleReference(__exception) || __instance == null)
                return __exception;
            int id = __instance.GetInstanceID();
            Pending.TryGetValue(id, out var request);
            if (request?.Retrying == true)
            {
                request.Failed = true;
                return null;
            }
            if (request != null) request.Visible = __0;
            if (!_loading || !VisibilityClient.IsRemote()) return __exception;
            if (request == null)
            {
                Pending[id] = request = new Request(__instance, id) { Visible = __0 };
                Waiting.Add(request);
                if (!_processing)
                {
                    _processing = true;
                    Logger.Warning("Deferring a vehicle visibility change during client sync.");
                    MelonCoroutines.Start(Retry(_session));
                }
            }
            return null;
        }

        // Several vehicles can finish syncing in one frame. Honor the per-vehicle
        // backoff while allowing only one native retry per frame, including after load.
        private static IEnumerator Retry(int session)
        {
            while (session == _session && Waiting.Count != 0)
            {
                yield return null;
                if (session != _session) yield break;
                if (Waiting.Min is not { } request || Time.realtimeSinceStartup < request.Due) continue;
                Waiting.Remove(request);
                bool retry = ApplyAndCheckForRetry(request);
                // A successful native call runs the finalizer and removes its own request.
                if (session != _session || !Pending.TryGetValue(request.Id, out var current) || current != request) continue;
                if (retry && ++request.Attempts < 3)
                {
                    request.Due = Time.realtimeSinceStartup + .35f * (1 << request.Attempts);
                    Waiting.Add(request);
                    continue;
                }
                Pending.Remove(request.Id);
                if (retry) Logger.Warning("Vehicle visibility is still unavailable after three retries.");
            }
            if (session == _session) _processing = false;
        }

        // Only the known transient SetVisible failure warrants another attempt.
        private static bool ApplyAndCheckForRetry(Request request)
        {
            try
            {
                if (request.Vehicle == null || !VisibilityClient.IsRemote()) return false;
                request.Target ??= DispatchNative.Cast(request.Vehicle, _setVisible!.DeclaringType!);
                if (request.Target == null) return false;
                request.Retrying = true;
                request.Failed = false;
                _setVisible!.Invoke(request.Target, request.Visible ? Show : Hide);
                if (!request.Failed) Logger.Msg("Applied the deferred vehicle visibility change.");
                return request.Failed;
            }
            catch (TargetInvocationException error) when (error.InnerException != null && MissingVehicleReference(error.InnerException))
            {
                return true;
            }
            catch (Exception error)
            {
                Logger.Warning($"Vehicle visibility retry stopped: {error.GetBaseException().Message}");
                return false;
            }
            finally { request.Retrying = false; }
        }
    }
}
