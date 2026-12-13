using System;
using S1API.Cutscenes;
using S1API.Entities;
using S1API.Entities.NPCs.PoliceOfficers;
using S1API.GameTime;
using S1API.Logging;
using Schedule2.Core.Market;
using UnityEngine;

namespace Schedule2.Market
{
    // NPC visibility belongs to the game. Only reconcile a guest's local visual
    // hierarchy when a spawned, visible officer has a persistent rendering fault.
    public sealed class GuestOfficerVisibility : ISchedule2Module
    {
        private static readonly Log Logger = new("Schedule2.Officers");
        private static readonly GuestOfficerRecovery Recovery = new();
        // Built-in wrappers resolve the canonical NPC from NPCManager.NPCRegistry.
        // A client need not have populated the police simulation's active list.
        private static readonly Func<NPC?>[] Officers =
        {
            NPC.Get<OfficerBailey>, NPC.Get<OfficerCooper>, NPC.Get<OfficerGreen>,
            NPC.Get<OfficerHoward>, NPC.Get<OfficerJackson>, NPC.Get<OfficerLee>,
            NPC.Get<OfficerLopez>, NPC.Get<OfficerMurphy>, NPC.Get<OfficerOakley>
        };
        private static bool _running, _warned, _refreshLogged;
        private static float _next;

        public int Order => 33;
        public void Initialize() { }
        public void OnPreLoad() => Stop();
        public void OnPreSceneChange() => Stop();

        public void OnLoadComplete()
        {
            Stop();
            _running = !GameBridge.IsHost;
        }

        internal static void Stop()
        {
            _running = _warned = _refreshLogged = false;
            _next = 0;
            Recovery.Reset();
        }

        // Local rendering must keep sampling independently of game-time tick delivery.
        internal static void Tick()
        {
            if (!_running || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + .75f;
            Recovery.BeginSample();
            try
            {
                var finder = GameBridge.GetGameType("FishNet.InstanceFinder");
                if (finder == null || finder.GetProperty("IsServer")?.GetValue(null) is not false ||
                    finder.GetProperty("IsClient")?.GetValue(null) is not true ||
                    Time.timeScale <= 0 || TimeManager.SleepInProgress || TimeManager.IsEndOfDay || CutsceneManager.IsPlaying ||
                    Player.Local is not { } player || player.IsSleeping || player.IsDead || player.IsArrested ||
                    player.IsUnconscious || player.IsRagdolled) return;
                var camera = Camera.main;
                if (camera == null || !camera.isActiveAndEnabled) return;

                Vector3 position = player.Position;
                foreach (var resolve in Officers)
                {
                    try
                    {
                        if (resolve() is { } officer && GameBridge.GetMember(officer, "S1NPC") is Behaviour npc &&
                            npc != null && npc.isActiveAndEnabled) Inspect(officer, npc, camera, position);
                    }
                    catch (Exception error) { Warn(error); }
                }
            }
            catch (Exception error) { Warn(error); }
        }

        private static void Inspect(NPC officer, Behaviour npc, Camera camera, Vector3 player)
        {
            Vector3 point = npc.transform.position + Vector3.up;
            if ((point - player).sqrMagnitude > 18 * 18 || npc.gameObject.scene.name != "Main") return;
            Vector3 screen = camera.WorldToViewportPoint(point);
            if (screen.z <= 0 || screen.z > 18 || screen.x < 0 || screen.x > 1 || screen.y < 0 || screen.y > 1) return;

            if (GameBridge.GetMember(npc, "NetworkObject") is not Component network || network == null ||
                GameBridge.GetMember(network, "IsSpawned") is not true ||
                GameBridge.GetMember(network, "IsDeinitializing") is true ||
                !officer.IsVisible || !officer.IsConscious || officer.IsInBuilding || officer.IsInVehicle ||
                GameBridge.GetMember(npc, "IsCulled") is true || GameBridge.GetMember(npc, "IsRagdolled") is true ||
                GameBridge.GetMember(npc, "Avatar") is not Behaviour avatar || avatar == null || !avatar.enabled ||
                avatar.transform == npc.transform || !avatar.transform.IsChildOf(npc.transform) ||
                !avatar.transform.parent.gameObject.activeInHierarchy || !HasRig(avatar)) return;

            if (Physics.Linecast(camera.transform.position, point, out var hit, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && (hit.transform == null || !hit.transform.IsChildOf(npc.transform))) return;

            var state = ReadState(avatar, camera);
            if (!Recovery.ShouldRefresh(avatar.GetInstanceID(), state)) return;

            var show = avatar.GetType().GetMethod("SetVisible", new[] { typeof(bool) })
                ?? throw new MissingMethodException(avatar.GetType().FullName, "SetVisible(bool)");

            // The game can hide the Avatar GameObject itself. Reactivate only that
            // exact visual root when its NPC and every ancestor are already active.
            if (state == GuestOfficerState.InactiveAvatar) avatar.gameObject.SetActive(true);
            show.Invoke(avatar, new object[] { true });
            if (!_refreshLogged)
            {
                Logger.Msg($"Refreshed a guest officer avatar. Before={state}, after={ReadState(avatar, camera)}.");
                _refreshLogged = true;
            }
        }

        private static bool HasRig(Behaviour avatar)
        {
            if (GameBridge.GetMember(avatar, "_impostor") is Component proxy && proxy != null &&
                (proxy.gameObject.activeInHierarchy || ActiveUnder(proxy.transform, avatar.transform))) return false;
            return GameBridge.GetMember(avatar, "IsCulled") is not true &&
                GameBridge.GetMember(avatar, "IsRagdolled") is not true &&
                GameBridge.GetMember(avatar, "Animation") is Behaviour rig && rig != null && rig.enabled &&
                ActiveUnder(rig.transform, avatar.transform) &&
                GameBridge.GetMember(rig, "animator") is Animator animator && animator != null && animator.enabled &&
                ActiveUnder(animator.transform, avatar.transform);
        }

        // Permit the avatar itself to be inactive, never an independently hidden branch.
        private static bool ActiveUnder(Transform node, Transform root)
        {
            for (var current = node; current != null; current = current.parent)
            {
                if (current == root) return true;
                if (!current.gameObject.activeSelf) return false;
            }
            return false;
        }

        private static GuestOfficerState ReadState(Behaviour avatar, Camera camera)
        {
            // Use the project's per-node lookup instead of IL2CPP's generic
            // GetComponentInChildren. Renderer.isVisible also includes ordinary occlusion.
            var skins = new GuestOfficerSkins();
            var root = avatar.transform;
            foreach (var skin in GameBridge.ComponentsInHierarchy<SkinnedMeshRenderer>(root))
            {
                if (skin.sharedMesh == null || skin.rootBone == null ||
                    !ActiveUnder(skin.transform, root) || !ActiveUnder(skin.rootBone, root)) continue;
                skins.Observe(skin.name, skin.enabled,
                    !skin.forceRenderingOff && (camera.cullingMask & (1 << skin.gameObject.layer)) != 0);
            }
            return skins.State(avatar.gameObject.activeSelf);
        }

        private static void Warn(Exception error)
        {
            if (!_warned) Logger.Warning($"Guest officer visibility check unavailable: {error.GetBaseException().Message}");
            _warned = true;
        }
    }
}
