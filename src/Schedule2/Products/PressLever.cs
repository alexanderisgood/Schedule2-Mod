using System;
using System.Reflection;
using S1API.Entities;
using S1API.Input;
using S1API.Interaction;
using Schedule2.Core.Lab;
using Schedule2.Logistics;
using Schedule2.UI;
using UnityEngine;

namespace Schedule2.Products
{
    internal sealed partial class PressLever
    {
        private static PressLever? _current;
        private readonly PressStroke _stroke;
        private readonly Vector3 _origin;
        private readonly Func<bool> _stillValid;
        private readonly Action<bool> _onComplete;
        private readonly InteractionPrompt? _prompt;
        private readonly GameObject _root;
        private Action? _removeExit;
        private bool _cancel, _modal;
        private bool _wasHeld;
        private const string Modal = "Schedule2.Press";

        private PressLever(Vector3 origin, Func<bool> stillValid, Action<bool> onComplete, InteractionPrompt? prompt)
        {
            _origin = origin;
            _stillValid = stillValid;
            _onComplete = onComplete;
            _prompt = prompt;
            _keyboard = Controls.GetCurrentInputDeviceIsKeyboardMouse();
            _wasHeld = Held();
            _stroke = new PressStroke(Time.unscaledTime, _wasHeld);
            _root = new GameObject("Schedule 2 press controls");
        }

        internal static bool Active => _current != null;
        private GameObject? _target;
        internal static bool Using(GameObject station) => _current?._target == station;

        internal static bool Start(GameObject target, string productName, Func<bool> stillValid,
            Action<bool> onComplete, InteractionPrompt? prompt)
        {
            if (Active) return false;
            try
            {
                if (Player.Local is not { } player || !CanOperate(player) || !stillValid()) return false;
                var lever = new PressLever(player.Position, stillValid, onComplete, prompt) { _target = target };
                _current = lever;
                lever.Build(productName);
                lever.ListenForExit();
                // The station owns the interact key. Disable the world prompt
                // while operating it and keep the click away from held products.
                prompt?.SetState(InteractionPromptState.Disabled);
                lever.Focus(target);
                lever.Draw();
                return true;
            }
            catch (Exception error)
            {
                Reset();
                ClinicUI.ReportFailure("Showing the press lever", error);
                return false;
            }
        }

        private static bool CanOperate(Player player) => Application.isFocused && Time.timeScale > 0 &&
            !Controls.IsTyping && !player.IsDead && !player.IsUnconscious && !player.IsArrested &&
            !player.IsTased && !player.IsRagdolled && !player.IsSleeping && !player.IsReadyToSleep &&
            !player.IsInVehicle && !player.IsSkating;

        private bool Held()
        {
            if (!_keyboard) return Controls.GetButton(ButtonCode.Submit) || Controls.GetButton(ButtonCode.PrimaryClick);
            // A native task can filter gameplay actions while it owns the camera.
            // Prefer the physical mouse state there, as the board does for Shift.
            try
            {
                if (Mouse?.GetValue(null) is { } mouse &&
                    GameBridge.GetMember(mouse, "leftButton") is { } button &&
                    GameBridge.GetMember(button, "isPressed") is bool held) return held;
            }
            catch (Exception error) { ClinicUI.ReportFailure("Reading the press mouse button", error); }
            return Controls.GetButton(ButtonCode.PrimaryClick);
        }

        private static readonly PropertyInfo? Mouse = GameBridge.GetGameType("UnityEngine.InputSystem.Mouse")
            ?.GetProperty("current", BindingFlags.Static | BindingFlags.Public);

        internal static void Tick()
        {
            if (_current is not { } lever) return;
            try
            {
                if (!lever._cancel && (Controls.GetButtonDown(ButtonCode.Escape) ||
                    Controls.GetButtonDown(ButtonCode.Back) || Controls.GetButtonDown(ButtonCode.SecondaryClick)))
                {
                    lever._cancel = true;
                    if (lever._removeExit != null) return;
                }
                bool valid = !lever._cancel && lever._root != null && lever._root.activeInHierarchy &&
                    Player.Local is { } player && CanOperate(player) &&
                    (player.Position - lever._origin).sqrMagnitude <= 1.5f * 1.5f && lever._stillValid();
                if (_current != lever) return;
                // The return stroke still accepts cancellation, but cannot be pulled again.
                bool canPull = valid && lever._stroke.Phase != PressPhase.Returning;
                bool held = canPull && lever.Held();
                bool pressed = canPull && !lever._wasHeld && (held || Controls.GetButtonDown(ButtonCode.PrimaryClick) ||
                    !lever._keyboard && Controls.GetButtonDown(ButtonCode.Submit));
                float drag = held && lever._keyboard && lever._stroke.Phase == PressPhase.Pulling
                    ? lever.Drag() : 0;
                lever._wasHeld = held;
                var result = lever._stroke.Step(Time.unscaledTime, pressed, held, valid, drag);
                if (lever._stroke.Phase == PressPhase.Cancelled || result.HasValue)
                {
                    Reset();
                    if (result is bool precise) lever._onComplete(precise);
                }
                else lever.Draw();
            }
            catch (Exception error)
            {
                if (_current == lever) Reset();
                ClinicUI.ReportFailure("Operating the press lever", error);
            }
        }

        private bool _noDrag;

        private float Drag()
        {
            if (_noDrag) return 0;
            try { return -Controls.MouseDelta.y / Mathf.Max(200, Screen.height * .45f); }
            catch (Exception error)
            {
                _noDrag = true;
                ClinicUI.ReportFailure("Reading optional mouse drag", error);
                return 0;
            }
        }

        internal static void Reset()
        {
            if (_current is not { } lever) return;
            _current = null;
            // A destroyed prop or detached prompt must never strand a camera.
            Release(() => lever._removeExit?.Invoke(), "exit listener");
            Release(() => lever._view?.Dispose(), "view");
            if (lever._modal) Release(() => GameBridge.SetModalUI(Modal, false), "input");
            Release(() => lever._machine?.Dispose(), "machine");
            Release(() =>
            {
                if (lever._prompt is { IsRemoved: false, State: InteractionPromptState.Disabled })
                    lever._prompt.SetState(InteractionPromptState.Default);
            }, "prompt");
            if (lever._root == null) return;
            lever._root.SetActive(false);
            UnityEngine.Object.Destroy(lever._root);

            static void Release(Action close, string part)
            {
                try { close(); }
                catch (Exception error) { ClinicUI.ReportFailure("Releasing the press " + part, error); }
            }
        }

        // GameInput has no public S1API wrapper for its native exit queue.
        // Keep the binding optional so the regular Back/Escape check still works.
        private void ListenForExit()
        {
            try
            {
                var input = GameBridge.GetGameType("ScheduleOne.GameInput");
                var action = GameBridge.GetGameType("ScheduleOne.ExitAction");
                var listener = input?.GetNestedType("ExitDelegate", BindingFlags.Public | BindingFlags.NonPublic);
                if (input == null || action == null || listener == null ||
                    input.GetMethod("RegisterExitListener", new[] { listener, typeof(int) }) is not { } add ||
                    input.GetMethod("DeregisterExitListener", new[] { listener }) is not { } remove) return;
                var method = typeof(PressLever).GetMethod(nameof(Exit), BindingFlags.NonPublic | BindingFlags.Instance)!
                    .MakeGenericMethod(action);
                object? callback;
                if (typeof(Delegate).IsAssignableFrom(listener)) callback = method.CreateDelegate(listener, this);
                else
                {
                    var managed = typeof(Action<>).MakeGenericType(action);
                    callback = listener.GetMethod("op_Implicit", new[] { managed })?.Invoke(null,
                        new object[] { method.CreateDelegate(managed, this) });
                }
                if (callback == null) return;
                add.Invoke(null, new[] { callback, 2 });
                _removeExit = () => remove.Invoke(null, new[] { callback });
            }
            catch (Exception error) { ClinicUI.ReportFailure("Binding the press exit listener", error); }
        }

        private void Exit<T>(T action) where T : class
        {
            if (_current != this || action == null) return;
            try
            {
                if (GameBridge.GetMember(action, "Used") is true ||
                    GameBridge.GetMember(action, "Type")?.ToString() is { } type && type != "Primary") return;
                _cancel = true;
                DispatchNative.SetMember(action, "Used", true);
            }
            catch (Exception error) { ClinicUI.ReportFailure("Closing the press lever", error); }
        }
    }
}
