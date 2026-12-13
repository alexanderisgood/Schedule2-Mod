using System;
using System.Reflection;
using S1API.Cutscenes;
using S1API.Entities;
using S1API.Entities.NPCs.PoliceOfficers;
using S1API.GameTime;
using S1API.Logging;
using Schedule2.Core.Market;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Market
{
    // Treat NPC.isVisible as authoritative. The avatar and its animated meshes are local.
    // Only ask the avatar to refresh when those states persistently disagree.
    public sealed class GuestOfficerVisibility : ISchedule2Module
    {
        private static readonly Log Logger = new("Schedule2.Officers");
        private static readonly GuestOfficerRecovery Recovery = new();
        private static bool _running, _warned, _inactiveLogged, _refreshLogged;
        private static float _next;

        public int Order => 33;
        public void Initialize() { }
        public void OnPreLoad() => Stop();
        public void OnPreSceneChange() => Stop();

        public void OnLoadComplete()
        {
            Stop();
            if (GameBridge.IsHost) return;
            _running = true;
            TimeManager.OnTick += Tick;
        }

        internal static void Stop()
        {
            if (!_running) return;
            TimeManager.OnTick = (TimeManager.OnTick - Tick) ?? delegate { };
            _running = _warned = _inactiveLogged = _refreshLogged = false;
            _next = 0;
            Recovery.Reset();
        }

        private static void Tick()
        {
            if (!_running || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + .75f;
            Recovery.BeginSample();
            try
            {
                var finder = GameBridge.GetGameType("FishNet.InstanceFinder");
                if (finder == null || finder.GetProperty("IsServer")?.GetValue(null) is not false ||
                    finder.GetProperty("IsClient")?.GetValue(null) is not true ||
                    TimeManager.SleepInProgress || TimeManager.IsEndOfDay || CutsceneManager.IsPlaying ||
                    Player.Local is not { } player || player.IsSleeping || player.IsDead || player.IsArrested ||
                    player.IsUnconscious || player.IsRagdolled) return;
                var camera = Camera.main;
                if (camera == null || !camera.isActiveAndEnabled) return;

                // The same small registry used by LawManager.ActiveOfficerCount.
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                var type = GameBridge.GetGameType("ScheduleOne.Police.PoliceOfficer");
                var officers = type?.GetProperty("Officers", flags)?.GetValue(null) ??
                    type?.GetField("Officers", flags)?.GetValue(null);
                if (officers == null) return;
                Vector3 position = player.Position;
                foreach (var entry in DispatchNative.Items(officers))
                {
                    if (entry is not Behaviour officer || officer == null || !officer.isActiveAndEnabled) continue;
                    try { Inspect(officer, camera, position); }
                    catch (Exception error) { Warn(error); }
                }
            }
            catch (Exception error) { Warn(error); }
        }

        private static void Inspect(Behaviour officer, Camera camera, Vector3 player)
        {
            Vector3 point = officer.transform.position + Vector3.up;
            if ((point - player).sqrMagnitude > 18 * 18 || officer.gameObject.scene.name != "Main") return;
            Vector3 screen = camera.WorldToViewportPoint(point);
            if (screen.z <= 0 || screen.z > 18 || screen.x < 0 || screen.x > 1 || screen.y < 0 || screen.y > 1) return;

            if (GameBridge.GetNativeComponent(officer.gameObject, "ScheduleOne.NPCs.NPC") is not Behaviour npc ||
                npc == null || !npc.isActiveAndEnabled ||
                GameBridge.GetMember(npc, "NetworkObject") is not Component network || network == null ||
                GameBridge.GetMember(network, "IsSpawned") is not true ||
                GameBridge.GetMember(network, "IsDeinitializing") is true ||
                GameBridge.GetMember(npc, "isVisible") is not true || GameBridge.GetMember(npc, "IsConscious") is not true ||
                GameBridge.GetMember(npc, "isInBuilding") is not false || GameBridge.GetMember(npc, "IsInVehicle") is not false ||
                GameBridge.GetMember(npc, "Avatar") is not Behaviour avatar || avatar == null ||
                !avatar.transform.IsChildOf(npc.transform)) return;

            if (!avatar.isActiveAndEnabled)
            {
                if (!_inactiveLogged) Logger.Msg("A visible guest officer has an inactive avatar. Left it inactive.");
                _inactiveLogged = true;
                return;
            }
            var skin = avatar.GetComponentInChildren<SkinnedMeshRenderer>();
            if (skin == null) return;
            int id = avatar.GetInstanceID();
            if (skin.enabled)
            {
                Recovery.Visible(id);
                return;
            }

            if (Recovery.WaitingForVisible(id) || !IsRegularOfficer(npc) || !HasLiveRig(avatar) ||
                !AllSkinsDisabled(avatar, camera) || !Recovery.ShouldRefresh(id)) return;

            var show = avatar.GetType().GetMethod("SetVisible", new[] { typeof(bool) })
                ?? throw new MissingMethodException(avatar.GetType().FullName, "SetVisible(bool)");
            show.Invoke(avatar, new object[] { true });
            if (!_refreshLogged) Logger.Msg($"Refreshed a guest officer avatar. First animated mesh enabled={skin.enabled}.");
            _refreshLogged = true;
        }

        private static bool IsRegularOfficer(Behaviour npc)
        {
            // Require the actual built-in character. Event doubles and prefab
            // copies can have the same ID without owning the S1API wrapper.
            return GameBridge.GetMember(npc, "ID") is string name && NPC.Get(name) is { } wrapper &&
                wrapper.GetType().Assembly == typeof(OfficerBailey).Assembly &&
                wrapper.GetType().Namespace == typeof(OfficerBailey).Namespace &&
                GameBridge.GetMember(wrapper, "S1NPC") as Component == npc &&
                GameBridge.GetMember(npc, "IsCulled") is not true && GameBridge.GetMember(npc, "IsRagdolled") is not true;
        }

        private static bool HasLiveRig(Behaviour avatar)
        {
            if (GameBridge.GetMember(avatar, "_impostor") is Component proxy &&
                proxy != null && proxy.gameObject.activeInHierarchy) return false;
            return GameBridge.GetMember(avatar, "IsCulled") is not true &&
                GameBridge.GetMember(avatar, "IsRagdolled") is not true &&
                GameBridge.GetMember(avatar, "Animation") is Behaviour rig && rig != null && rig.isActiveAndEnabled &&
                GameBridge.GetMember(rig, "animator") is Animator animator && animator != null && animator.isActiveAndEnabled &&
                animator.transform.IsChildOf(avatar.transform);
        }

        private static bool AllSkinsDisabled(Behaviour avatar, Camera camera)
        {
            // Renderer.isVisible would also be false for normal camera occlusion.
            bool attached = false;
            foreach (var skin in GameBridge.ComponentsInHierarchy<SkinnedMeshRenderer>(avatar.transform))
            {
                if (!skin.gameObject.activeInHierarchy || skin.sharedMesh == null) continue;
                if (skin.enabled || skin.forceRenderingOff || (camera.cullingMask & (1 << skin.gameObject.layer)) == 0)
                    return false;
                if (skin.rootBone != null && skin.rootBone.IsChildOf(avatar.transform)) attached = true;
            }
            return attached;
        }

        private static void Warn(Exception error)
        {
            if (!_warned) Logger.Warning($"Guest officer visibility check unavailable: {error.GetBaseException().Message}");
            _warned = true;
        }
    }
}
