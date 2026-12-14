using System;
using System.Reflection;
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
        private struct SeenOfficer
        {
            internal NPC? Wrapper;
            internal SkinnedMeshRenderer? Body;
            internal float ResolveAt;
        }

        private static readonly SeenOfficer[] Seen = new SeenOfficer[Officers.Length];
        private static readonly FieldInfo? Native = typeof(NPC).GetField("S1NPC",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static bool _running, _warned, _refreshLogged;
        private static int _index;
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
            _index = 0;
            _next = 0;
            Array.Clear(Seen, 0, Seen.Length);
            Recovery.Reset();
        }

        // Local rendering must keep sampling independently of game-time tick delivery.
        internal static void Tick()
        {
            if (!_running) return;
            float now = Time.unscaledTime;
            if (now < _next) return;
            // One slot per frame at most, even after a long frame. An unseen or
            // obstructed officer still misses that round of consecutive samples.
            float interval = .75f / Officers.Length;
            if (now - _next >= interval) _next = now;
            _next += interval;
            int index = _index;
            _index = (index + 1) % Officers.Length;
            if (index == 0) Recovery.BeginSample();
            try
            {
                if (Time.timeScale <= 0 || !VisibilityClient.IsRemote()) return;
                ref var seen = ref Seen[index];
                if (seen.Wrapper == null || now >= seen.ResolveAt)
                {
                    var current = Officers[index]();
                    if (!ReferenceEquals(seen.Wrapper, current)) seen.Body = null;
                    seen.Wrapper = current;
                    seen.ResolveAt = now + 5;
                }
                var officer = seen.Wrapper;
                if (officer == null || (Native?.GetValue(officer) ?? GameBridge.GetMember(officer, "S1NPC")) is not Behaviour npc ||
                    npc == null || !npc.isActiveAndEnabled)
                {
                    seen = default;
                    return;
                }
                Inspect(officer, npc, ref seen);
            }
            catch (Exception error)
            {
                Seen[index] = default;
                Warn(error);
            }
        }

        private static void Inspect(NPC officer, Behaviour npc, ref SeenOfficer seen)
        {
            var parent = npc.transform;
            Vector3 point = parent.position + Vector3.up;
            if (Player.Local is not { } player || (point - player.Position).sqrMagnitude > 18 * 18) return;
            var camera = Camera.main;
            if (camera == null || !camera.isActiveAndEnabled) return;
            Vector3 screen = camera.WorldToViewportPoint(point);
            if (screen.z <= 0 || screen.z > 18 || screen.x < 0 || screen.x > 1 || screen.y < 0 || screen.y > 1) return;

            if (GameBridge.GetMember(npc, "Avatar") is not Behaviour avatar || avatar == null || !avatar.enabled) return;
            var root = avatar.transform;
            // Only a confirmed healthy sample supplies this shortcut. Any lost,
            // detached or disabled body goes through a fresh inspection below.
            var body = seen.Body;
            if (body != null && body.enabled && body.gameObject.activeInHierarchy && body.sharedMesh != null &&
                body.transform.IsChildOf(root) && body.rootBone is { } bone && bone != null &&
                bone.gameObject.activeInHierarchy && bone.IsChildOf(root) && !body.forceRenderingOff &&
                (camera.cullingMask & (1 << body.gameObject.layer)) != 0) return;
            seen.Body = null;
            if (TimeManager.SleepInProgress || TimeManager.IsEndOfDay || CutsceneManager.IsPlaying ||
                player.IsSleeping || player.IsDead || player.IsArrested || player.IsUnconscious || player.IsRagdolled ||
                npc.gameObject.scene.name != "Main" ||
                GameBridge.GetMember(npc, "NetworkObject") is not Component network || network == null ||
                GameBridge.GetMember(network, "IsSpawned") is not true ||
                GameBridge.GetMember(network, "IsDeinitializing") is true ||
                !officer.IsVisible || !officer.IsConscious || officer.IsInBuilding || officer.IsInVehicle ||
                GameBridge.GetMember(npc, "IsCulled") is true || GameBridge.GetMember(npc, "IsRagdolled") is true ||
                root == parent || !root.IsChildOf(parent) || !root.parent.gameObject.activeInHierarchy || !HasRig(avatar)) return;

            if (Physics.Linecast(camera.transform.position, point, out var hit, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && (hit.transform == null || !hit.transform.IsChildOf(parent))) return;

            var state = ReadState(root, camera, out var enabledBody);
            if (state == GuestOfficerState.Healthy) seen.Body = enabledBody;
            if (!Recovery.ShouldRefresh(avatar.GetInstanceID(), state)) return;

            var show = avatar.GetType().GetMethod("SetVisible", new[] { typeof(bool) })
                ?? throw new MissingMethodException(avatar.GetType().FullName, "SetVisible(bool)");

            // The game can hide the Avatar GameObject itself. Reactivate only that
            // exact visual root when its NPC and every ancestor are already active.
            if (state == GuestOfficerState.InactiveAvatar) avatar.gameObject.SetActive(true);
            show.Invoke(avatar, new object[] { true });
            if (!_refreshLogged)
            {
                Logger.Msg($"Refreshed a guest officer avatar. Before={state}, after={ReadState(root, camera, out _)}.");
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

        private static GuestOfficerState ReadState(Transform root, Camera camera, out SkinnedMeshRenderer? enabledBody)
        {
            // Use the project's per-node lookup instead of IL2CPP's generic
            // GetComponentInChildren. Renderer.isVisible also includes ordinary occlusion.
            var skins = new GuestOfficerSkins();
            enabledBody = null;
            ObserveBranch(root, root, camera.cullingMask, ref skins, ref enabledBody);
            return skins.State(root.gameObject.activeSelf);
        }

        // Visit the rig directly so the initial sample and fault checks don't
        // allocate a nested iterator for every bone and attachment.
        private static void ObserveBranch(Transform node, Transform root, int mask,
            ref GuestOfficerSkins skins, ref SkinnedMeshRenderer? enabledBody)
        {
            var skin = node.GetComponent<SkinnedMeshRenderer>();
            if (skin != null && skin.sharedMesh != null && skin.rootBone is { } bone && bone != null &&
                ActiveUnder(node, root) && ActiveUnder(bone, root))
            {
                string name = skin.name;
                bool enabled = skin.enabled;
                if (enabled && (name == "Body" || name.StartsWith("Body_LOD", StringComparison.Ordinal))) enabledBody = skin;
                skins.Observe(name, enabled, !skin.forceRenderingOff && (mask & (1 << skin.gameObject.layer)) != 0);
            }
            int count = node.childCount;
            for (int i = 0; i < count; i++)
                ObserveBranch(node.GetChild(i), root, mask, ref skins, ref enabledBody);
        }

        private static void Warn(Exception error)
        {
            if (!_warned) Logger.Warning($"Guest officer visibility check unavailable: {error.GetBaseException().Message}");
            _warned = true;
        }
    }
}
