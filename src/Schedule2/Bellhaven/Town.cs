using System;
using System.Collections;
using MelonLoader;
using S1API.Entities;
using S1API.Logging;
using Schedule2.Properties;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    public sealed class Town : ISchedule2Module
    {
        private static readonly Log Logger = new("Schedule2.Bellhaven");
        internal static readonly Vector3 MainlandFeet = new(143.8f, 4.2f, -101.4f);
        internal static readonly Vector3 IslandFeet = At((LandingX, LandingZ));
        private static GameObject? _root;
        private static StreetMesh? _streets;
        private static TownSites? _sites;
        private static TownMap? _map;
        private static ManorRoad? _road;
        private static object? _loop;
        private static float _nextRecovery;
        private static bool _failed, _warned, _visiting;

        internal static void Animate()
        {
            if (_visiting && Ready) _streets?.Animate(Time.time,visibleOnly:true);
        }

        public int Order => 25;
        internal static bool Ready { get; private set; }
        internal static MeshCollider? RidingSurface => Ready ? _streets?.RidingSurface : null;

        internal static Vector3 At((float x, float z) site) =>
            new(X + site.x, Y + Core.Bellhaven.StreetGrade.Shared.Height(site), Z + site.z);
        internal static void Warn(string context, Exception ex) => Logger.Warning(context + " • " + ex.GetBaseException().Message);
        internal static void Bind(NPC npc, Resident person) => _sites?.Bind(npc, person);

        public void Initialize()
        {
            TownHooks.Install();
            TownBusinesses.Register();
        }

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
                _root.transform.position = new Vector3(X, Y, Z);
                _streets = new StreetMesh(_root.transform);
                _road = new ManorRoad();
                _streets.Build(_road.Open(), TownBusinesses.Registered);
                _sites = new TownSites(_root.transform);
                try { _sites.Bake(); }
                finally { _streets.ReleaseFootprint(); }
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
            KingsCorner.Bind(_streets?.CornerCounter);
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
                        bool road = OnRoad(pos.x,pos.z);
                        bool here = Contains(pos.x, pos.z) || road;
                        _visiting = here;
                        if (here && !player.IsDead && !player.IsInVehicle)
                        {
                            Point local = (pos.x-X, pos.z-Z);
                            float floor = road ? RoadHeight(pos.x) : Y + Core.Bellhaven.StreetGrade.Shared.Height(local);
                            bool buried = pos.y < floor - 1.2f;
                            if (!Ready || buried || (checkSpawn && !CanResume(local, TownBusinesses.Registered)))
                                Recover(Ready && !road ? IslandFeet : MainlandFeet, !Ready || road);
                            else checkSpawn = false;
                        }
                        else if (!here) checkSpawn = false;
                        if (Ready && _streets != null && _sites != null)
                        {
                            _streets.Refresh(pos);
                            // Share the refresh across four wards and the map.
                            // No single frame walks all 44 native NPC wrappers.
                            int phase = tick;
                            tick = (tick+1) % (Wards.Length+1);
                            if (phase < Wards.Length) _sites.RefreshWard(phase);
                            else
                            {
                                _map ??= new TownMap();
                                _map.Refresh(_sites);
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

        private static void Recover(Vector3 point, bool faceSouth)
        {
            if (Time.unscaledTime < _nextRecovery) return;
            foreach (float offset in new[] { 0f, -.94f, .94f, -1.88f, 1.88f, -2.82f })
            {
                var at = point + Vector3.right * offset;
                if (!Physics.Raycast(at + Vector3.up * .4f, Vector3.down, out var hit, .72f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < .94f) continue;
                var feet = hit.point;
                if (Physics.CheckCapsule(feet + Vector3.up * .44f, feet + Vector3.up * 1.57f, .36f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (BunkerWorld.RecoverPlayer(feet + Vector3.up * .06f, Quaternion.Euler(0, faceSouth ? 180 : 0, 0)))
                    _nextRecovery = Time.unscaledTime + 1.25f;
                return;
            }
        }

        public void OnPreSceneChange()
        {
            Release();
            _failed = _warned = false;
        }

        internal static void Release()
        {
            Ready = _visiting = false;
            _nextRecovery = 0;
            if (_loop != null) MelonCoroutines.Stop(_loop);
            _loop = null;
            void Cleanup(Action action)
            {
                try { action(); }
                catch (Exception ex) { Warn("Unload", ex); }
            }
            Cleanup(KingsCorner.Release);
            Cleanup(() => _map?.Dispose());
            Cleanup(() => _sites?.Dispose());
            Cleanup(() => _streets?.Dispose());
            Cleanup(() => _road?.Dispose());
            _road = null;
            if (_root != null) Object.Destroy(_root);
            _root = null;
            _streets = null;
            _sites = null;
            _map = null;
            TownHooks.Reset();
        }
    }
}
