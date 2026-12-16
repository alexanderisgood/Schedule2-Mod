using System;
using System.Reflection;
using S1API.Entities;
using S1API.Input;
using S1API.Logging;
using Schedule2.Bellhaven;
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
        private static Component? _camera, _inventory;
        private static Rigidbody? _body;
        private static BoardSkin? _skin;
        private static Component? _ride;
        private static Component? _mounted;
        private static readonly SkateSurface Surface = new();
        private static Action? _detachLanding;
        private static Component? _hand, _inspectedHand, _handBoard;
        private static readonly BoardMount Mount = new();
        private static bool _reportedHand, _reportedMount, _reportedWait, _reportedDrive, _reportedBoost;
        private static bool _forward, _enabled, _warned;
        private static float _inspectAt, _searchBodyAt;
        internal static bool Loaded { get; private set; }

        public int Order => 13;
        public void Initialize() => BoardCatalog.Install();
        public void OnPreLoad() => BoardCatalog.Register();
        public void OnLoadComplete()
        {
            Loaded = true;
            if (BoardCatalog.Register() == null) Logger.Warning("Waiting for native skateboard definitions.");
            else Logger.Msg("Afterburner rider tracking ready.");
        }
        public void OnPreSceneChange() => Stop();

        private static bool Marked(Component hand) => hand.transform.Find(BoardCatalog.HandMarker) != null ||
            GameBridge.GetMember(hand, "itemInstance") is { } item &&
            GameBridge.GetMember(item, "ID") as string == BoardCatalog.Id;

        private static Component? Inventory()
        {
            if (_inventory == null)
                _inventory = GameBridge.NativeSingleton("ScheduleOne.PlayerScripts.PlayerInventory") as Component;
            return _inventory;
        }

        // The mounted network object is a different prefab from the hand. Keep
        // the native controller, including when its hand mesh is deactivated.
        internal static void Mounted(Component hand)
        {
            if (!Marked(hand)) return;
            var inventory = Inventory();
            if (inventory != null && GameBridge.GetMember(inventory, "Equippable") is Component current &&
                current != null && current != hand) return;
            _hand = _inspectedHand = hand;
            _handBoard = GameBridge.GetMember(hand, "ActiveSkateboard") as Component;
            _inspectAt = 0;
            if (!_reportedMount)
                Logger.Msg($"Custom hand mounted. Board link present={_handBoard != null}.");
        }

        private static Component? Active(Player player)
        {
            // IsSkating can lag both native board references on a joining PC.
            // A disabled viewmodel can still hold the authoritative mount link.
            var active = BoardSync.Mounted(player);
            // A stable player link is authoritative. Only consult the hand
            // when identifying a mount or working around a missing link.
            if ((active != null && active == _ride) || _hand == null) return active;
            var board = GameBridge.GetMember(_hand, "ActiveSkateboard") as Component;
            if (board != null && (board == active || GameBridge.GetMember(_hand, "IsRiding") is true ||
                BoardSync.RiderMatches(player, board) == true))
            {
                _handBoard = board;
                if (active == null) return board;
            }
            else if (active != _handBoard) _handBoard = null;
            return active;
        }

        private static string? EquippedId()
        {
            var inventory = Inventory();
            if (inventory == null) return null;
            var hand = GameBridge.GetMember(inventory, "Equippable") as Component;
            if (hand != _inspectedHand)
            {
                _inspectedHand = hand;
                if (hand != null)
                {
                    // Inventory.Equippable can be a base-class IL2CPP wrapper.
                    // Resolve the concrete component only on an equipment change.
                    _hand = Marked(hand) ? (GameBridge.GetNativeComponent(hand.gameObject, BoardCatalog.HandType) ??
                        GameBridge.GetNativeComponent(hand.gameObject, BoardCatalog.AlternateHandType)) as Component : null;
                    _handBoard = null;
                }
            }
            if (hand != null && _hand != null && hand == _hand) return BoardCatalog.Id;
            // This is the rider's selected hotbar slot. A board sitting elsewhere
            // in the backpack is never evidence that the player mounted it.
            var slot = GameBridge.GetMember(inventory, "equippedSlot");
            var item = (slot == null ? null : GameBridge.GetMember(slot, "ItemInstance")) ??
                GameBridge.GetMember(inventory, "EquippedItem");
            if (item != null && GameBridge.GetMember(item, "ID") is string id && id.Length != 0) return id;
            if (hand != null && GameBridge.GetMember(hand, "itemInstance") is { } held)
                return GameBridge.GetMember(held, "ID") as string;
            return null;
        }

        private static bool OwnedByRider(Player player, Component board)
        {
            if (board == null || !board.gameObject.activeInHierarchy || !player.IsLocal) return false;
            var linked = BoardSync.RiderMatches(player, board);
            bool isOwner = !linked.HasValue && GameBridge.GetMember(board, "IsOwner") is true;
            if (linked.HasValue || isOwner) return BoardMount.LocalControl(isOwner, -1, -1, linked);
            int client = GameBridge.GetMember(player, "S1Player") is { } native &&
                GameBridge.GetMember(native, "Owner") is { } owner &&
                GameBridge.GetMember(owner, "ClientId") is int peer ? peer : -1;
            return BoardMount.LocalControl(false, BoardSync.Owner(board), client, null);
        }

        private static bool Identify(Component board, string? selected)
        {
            var equip = GameBridge.GetMember(board, "Equippable") as Component;
            string? proxy = equip != null &&
                GameBridge.GetMember(equip, "itemInstance") is { } item ? GameBridge.GetMember(item, "ID") as string : null;
            // The proxy ID already covers Marked's item fallback.
            bool handLink = _handBoard != null && _handBoard == board ||
                equip != null && equip.transform.Find(BoardCatalog.HandMarker) != null;
            if (!Mount.Matches(proxy, selected, Time.unscaledTime, handLink)) return false;
            if (!_reportedMount)
            {
                string source = handLink ? "hand link" : proxy == BoardCatalog.Id ? "board" : "selection";
                Logger.Msg($"Afterburner matched by {source} on {(GameBridge.IsHost ? "host" : "guest")}.");
                _reportedMount = true;
            }
            return true;
        }

        private static (bool Down, bool Held) Key(object? keyboard, KeyCode key)
        {
            // Use the physical keys, including on Input System builds where
            // the legacy Input module is disabled or Sprint has been rebound.
            var button = keyboard == null ? null :
                GameBridge.GetMember(keyboard, key == KeyCode.Space ? "spaceKey" : "leftShiftKey");
            return (button != null && GameBridge.GetMember(button, "wasPressedThisFrame") is bool down
                    ? down : Input.GetKeyDown(key),
                button != null && GameBridge.GetMember(button, "isPressed") is bool held
                    ? held : Input.GetKey(key));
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

        // Keep the listener closure and its board reference out of the per-frame path.
        private static void ListenForLanding(Component board)
        {
            // Some versions expose only the grounded flag. Keep
            // sampling it on render and physics ticks either way.
            try
            {
                if (GameBridge.GetMember(board, "OnLand") is UnityEngine.Events.UnityEvent landed)
                    _detachLanding = GameBridge.Listen(landed, () =>
                    {
                        if (board != null && _ride == board) _drive.Landed();
                    });
            }
            catch (Exception ex) { Logger.Warning($"Using grounded flag for landing. {ex.GetBaseException().Message}"); }
        }

        internal static void Tick()
        {
            if (!Loaded) return;
            float now = Time.unscaledTime;
            BoardSync.Tick(now);
            if (_skin == null && now < _inspectAt) return;
            try
            {
                _inspectAt = now + .06f;
                var player = Player.Local;
                bool inspectHand = player != null && _ride == null;
                string? selected = inspectHand ? EquippedId() : null;
                if (!_reportedHand && selected == BoardCatalog.Id)
                {
                    Logger.Msg($"Afterburner selected. Custom controller present={_hand != null}.");
                    _reportedHand = true;
                }
                Component? board = player == null ? null : Active(player);
                if (player == null || board == null)
                {
                    ReleaseSurface();
                    if (_ride != null || _skin != null) Dismount();
                    // Some mounts clear the hand before the network object
                    // appears. A positive different selection cancels the hint.
                    if (player == null) ClearHand();
                    else Mount.Observe(selected, now);
                    return;
                }
                if (!OwnedByRider(player, board))
                {
                    ReleaseSurface();
                    if (!_reportedWait && (selected == BoardCatalog.Id || _handBoard == board))
                    {
                        Logger.Warning("Afterburner waiting for the local rider or network owner.");
                        _reportedWait = true;
                    }
                    if (_ride != null || _skin != null) Dismount();
                    return;
                }
                // Bellhaven's ground handling also applies to stock boards.
                if (_mounted != board || Surface.Body == null)
                {
                    ReleaseSurface();
                    _mounted = board;
                    Surface.Body = GameBridge.GetMember(board, "Rb") as Rigidbody ?? board.GetComponent<Rigidbody>();
                }
                if (_ride != board || _skin == null)
                {
                    if (_ride != null || _skin != null) Dismount();
                    if (!Identify(board, inspectHand ? selected : EquippedId())) return;
                    Mount.Clear();
                    _ride = board;
                    _skin = new BoardSkin(board.transform, true);
                    ListenForLanding(board);
                }
                // The guest can get the identity before the physics body.
                // Check the native body every frame, but avoid walking the
                // entire mounted hierarchy each frame while it spawns.
                if (_body == null)
                {
                    _body = Surface.Body;
                    if (_body == null && now >= _searchBodyAt)
                    {
                        _body = board.GetComponentInChildren<Rigidbody>();
                        Surface.Body = _body;
                        _searchBodyAt = now + .06f;
                    }
                }
                _enabled = AcceptsInput(player, board);
                if (!_reportedDrive)
                {
                    Logger.Msg($"Afterburner attached. Local input={_enabled}, dynamic body={_body != null && !_body.isKinematic}.");
                    _reportedDrive = true;
                }
                float motion = _enabled ? Controls.MotionAxis.y : 0;
                bool grounded = Grounded(board);
                var keyboard = _enabled ? Keyboard?.GetValue(null) : null;
                var shift = _enabled ? Key(keyboard, KeyCode.LeftShift) : default;
                var space = _enabled ? Key(keyboard, KeyCode.Space) : default;
                float time = Time.time;
                _drive.Step(time, _enabled, grounded, shift.Down, space.Down, space.Held, motion < -.1f, shift.Held);
                _forward = grounded && motion > .1f;
                _skin.Art.Step(_drive.Mode is JetMode.Forward or JetMode.Lifting, _drive.Charge(time), _drive.Tilt);
                BoardSync.Publish(player, board, _drive, now);
            }
            catch (Exception ex) { Failed(ex); }
        }

        private static bool Grounded(Component board) =>
            (GameBridge.GetMember(board, "isGrounded") ?? GameBridge.GetMember(board, "IsGrounded")) is true;

        internal static void LimitForwardLean(Rigidbody body)
        {
            var rotation = body.rotation;
            var axle = rotation * Vector3.right;
            var spin = body.angularVelocity;
            var (excess, removeRate) = BoostDrive.NoseLimit((rotation * Vector3.forward).y,
                (rotation * Vector3.up).y, Vector3.Dot(spin, axle), Time.fixedDeltaTime);
            if (excess > 0)
                body.rotation = rotation * Quaternion.AngleAxis(-excess * Mathf.Rad2Deg, Vector3.right);
            if (removeRate > 0) body.angularVelocity = spin - axle * removeRate;
        }

        internal static void PhysicsTick()
        {
            if (!Loaded || ReferenceEquals(_mounted,null)) return;
            try
            {
                // Never accept a network impulse or modify shared SkateboardData.
                // Recheck ownership here because a dismount can occur between frames.
                bool onApproach = Surface.NeedsStep;
                if (_skin == null && !onApproach) return;
                if (_mounted == null || Player.Local is not { } player || Active(player) is not { } board ||
                    _mounted != board || !OwnedByRider(player, board))
                {
                    ReleaseSurface();
                    return;
                }
                if (onApproach) Surface.Step(Town.RidingSurface, GameBridge.GetMember(board,"IsOwner") is not false);
                if (_skin == null || _body == null || _body.isKinematic || _ride != board ||
                    board.transform != _skin.Root) return;
                if (_drive.Airborne) _drive.ObserveGround(Time.time, Grounded(board));
                LimitForwardLean(_body);
                Vector3 velocity = _body.velocity;
                bool burn = _enabled && _drive.Mode == JetMode.Forward;
                bool launch = _drive.TakeLaunch();
                bool input = _enabled && (burn || _forward || launch) && AcceptsInput(player, board);
                var flat = Vector3.ProjectOnPlane(velocity, Vector3.up);
                if (input && (burn || _forward))
                {
                    Vector3 heading = Vector3.ProjectOnPlane(_skin.Root.forward, Vector3.up).normalized;
                    flat += heading * BoostDrive.Thrust(Vector3.Dot(flat, heading),
                        Vector3.Cross(flat, heading).y, burn, Time.fixedDeltaTime);
                }
                flat = Vector3.ClampMagnitude(flat, BoostDrive.Limit);
                float vertical = velocity.y;
                if (launch && input)
                    vertical = BoostDrive.LaunchSpeed;
                else if (_drive.Airborne)
                    vertical = Mathf.Clamp(vertical, -BoostDrive.LandingSpeed, BoostDrive.LaunchSpeed);
                Vector3 next = flat + Vector3.up * vertical;
                if (next != velocity) _body.velocity = next;
                if (burn && !_reportedBoost && flat != Vector3.ProjectOnPlane(velocity, Vector3.up))
                {
                    Logger.Msg("Afterburner applied forward thrust.");
                    _reportedBoost = true;
                }
            }
            catch (Exception ex) { Failed(ex); }
        }

        private static void Failed(Exception ex)
        {
            if (!_warned) Logger.Warning($"Afterburner unavailable. {ex.GetBaseException()}");
            _warned = true;
            ReleaseSurface();
            Dismount();
            _inspectAt = Time.unscaledTime + 2;
        }

        private static void ReleaseSurface()
        {
            if (ReferenceEquals(_mounted,null)) return;
            _mounted = null;
            Surface.Release();
        }

        private static void Dismount()
        {
            try { _detachLanding?.Invoke(); }
            catch (Exception ex) { Logger.Warning($"Removing landing listener. {ex.GetBaseException().Message}"); }
            _detachLanding = null;
            _drive.Dismount();
            _skin?.Dispose();
            _skin = null;
            _ride = null;
            Mount.Clear();
            _handBoard = null;
            _body = null;
            _searchBodyAt = 0;
            _enabled = _forward = false;
            BoardSync.Unmount();
        }

        private static void ClearHand()
        {
            _inventory = _hand = _inspectedHand = _handBoard = null;
            Mount.Clear();
        }

        internal static void Receive(int? peer, string body)
        {
            if (Loaded) BoardSync.Receive(peer, body);
        }

        internal static void Stop()
        {
            Loaded = false;
            ReleaseSurface();
            Dismount();
            BoardSync.Clear();
            _camera = null;
            ClearHand();
            _reportedHand = _reportedMount = _reportedWait = _reportedDrive = _reportedBoost = false;
            _drive = new BoostDrive();
            _inspectAt = 0;
            _warned = false;
        }
    }
}
