using System;
using System.Reflection;
using S1API.Entities;
using S1API.Input;
using S1API.Logging;
using Schedule2.Core.Boards;
using UnityEngine;

namespace Schedule2.Boards
{
    public sealed class BoostBoard : ISchedule2Module
    {
        private static readonly Log Logger = new("Schedule2.Afterburner");
        private static readonly PropertyInfo? Keyboard = GameBridge.GetGameType("UnityEngine.InputSystem.Keyboard")
            ?.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
        private static BoostDrive _drive = new();
        private static Component? _camera;
        private static Rigidbody? _body;
        private static BoardSkin? _skin;
        private static Component? _ride;
        private static readonly BoardMount Mount = new();
        private static bool _reportedProxy;
        private static bool _forward, _enabled, _warned;
        private static float _inspectAt;
        internal static bool Loaded { get; private set; }

        public int Order => 13;
        public void Initialize() => BoardCatalog.Install();
        public void OnPreLoad() => BoardCatalog.Register();
        public void OnLoadComplete()
        {
            Loaded = true;
            if (BoardCatalog.Register() == null) Logger.Warning("Waiting for native skateboard definitions.");
        }
        public void OnPreSceneChange() => Stop();

        internal static Component? Active(Player player) =>
            player.IsSkating && GameBridge.GetMember(player, "S1Player") is { } native
                ? GameBridge.GetMember(native, "ActiveSkateboard") as Component : null;

        private static string? EquippedId()
        {
            var inventory = GameBridge.NativeSingleton("ScheduleOne.PlayerScripts.PlayerInventory");
            if (inventory == null) return null;
            // This is the rider's selected hotbar slot. A board sitting elsewhere
            // in the backpack is never evidence that the player mounted it.
            var slot = GameBridge.GetMember(inventory, "equippedSlot");
            var item = (slot == null ? null : GameBridge.GetMember(slot, "ItemInstance")) ??
                GameBridge.GetMember(inventory, "EquippedItem");
            if (item != null && GameBridge.GetMember(item, "ID") is string id && id.Length != 0) return id;
            if (GameBridge.GetMember(inventory, "Equippable") is Component hand && hand != null &&
                GameBridge.GetMember(hand, "itemInstance") is { } held)
                return GameBridge.GetMember(held, "ID") as string;
            return null;
        }

        private static bool OwnedByRider(Player player, Component board)
        {
            if (board == null || !board.gameObject.activeInHierarchy || !player.IsLocal) return false;
            if (GameBridge.GetMember(board, "IsOwner") is true) return true;
            // The network behaviours can appear before the client-side owner
            // flag. Still require an exact connection match to the local rider.
            return GameBridge.GetMember(player, "S1Player") is { } native &&
                GameBridge.GetMember(native, "Owner") is { } owner &&
                GameBridge.GetMember(owner, "ClientId") is int peer && peer >= 0 && BoardSync.Owner(board) == peer;
        }

        private static bool Identify(Component board, string? selected)
        {
            string? proxy = GameBridge.GetMember(board, "Equippable") is Component equip && equip != null &&
                GameBridge.GetMember(equip, "itemInstance") is { } item ? GameBridge.GetMember(item, "ID") as string : null;
            if (!Mount.Matches(proxy, selected, Time.unscaledTime)) return false;
            if (!_reportedProxy && proxy != BoardCatalog.Id)
            {
                Logger.Msg("Matched an Afterburner from the rider's hotbar on a replicated skateboard.");
                _reportedProxy = true;
            }
            return true;
        }

        private static bool Key(KeyCode key, bool pressed)
        {
            // Use the physical keys, including on Input System builds where
            // the legacy Input module is disabled or Sprint has been rebound.
            if (Keyboard?.GetValue(null) is { } keyboard &&
                GameBridge.GetMember(keyboard, key == KeyCode.Space ? "spaceKey" : "leftShiftKey") is { } button &&
                GameBridge.GetMember(button, pressed ? "wasPressedThisFrame" : "isPressed") is bool down)
                return down;
            return pressed ? Input.GetKeyDown(key) : Input.GetKey(key);
        }

        private static bool AcceptsInput(Player player, Component board)
        {
            if (_camera == null) _camera = GameBridge.NativeSingleton("ScheduleOne.PlayerScripts.PlayerCamera") as Component;
            if (Time.deltaTime <= 0 || !Application.isFocused || Cursor.lockState != CursorLockMode.Locked ||
                Controls.IsTyping || player.IsDead || player.IsUnconscious || player.IsArrested || player.IsRagdolled ||
                player.IsTased || player.IsSleeping || player.IsInVehicle || _camera == null ||
                GameBridge.GetMember(_camera, "activeUIElementCount") is > 0) return false;
            // A mounted guest's hand prop can be disabled or entirely absent.
            // Use the active ridden board, not the hand's equip animation state.
            return _ride == board && !player.IsReadyToSleep;
        }

        internal static void Tick()
        {
            if (!Loaded) return;
            BoardSync.Tick();
            if (_ride == null && Time.unscaledTime < _inspectAt) return;
            try
            {
                _inspectAt = Time.unscaledTime + .06f;
                var player = Player.Local;
                Component? board = player == null ? null : Active(player);
                if (player == null || board == null)
                {
                    if (_ride != null || _skin != null) Dismount();
                    // Some mounts clear the hand before the network object
                    // appears. A positive different selection cancels the hint.
                    if (player == null) Mount.Clear();
                    else Mount.Observe(EquippedId(), Time.unscaledTime);
                    return;
                }
                if (!OwnedByRider(player, board))
                {
                    if (_ride != null || _skin != null) Dismount();
                    return;
                }
                if (_ride != board || _skin == null)
                {
                    if (_ride != null || _skin != null) Dismount();
                    if (!Identify(board, EquippedId())) return;
                    Mount.Clear();
                    _ride = board;
                    _skin = new BoardSkin(board.transform, true);
                }
                // The guest can get the replicated identity before the physics
                // body. Advertise the model immediately and retry the body.
                if (_body == null)
                    _body = GameBridge.GetMember(board, "Rb") as Rigidbody ?? board.GetComponent<Rigidbody>() ??
                        board.GetComponentInChildren<Rigidbody>();
                _enabled = AcceptsInput(player, board);
                _forward = _enabled && Controls.MotionAxis.y > .1f;
                bool grounded = GameBridge.GetMember(board, "isGrounded") is true ||
                    GameBridge.GetMember(board, "IsGrounded") is true;
                bool brake = _enabled && Controls.MotionAxis.y < -.1f;
                _drive.Step(Time.time, _enabled, grounded, _enabled && Key(KeyCode.LeftShift, true),
                    _enabled && Key(KeyCode.Space, true), _enabled && Key(KeyCode.Space, false), brake,
                    _enabled && Key(KeyCode.LeftShift, false));
                _forward &= grounded;
                _skin.Art.Step(_drive.Mode is JetMode.Forward or JetMode.Lifting, _drive.Charge(Time.time), _drive.Tilt);
                BoardSync.Publish(player, board, _drive);
            }
            catch (Exception ex) { Failed(ex); }
        }

        internal static void PhysicsTick()
        {
            if (!Loaded || _skin == null || _body == null || _body.isKinematic) return;
            try
            {
                // Never accept a network impulse or modify shared SkateboardData.
                // Recheck ownership here because a dismount can occur between frames.
                if (Player.Local is not { } player || Active(player) is not { } board || board == null ||
                    _ride != board || board.transform != _skin.Root || !OwnedByRider(player, board)) return;
                Vector3 velocity = _body.velocity;
                bool burn = _enabled && _drive.Mode == JetMode.Forward;
                var flat = Vector3.ProjectOnPlane(velocity, Vector3.up);
                if (_enabled && (burn || _forward) && AcceptsInput(player, board))
                {
                    Vector3 heading = Vector3.ProjectOnPlane(board.transform.forward, Vector3.up).normalized;
                    flat += heading * BoostDrive.Thrust(Vector3.Dot(flat, heading),
                        Vector3.Cross(flat, heading).y, burn, Time.fixedDeltaTime);
                }
                flat = Vector3.ClampMagnitude(flat, BoostDrive.Limit);
                float vertical = velocity.y;
                if (_drive.TakeLaunch() && _enabled && AcceptsInput(player, board))
                    vertical = BoostDrive.LaunchSpeed;
                else if (_drive.Airborne)
                    vertical = Mathf.Clamp(vertical, -BoostDrive.LandingSpeed, BoostDrive.LaunchSpeed);
                Vector3 next = flat + Vector3.up * vertical;
                if (next != velocity) _body.velocity = next;
            }
            catch (Exception ex) { Failed(ex); }
        }

        private static void Failed(Exception ex)
        {
            if (!_warned) Logger.Warning($"Afterburner unavailable. {ex.GetBaseException()}");
            _warned = true;
            Dismount();
            _inspectAt = Time.unscaledTime + 2;
        }

        private static void Dismount()
        {
            _drive.Dismount();
            _skin?.Dispose();
            _skin = null;
            _ride = null;
            Mount.Clear();
            _body = null;
            _enabled = _forward = false;
            BoardSync.Unmount();
        }

        internal static void Receive(int? peer, string body)
        {
            if (Loaded) BoardSync.Receive(peer, body);
        }

        internal static void Stop()
        {
            Loaded = false;
            Dismount();
            BoardSync.Clear();
            _camera = null;
            _reportedProxy = false;
            _drive = new BoostDrive();
            _inspectAt = 0;
            _warned = false;
        }
    }
}
