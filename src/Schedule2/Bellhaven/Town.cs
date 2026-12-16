using System;
using System.Collections;
using MelonLoader;
using S1API.Entities;
using S1API.Interaction;
using S1API.Logging;
using S1API.Map;
using Schedule2.Properties;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    public sealed class Town : ISchedule2Module
    {
        private const string MainlandPin = "schedule2:bellhaven-tram";
        private const string ReturnPin = "schedule2:bellhaven-return";
        private static readonly Log Logger = new("Schedule2.Bellhaven");
        internal static readonly Vector3 MainlandFeet = new(143.8f, 4.2f, -101.4f);
        internal static readonly Vector3 IslandFeet = At((LandingX, LandingZ));
        private static GameObject? _root;
        private static StreetMesh? _streets;
        private static TownSites? _sites;
        private static TownMap? _map;
        private static InteractionPrompt? _outbound, _inbound;
        private static object? _loop;
        private static float _nextRide;
        private static bool _failed, _warned, _visiting;

        internal static void Animate()
        {
            if (_visiting && Ready) _streets?.Animate(Time.time);
        }

        public int Order => 25;
        internal static bool Ready { get; private set; }

        internal static Vector3 At((float x, float z) site) => new(X + site.x, Y + Ground(site.x, site.z), Z + site.z);
        internal static void Warn(string context, Exception ex) => Logger.Warning(context + " • " + ex.GetBaseException().Message);
        internal static void Bind(NPC npc, Resident person) => _sites?.Bind(npc, person);

        public void Initialize() => TownHooks.Install();

        public void OnPreLoad()
        {
            if (SceneManager.GetActiveScene().name == "Main") Prepare();
        }

        // SceneLoaded precedes deserialization of outstanding orders. Do not
        // rebuild these anchors in OnLoadComplete or the GUIDs would be stale.
        internal static void Prepare()
        {
            if (_failed || _root != null) return;
            try
            {
                _root = new GameObject("Schedule 2 • Bellhaven");
                _root.transform.position = At((0, 0));
                _streets = new StreetMesh(_root.transform);
                _streets.Build();
                _sites = new TownSites(_root.transform);
                _sites.Bake();
                _streets.BuildMainland();
                _sites.Create();
                Ready = true;
                Logger.Msg("Bellhaven streets, navigation and meeting points ready.");
            }
            catch (Exception ex)
            {
                _failed = true;
                Warn("Town initialization", ex);
                Release();
            }
        }

        public void OnLoadComplete()
        {
            if (SceneManager.GetActiveScene().name != "Main") return;
            Prepare();
            if (_loop == null) _loop = MelonCoroutines.Start(Refresh());
        }

        private static IEnumerator Refresh()
        {
            var delay = new WaitForSecondsRealtime(.45f);
            int tick = 0;
            bool checkSpawn = true;
            while (true)
            {
                try
                {
                    if (Player.Local is { IsLocal: true } player)
                    {
                        var pos = player.Position;
                        bool here = Contains(pos.x, pos.z);
                        _visiting = here;
                        if (here && !player.IsDead && !player.IsInVehicle)
                        {
                            Point local = (pos.x-X, pos.z-Z);
                            bool buried = pos.y < Y + Ground(local.x,local.z) - 1.2f;
                            if (!Ready || buried || (checkSpawn && !CanResume(local)))
                                Land(Ready ? IslandFeet : MainlandFeet, !Ready);
                            else checkSpawn = false;
                        }
                        else if (!here) checkSpawn = false;
                        if (Ready && _streets != null && _sites != null)
                        {
                            _streets.Refresh(pos);
                            if (tick++ % 5 == 0)
                            {
                                _inbound ??= Prompt(_streets.Platform, true);
                                _outbound ??= Prompt(_streets.Mainland, false);
                                _sites.Refresh();
                                _map ??= new TownMap();
                                _map.Refresh(_sites);
                                Pin(MainlandPin, "Bellhaven Tram", _streets.Mainland.position);
                                Pin(ReturnPin, "Hyland Tram", _streets.Platform.position);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (!_warned) Warn("Town refresh", ex);
                    _warned = true;
                }
                yield return delay;
            }
        }

        private static void Pin(string id, string name, Vector3 point)
        {
            if (MapPOIManager.Get(id) is { IsRemoved: false }) return;
            new MapPOIBuilder(id).WithLabel(name).WithPosition(point).WithTextVisibility(MapPOITextVisibility.Always).Build();
        }

        private static InteractionPrompt Prompt(Transform kiosk, bool returning) =>
            InteractionPrompt.CreateBuilder(kiosk.gameObject).WithRange(2.8f).WithoutAngleLimit().WithPriority(8)
                .WithMessage(returning ? "Free tram to Hyland" : "Free tram to Bellhaven")
                .OnInteractionStarted(() => Ride(returning)).Build();

        private static void Ride(bool returning)
        {
            try
            {
                if (!Ready || _streets == null || _inbound == null || _outbound == null ||
                    Player.Local is not { IsLocal: true } rider || Time.unscaledTime < _nextRide ||
                    rider.IsInVehicle || rider.IsSkating || rider.IsSleeping || rider.IsDead || rider.IsUnconscious ||
                    rider.IsRagdolled || rider.IsArrested || rider.IsTased) return;
                var source = returning ? _streets.Platform : _streets.Mainland;
                if ((source.position - rider.Position).sqrMagnitude > 16) return;
                Land(returning ? MainlandFeet : IslandFeet, returning);
            }
            catch (Exception ex) { Warn("Tram", ex); }
        }

        private static void Land(Vector3 point, bool faceSouth)
        {
            if (Time.unscaledTime < _nextRide) return;
            foreach (float offset in new[] { 0f, -.94f, .94f, -1.88f, 1.88f, -2.82f })
            {
                var at = point + Vector3.right * offset;
                if (!Physics.Raycast(at + Vector3.up * .4f, Vector3.down, out var hit, .72f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < .94f) continue;
                var feet = hit.point;
                if (Physics.CheckCapsule(feet + Vector3.up * .44f, feet + Vector3.up * 1.57f, .36f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (BunkerWorld.RecoverPlayer(feet + Vector3.up * .06f, Quaternion.Euler(0, faceSouth ? 180 : 0, 0)))
                    _nextRide = Time.unscaledTime + 1.25f;
                return;
            }
        }

        public void OnPreSceneChange()
        {
            Release();
            _failed = _warned = false;
        }

        private static void Release()
        {
            Ready = _visiting = false;
            _nextRide = 0;
            if (_loop != null) MelonCoroutines.Stop(_loop);
            _loop = null;
            void Cleanup(Action action)
            {
                try { action(); }
                catch (Exception ex) { Warn("Unload", ex); }
            }
            Cleanup(() => _inbound?.Remove());
            Cleanup(() => _outbound?.Remove());
            Cleanup(() => MapPOIManager.Remove(MainlandPin));
            Cleanup(() => MapPOIManager.Remove(ReturnPin));
            Cleanup(() => _map?.Dispose());
            Cleanup(() => _sites?.Dispose());
            Cleanup(() => _streets?.Dispose());
            if (_root != null) Object.Destroy(_root);
            _inbound = _outbound = null;
            _root = null;
            _streets = null;
            _sites = null;
            _map = null;
            TownHooks.Reset();
        }
    }
}
