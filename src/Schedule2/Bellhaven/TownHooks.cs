using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    internal static class TownHooks
    {
        private const string Behaviour = "ScheduleOne.NPCs.Behaviour.DealerAttendDealBehaviour";
        private static readonly HashSet<int> Travelling = new();
        private static bool _installed;
        private static bool _warned;

        internal static void Install()
        {
            if (_installed) return;
            _installed = true;
            var harmony = new HarmonyLib.Harmony("schedule2.bellhaven");
            void Patch(string owner, string method, string hook, bool after = false)
            {
                try
                {
                    var type = GameBridge.GetGameType(owner) ?? throw new TypeLoadException(owner);
                    var target = AccessTools.Method(type, method) ?? throw new MissingMethodException(owner, method);
                    var patch = AccessTools.Method(typeof(TownHooks), hook);
                    if (patch.IsGenericMethodDefinition) patch = patch.MakeGenericMethod(target.ReturnType);
                    if (after) harmony.Patch(target, postfix: new HarmonyMethod(patch));
                    else harmony.Patch(target, prefix: new HarmonyMethod(patch));
                }
                catch (Exception ex) { Town.Warn(method, ex); }
            }
            Patch("ScheduleOne.Map.MapPositionUtility", "GetMapPosition", nameof(Place), true);
            Patch("ScheduleOne.Map.Map", "GetRegionFromPosition", nameof(Region));
            Patch(KingsCorner.ShopType, "Awake", nameof(ShopAwake));
            Patch(Behaviour, "Activate", nameof(Travel));
            Patch(Behaviour, "Resume", nameof(Travel));
            Patch(Behaviour, "Deactivate", nameof(Return), true);
        }

        private static void ShopAwake(Component __instance) => KingsCorner.Prepare(__instance);

        // MapApp centres POIs on ContentRect. Its eastern extension moves that
        // centre, so apply one offset to every pin, including the player arrow.
        private static void Place(ref Vector2 __result)
        {
            if (TownMap.Expanded) __result.x -= EastExtension*.5f;
        }

        // Vanilla cartel influence, rank and dialogue tables are indexed by a
        // six-value enum. Resolve the new road and town to a valid parent.
        private static bool Region<T>(Vector3 __0, ref T __result) where T : struct, Enum
        {
            if (!Town.Ready || (!Contains(__0.x, __0.z) && !(__0.x>166 && OnRoad(__0.x,__0.z)))) return true;
            return !Enum.TryParse(Regions[Zone(__0.x, __0.z)], out __result);
        }

        private static void Travel(Component __instance) => Cross(__instance, false);
        private static void Return(Component __instance) => Cross(__instance, true);

        // Hyland and the extension have separate navigation bakes. Native NPCs
        // assume every off-mesh link is a ladder. Keep cross-region contracts
        // host-owned and only transfer a dealer if its route is disconnected.
        private static void Cross(Component instance, bool returning)
        {
            if (!Town.Ready || !GameBridge.IsHost || instance == null) return;
            try
            {
                var task = GameBridge.GetNativeComponent(instance.gameObject, Behaviour);
                if (task == null || GameBridge.GetMember(task, "_dealer") is not Component native || native == null ||
                    GameBridge.GetMember(native, "ID") is not string id) return;
                int key = native.GetInstanceID();
                bool livesHere = Find(id)?.Dealer == true;
                bool goingHere;
                if (returning)
                {
                    if (!Travelling.Contains(key)) return;
                    goingHere = livesHere;
                }
                else
                {
                    if (GameBridge.GetMember(task, "_contract") is not { } contract ||
                        GameBridge.GetMember(contract, "DeliveryLocation") is not { } location ||
                        GameBridge.GetMember(location, "CustomerStandPoint") is not Transform stand || stand == null) return;
                    goingHere = Contains(stand.position.x, stand.position.z);
                }
                var pos = native.transform.position;
                if ((Contains(pos.x, pos.z) || OnRoad(pos.x,pos.z) && pos.x>RoadStart+1) != goingHere)
                {
                    var destination = goingHere ? Town.IslandFeet + Vector3.forward * 2f : Town.MainlandFeet;
                    if (!NavMesh.SamplePosition(destination, out var hit, 3f, NavMesh.AllAreas)) return;
                    var path = new NavMeshPath();
                    if (!NavMesh.CalculatePath(pos,hit.position,NavMesh.AllAreas,path) ||
                        path.status!=NavMeshPathStatus.PathComplete)
                    {
                        if (GameBridge.GetMember(native, "Movement") is not { } movement ||
                            AccessTools.Method(movement.GetType(), "Warp", new[] { typeof(Vector3) }) is not { } warp) return;
                        warp.Invoke(movement, new object[] { hit.position });
                    }
                }
                // Reconstruct an away trip if a save resumes at the destination.
                if (!returning && livesHere != goingHere) Travelling.Add(key);
                else Travelling.Remove(key);
            }
            catch (Exception ex)
            {
                if (!_warned) Town.Warn("Dealer travel", ex);
                _warned = true;
            }
        }

        internal static void Reset()
        {
            Travelling.Clear();
            _warned = false;
        }
    }
}
